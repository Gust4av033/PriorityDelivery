using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public record DeviceRequest(Guid CourierId, string Name, string Token) : ISensitiveRequest;
public record DeviceRevokeRequest(long Version, string Reason);
public record TelemetryRequest(Guid EventId, Guid DeviceId, Guid CourierId, Guid? OrderId, long Sequence, DateTimeOffset CapturedAt, double Latitude, double Longitude, double AccuracyMeters, double? SpeedMetersPerSecond, double? HeadingDegrees);
public record AcknowledgeNoticeRequest(string Note);

public static class TrackingEndpoints
{
    public static void MapTracking(this RouteGroupBuilder api, WebApplication app)
    {
        api.MapGet("/tracking/devices", async (AppDbContext db) => await db.TrackingDevices.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(500).Select(x => new { x.Id, x.CourierId, courierName = x.Courier.Name, x.Name, x.Active, x.LastSequence, x.LastCapturedAt, x.LastReceivedAt, x.LastValidAt, latitude = x.LastPosition == null ? (double?)null : x.LastPosition.Y, longitude = x.LastPosition == null ? (double?)null : x.LastPosition.X, x.RevocationReason, x.Version }).ToListAsync());
        api.MapPost("/tracking/devices", (DeviceRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            _ = await db.Couriers.FindAsync(r.CourierId) ?? throw new KeyNotFoundException(); Commands.Text(r.Name, "Nombre del dispositivo", 160);
            TariffRules.Require(r.Token.Length == 64 && r.Token.All(char.IsAsciiHexDigit), "Use un token aleatorio hexadecimal de 32 bytes.");
            TariffRules.Require(!await db.TrackingDevices.AnyAsync(x => x.CourierId == r.CourierId && x.Active), "Revoque el dispositivo activo del repartidor antes de sustituirlo.");
            var hash = Hash(r.Token); TariffRules.Require(!await db.TrackingDevices.AnyAsync(x => x.TokenHash == hash), "El token debe ser nuevo.");
            var x = new TrackingDevice { CourierId = r.CourierId, Name = r.Name, TokenHash = hash }; db.TrackingDevices.Add(x);
            return new { x.Id, x.CourierId, x.Name, x.Active, x.Version };
        })).RequireAuthorization("Admin");
        api.MapPost("/tracking/devices/{id:guid}/revoke", (Guid id, DeviceRevokeRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var x = await db.TrackingDevices.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version); Commands.Text(r.Reason, "Motivo");
            TariffRules.Require(x.Active, "El dispositivo ya está revocado."); x.Active = false; x.RevocationReason = r.Reason; return Commands.View(() => new { x.Id, x.Active, x.Version });
        })).RequireAuthorization("Admin");
        api.MapGet("/orders/{id:guid}/tracking", async (Guid id, AppDbContext db) =>
        {
            var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException();
            var x = await db.TrackingStates.AsNoTracking().SingleOrDefaultAsync(x => x.OrderId == id);
            var notices = await db.TrackingNotices.AsNoTracking().Where(n => n.OrderId == id).OrderByDescending(n => n.CreatedAt).Take(200).Select(n => new { n.Id, n.Kind, n.Message, n.OccurredAt, n.CreatedAt, n.CustomerRelevant }).ToListAsync();
            return new { configured = await db.TrackingDevices.AnyAsync(d => d.CourierId == order.CourierId && d.Active), state = x is null ? null : new { x.LastValidAt, x.LossRaised, x.StopRaised, x.ProlongedRaised, x.DeviationRaised, latitude = x.LastPosition?.Y, longitude = x.LastPosition?.X }, notices };
        });
        api.MapGet("/notifications", async (AppDbContext db, HttpContext ctx, bool? unread, int? page) =>
        {
            var actor = ctx.User.Identity!.Name!; var number = page ?? 1; TariffRules.Require(number is > 0 and <= 100000, "Página inválida.");
            var query = db.TrackingNotices.AsNoTracking().Where(x => unread != true || !db.NoticeAcknowledgements.Any(a => a.NoticeId == x.Id && a.Actor == actor));
            return new { total = await query.CountAsync(), page = number, items = await query.OrderByDescending(x => x.CreatedAt).Skip((number - 1) * 50).Take(50).Select(x => new { x.Id, x.OrderId, reference = x.Order.Reference, x.Kind, x.Message, x.OccurredAt, x.CreatedAt, x.CustomerRelevant, acknowledged = db.NoticeAcknowledgements.Any(a => a.NoticeId == x.Id && a.Actor == actor) }).ToListAsync() };
        });
        api.MapPost("/notifications/{id:guid}/acknowledge", (Guid id, AcknowledgeNoticeRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            _ = await db.TrackingNotices.FindAsync(id) ?? throw new KeyNotFoundException(); var actor = ctx.User.Identity!.Name!;
            if (!await db.NoticeAcknowledgements.AnyAsync(x => x.NoticeId == id && x.Actor == actor)) db.NoticeAcknowledgements.Add(new NoticeAcknowledgement { NoticeId = id, Actor = actor });
            return new { id, acknowledged = true };
        }));
        app.MapPost("/integrations/telemetry/{id:guid}", async (Guid id, TelemetryRequest r, AppDbContext db, Commands cmd, TrackingProcessor processor, HttpContext ctx) =>
        {
            var bearer = ctx.Request.Headers.Authorization.ToString();
            if (!bearer.StartsWith("Bearer ", StringComparison.Ordinal) || bearer.Length != 71) return Results.Unauthorized();
            var device = await db.TrackingDevices.SingleOrDefaultAsync(x => x.Id == id);
            if (device is null || !device.Active || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(device.TokenHash), Encoding.ASCII.GetBytes(Hash(bearer[7..])))) return Results.Unauthorized();
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, $"device:{id}")], "TelemetryDevice"));
            return await cmd.Run(r, async () =>
            {
                await db.Entry(device).ReloadAsync(); TariffRules.Require(device.Active && r.DeviceId == id && r.CourierId == device.CourierId, "Dispositivo o repartidor no autorizado.");
                var now = DateTimeOffset.UtcNow; TariffRules.Require(r.EventId != Guid.Empty && r.Sequence >= 0 && r.CapturedAt.Offset == TimeSpan.Zero && r.CapturedAt <= now.AddSeconds(30) && r.CapturedAt >= now.AddHours(-24), "Identificador, secuencia o instante GPS inválidos.");
                TariffRules.Require(double.IsFinite(r.AccuracyMeters) && r.AccuracyMeters is >= 0 and <= 10000 && (r.SpeedMetersPerSecond is null || double.IsFinite(r.SpeedMetersPerSecond.Value) && r.SpeedMetersPerSecond is >= 0 and <= 100) && (r.HeadingDegrees is null || double.IsFinite(r.HeadingDegrees.Value) && r.HeadingDegrees is >= 0 and < 360), "Precisión, velocidad o rumbo inválidos.");
                var point = CatalogEndpoints.Point(r.Latitude, r.Longitude); var fingerprint = Hash(Json.Write(r));
                var previous = await db.TelemetryEvents.SingleOrDefaultAsync(x => x.DeviceId == id && x.EventId == r.EventId);
                if (previous is not null) { if (previous.Fingerprint != fingerprint) throw new Conflict("El evento ya existe con otro contenido."); return new { previous.Id, previous.EventId, previous.Late, duplicate = true }; }
                if (await db.TelemetryEvents.AnyAsync(x => x.DeviceId == id && x.Sequence == r.Sequence)) throw new Conflict("Secuencia ya utilizada.");
                var orders = await db.Orders.Where(x => x.CourierId == device.CourierId && x.AcceptedQuoteId != null && x.Status != OrderStatus.Delivered && x.Status != OrderStatus.Returned && x.Status != OrderStatus.Cancelled).ToListAsync();
                TariffRules.Require(r.OrderId is null || orders.Any(x => x.Id == r.OrderId), "El pedido no está asignado a este repartidor o está cerrado.");
                var x = new TelemetryEvent { DeviceId = id, EventId = r.EventId, OrderId = r.OrderId, Sequence = r.Sequence, CapturedAt = r.CapturedAt, Position = point, AccuracyMeters = r.AccuracyMeters, SpeedMetersPerSecond = r.SpeedMetersPerSecond, HeadingDegrees = r.HeadingDegrees, Fingerprint = fingerprint, Late = r.Sequence <= device.LastSequence || r.CapturedAt <= device.LastCapturedAt || r.CapturedAt < now.AddMinutes(-2) };
                db.TelemetryEvents.Add(x); device.LastReceivedAt = now;
                if (!x.Late)
                {
                    device.LastSequence = r.Sequence; device.LastCapturedAt = r.CapturedAt;
                    // Vista de posición del dispositivo: calidad conservadora; el detector usa los parámetros del contrato.
                    if (r.AccuracyMeters <= 50) { device.LastValidAt = r.CapturedAt; device.LastPosition = point; }
                    foreach (var order in orders) await processor.Process(order, x);
                }
                return new { x.Id, x.EventId, x.Late, duplicate = false };
            });
        }).RequireRateLimiting("telemetry");
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
