using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public record EvidenceRequest(string FileName, string ContentType, byte[] Content, string Description);
public record ChallengeRequest(CustodyStage Stage, string Code, DateTimeOffset ExpiresAt) : ISensitiveRequest;
public record ReceiptRequest(long Version, Guid ChallengeId, string Code, string PersonName, string ExteriorCondition, string Notes, Guid? EvidenceId) : ISensitiveRequest;

public static class CustodyEndpoints
{
    public static object EvidenceView(Evidence x) => new { x.Id, x.OrderId, x.FileName, x.ContentType, x.Size, x.Sha256, x.Description, x.Actor, x.CreatedAt };
    public static void MapCustody(this RouteGroupBuilder api)
    {
        api.MapGet("/orders/{orderId:guid}/custody", async (Guid orderId, AppDbContext db) =>
        {
            if (!await db.Orders.AnyAsync(x => x.Id == orderId)) throw new KeyNotFoundException();
            var evidence = await db.Evidence.AsNoTracking().Where(x => x.OrderId == orderId).OrderByDescending(x => x.CreatedAt).ToListAsync();
            var receipts = await db.CustodyReceipts.AsNoTracking().Where(x => x.OrderId == orderId).OrderBy(x => x.CreatedAt).Select(x => new { x.Id, x.Stage, x.PersonName, x.ExteriorCondition, x.Notes, x.EvidenceId, x.Actor, x.CreatedAt }).ToListAsync();
            var challenges = await db.CustodyChallenges.AsNoTracking().Where(x => x.OrderId == orderId && x.UsedAt == null && x.RevokedAt == null).Select(x => new { x.Id, x.Stage, x.ExpiresAt, x.Attempts }).ToListAsync();
            return new { evidence = evidence.Select(EvidenceView), receipts, challenges };
        });
        api.MapPost("/orders/{orderId:guid}/evidence", (Guid orderId, EvidenceRequest r, AppDbContext db, IPrivateEvidenceStore store, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            if (!await db.Orders.AnyAsync(x => x.Id == orderId)) throw new KeyNotFoundException();
            Commands.Text(r.Description, "Descripción", 1000); Commands.Text(r.FileName, "Nombre de archivo", 180);
            TariffRules.Require(!r.FileName.Any(c => char.IsControl(c) || "/\\:".Contains(c)), "El nombre no puede contener rutas ni caracteres de control.");
            ValidateFile(r.ContentType, r.Content);
            var sha = Convert.ToHexString(SHA256.HashData(r.Content));
            var existing = await db.Evidence.SingleOrDefaultAsync(x => x.OrderId == orderId && x.Sha256 == sha);
            if (existing is not null) return EvidenceView(existing);
            var x = new Evidence { OrderId = orderId, BlobId = store.Store(r.Content), FileName = r.FileName, ContentType = r.ContentType, Size = r.Content.Length, Sha256 = sha, Description = r.Description, Actor = ctx.User.Identity!.Name! };
            db.Evidence.Add(x); return EvidenceView(x);
        })).RequireAuthorization("Operate");
        api.MapGet("/orders/{orderId:guid}/evidence/{id:guid}/download", async (Guid orderId, Guid id, AppDbContext db, IPrivateEvidenceStore store, HttpContext ctx) =>
        {
            var x = await db.Evidence.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OrderId == orderId) ?? throw new KeyNotFoundException();
            var content = await store.Read(x.BlobId, ctx.RequestAborted);
            if (Convert.ToHexString(SHA256.HashData(content)) != x.Sha256) throw new InvalidOperationException("Evidence integrity mismatch.");
            db.Audit.Add(new AuditEntry { Actor = ctx.User.Identity!.Name!, EntityType = nameof(Evidence), EntityId = x.Id, Action = "Downloaded", ChangesJson = Json.Write(new { x.OrderId, x.Sha256 }) });
            await db.SaveChangesAsync(ctx.RequestAborted);
            ctx.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
            return Results.File(content, "application/octet-stream", x.FileName, enableRangeProcessing: false);
        });
        api.MapPost("/orders/{orderId:guid}/custody/challenges", (Guid orderId, ChallengeRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var order = await db.Orders.FindAsync(orderId) ?? throw new KeyNotFoundException();
            TariffRules.Require(order.AcceptedQuoteId != null && !Workflow.IsTerminal(order.Status), "El pedido debe tener un servicio activo confirmado.");
            TariffRules.Require(Enum.IsDefined(r.Stage) && r.Code.Length == 8 && r.Code.All(char.IsAsciiDigit), "Use un código numérico de ocho dígitos.");
            var now = DateTimeOffset.UtcNow;
            TariffRules.Require(r.ExpiresAt.Offset == TimeSpan.Zero && r.ExpiresAt > now && r.ExpiresAt <= now.AddHours(24), "El código debe vencer en las próximas 24 horas (UTC).");
            TariffRules.Require(!await db.CustodyReceipts.AnyAsync(x => x.OrderId == orderId && x.Stage == r.Stage), "Ya existe una constancia de esta etapa.");
            var previous = await db.CustodyChallenges.Where(x => x.OrderId == orderId && x.Stage == r.Stage && x.UsedAt == null && x.RevokedAt == null).ToListAsync();
            foreach (var old in previous) old.RevokedAt = now;
            var challenge = new CustodyChallenge { OrderId = orderId, Stage = r.Stage, ExpiresAt = r.ExpiresAt, CodeHash = new PasswordHasher<string>().HashPassword(orderId.ToString(), r.Code) };
            db.CustodyChallenges.Add(challenge);
            return new { challenge.Id, challenge.Stage, challenge.ExpiresAt };
        })).RequireAuthorization("Operate");
        api.MapPost("/orders/{orderId:guid}/custody/receipts", (Guid orderId, ReceiptRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var order = await db.Orders.FindAsync(orderId) ?? throw new KeyNotFoundException(); Commands.Version(order, r.Version);
            Commands.Text(r.PersonName, "Persona que entrega/recibe", 160); Commands.Text(r.ExteriorCondition, "Estado exterior", 1000); TariffRules.Require(r.Notes.Length <= 1000 && r.Code.Length <= 64, "Código u observaciones inválidos.");
            var challenge = await db.CustodyChallenges.SingleOrDefaultAsync(x => x.Id == r.ChallengeId && x.OrderId == orderId) ?? throw new KeyNotFoundException();
            var requiredStatus = challenge.Stage switch { CustodyStage.Pickup => OrderStatus.AtPickup, CustodyStage.Delivery => OrderStatus.AtDelivery, _ => OrderStatus.Returning };
            TariffRules.Require(order.Status == requiredStatus, "La etapa no coincide con el estado actual del pedido.");
            TariffRules.Require(challenge.UsedAt == null && challenge.RevokedAt == null && challenge.ExpiresAt > DateTimeOffset.UtcNow && challenge.Attempts < 5, "Código usado, revocado, vencido o bloqueado. Solicite otro.");
            if (r.EvidenceId.HasValue) TariffRules.Require(await db.Evidence.AnyAsync(x => x.Id == r.EvidenceId && x.OrderId == orderId), "La evidencia no pertenece al pedido.");
            if (new PasswordHasher<string>().VerifyHashedPassword(orderId.ToString(), challenge.CodeHash, r.Code) == PasswordVerificationResult.Failed)
            { challenge.Attempts++; return Commands.Reject("Código incorrecto. Se ha registrado el intento; máximo cinco intentos."); }
            challenge.UsedAt = DateTimeOffset.UtcNow;
            var receipt = new CustodyReceipt { OrderId = orderId, ChallengeId = challenge.Id, Stage = challenge.Stage, PersonName = r.PersonName, ExteriorCondition = r.ExteriorCondition, Notes = r.Notes, EvidenceId = r.EvidenceId, Actor = ctx.User.Identity!.Name! };
            db.CustodyReceipts.Add(receipt);
            return new { receipt.Id, receipt.Stage, receipt.PersonName, receipt.CreatedAt };
        })).RequireAuthorization("Operate");
    }
    public static void ValidateFile(string type, byte[] content)
    {
        TariffRules.Require(content.Length is > 0 and <= 2097152, "El archivo supera 2 MiB o está vacío.");
        var valid = type switch
        {
            "image/png" => content.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            "image/jpeg" => content.AsSpan().StartsWith(new byte[] { 255, 216, 255 }) && content.AsSpan().EndsWith(new byte[] { 255, 217 }),
            "application/pdf" => content.AsSpan().StartsWith("%PDF-"u8),
            _ => false
        };
        TariffRules.Require(valid, "Solo se permiten PNG, JPEG y PDF con firma de archivo válida. Se descargan como adjuntos privados.");
    }
}
