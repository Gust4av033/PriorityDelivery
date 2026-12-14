using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public static class CatalogEndpoints
{
    public static void MapCatalog(this RouteGroupBuilder api)
    {
        api.MapGet("/customers", async (AppDbContext db, string? q, int? page) =>
        {
            var query = db.Customers.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(q)) { var term = q.Trim(); query = query.Where(x => x.Name.Contains(term) || x.Phone.Contains(term)); }
            if (page is null) return Results.Json((await query.OrderBy(x => x.Name).Take(500).ToListAsync()).Select(Views.Customer));
            var number = page.Value; TariffRules.Require(number is > 0 and <= 100000, "Página inválida.");
            var total = await query.CountAsync();
            var items = (await query.OrderBy(x => x.Name).Skip((number - 1) * 50).Take(50).ToListAsync()).Select(Views.Customer);
            return Results.Json(new { total, page = number, items });
        });
        api.MapPost("/customers", (CustomerRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var x = new Customer(); SetCustomer(x, r); db.Customers.Add(x); await Task.CompletedTask; return Commands.View(() => Views.Customer(x));
        })).RequireAuthorization("Operate");
        api.MapPut("/customers/{id:guid}", (Guid id, CustomerRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var x = await db.Customers.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version); SetCustomer(x, r); return Commands.View(() => Views.Customer(x));
        })).RequireAuthorization("Operate");
        api.MapGet("/couriers", async (AppDbContext db, string? q, int? page) =>
        {
            var query = db.Couriers.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(q)) { var term = q.Trim(); query = query.Where(x => x.Name.Contains(term) || x.Phone.Contains(term)); }
            if (page is null) return Results.Json((await query.OrderBy(x => x.Name).ToListAsync()).Select(Views.Courier));
            var number = page.Value; TariffRules.Require(number is > 0 and <= 100000, "Página inválida.");
            var total = await query.CountAsync();
            var items = (await query.OrderBy(x => x.Name).Skip((number - 1) * 50).Take(50).ToListAsync()).Select(Views.Courier);
            return Results.Json(new { total, page = number, items });
        });
        api.MapPost("/couriers", (CourierRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, () =>
        {
            var x = new Courier(); SetCourier(x, r); db.Couriers.Add(x); return Task.FromResult<object>(Commands.View(() => Views.Courier(x)));
        })).RequireAuthorization("Operate");
        api.MapPut("/couriers/{id:guid}", (Guid id, CourierRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var x = await db.Couriers.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version);
            var active = await db.Orders.Where(o => o.CourierId == id && o.AcceptedQuoteId != null && o.Status != OrderStatus.Delivered && o.Status != OrderStatus.Returned && o.Status != OrderStatus.Cancelled).ToListAsync();
            TariffRules.Require(active.Count == 0 || (r.Status != CourierStatus.OffDuty && r.CapacityKg == x.CapacityKg && r.MaxConcurrentOrders == x.MaxConcurrentOrders), "Hay servicios comprometidos. Resuelva sus compromisos antes de reducir capacidad o salir de servicio.");
            SetCourier(x, r); return Commands.View(() => Views.Courier(x));
        })).RequireAuthorization("Operate");
        api.MapGet("/availability", async (AppDbContext db, Guid? courierId) => await db.CapacitySlots.AsNoTracking().Where(x => courierId == null || x.CourierId == courierId).OrderByDescending(x => x.Start).Take(500).Select(x => new { x.Id, x.Version, x.CourierId, x.Start, x.End, x.Blocked, x.Note, x.Active, x.ChangeReason, x.RecurrenceId }).ToListAsync());
        api.MapPost("/availability", (SlotRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            TariffRules.Require(r.Start.Offset == TimeSpan.Zero && r.End.Offset == TimeSpan.Zero && r.Start < r.End && r.End - r.Start <= TimeSpan.FromDays(7), "Use un intervalo UTC de hasta siete días.");
            Commands.Text(r.Note, "Descripción");
            _ = await db.Couriers.FindAsync(r.CourierId) ?? throw new KeyNotFoundException();
            if (r.Blocked)
                TariffRules.Require(!await db.Orders.AnyAsync(o => o.CourierId == r.CourierId && o.AcceptedQuoteId != null && o.Status != OrderStatus.Delivered && o.Status != OrderStatus.Returned && o.Status != OrderStatus.Cancelled && o.ServiceAt < r.End && o.ReservationEnd > r.Start), "El bloqueo afectaría pedidos confirmados.");
            var x = new CapacitySlot { CourierId = r.CourierId, Start = r.Start, End = r.End, Blocked = r.Blocked, Note = r.Note.Trim() }; db.CapacitySlots.Add(x);
            return new { x.Id, x.Version, x.CourierId, x.Start, x.End, x.Blocked, x.Note };
        })).RequireAuthorization("Operate");
        api.MapGet("/tariffs", async (AppDbContext db) => (await db.TariffVersions.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync()).Select(Views.Tariff));
        api.MapPost("/tariffs", (TariffRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, () =>
        {
            Commands.Text(r.Name, "Nombre", 120); r.Rules.Validate();
            var x = new TariffVersion { Name = r.Name.Trim(), RulesJson = Json.Write(r.Rules) }; db.TariffVersions.Add(x); return Task.FromResult(Views.Tariff(x));
        })).RequireAuthorization("Admin");
        api.MapGet("/coverage", async (AppDbContext db) => (await db.CoverageZones.AsNoTracking().OrderBy(x => x.Level).ToListAsync()).Select(Views.Zone));
        api.MapPost("/coverage", (ZoneRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, () =>
        {
            var x = new CoverageZone(); SetZone(x, r); db.CoverageZones.Add(x); return Task.FromResult<object>(Commands.View(() => Views.Zone(x)));
        })).RequireAuthorization("Admin");
        api.MapPut("/coverage/{id:guid}", (Guid id, ZoneRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var x = await db.CoverageZones.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version); SetZone(x, r); return Commands.View(() => Views.Zone(x));
        })).RequireAuthorization("Admin");
        api.MapGet("/audit", async (AppDbContext db, Guid? entityId) => await db.Audit.AsNoTracking().Where(x => entityId == null || x.EntityId == entityId).OrderByDescending(x => x.CreatedAt).Take(200).ToListAsync()).RequireAuthorization("Admin");
    }
    private static void SetCustomer(Customer x, CustomerRequest r)
    {
        Commands.Text(r.Name, "Nombre", 160); Commands.Text(r.Phone, "Teléfono", 40); Commands.Text(r.Address, "Dirección");
        TariffRules.Require(r.Email is null || (r.Email.Length <= 254 && System.Net.Mail.MailAddress.TryCreate(r.Email, out _)), "Correo inválido.");
        x.Name = r.Name.Trim(); x.Phone = r.Phone.Trim(); x.Email = r.Email; x.Address = r.Address.Trim(); x.Business = r.Business; x.Active = r.Active;
    }
    private static void SetCourier(Courier x, CourierRequest r)
    {
        Commands.Text(r.Name, "Nombre", 160); Commands.Text(r.Phone, "Teléfono", 40);
        TariffRules.Require(Enum.IsDefined(r.Status) && r.CapacityKg is > 0 and <= 100 && r.MaxConcurrentOrders is >= 1 and <= 20 && r.Restrictions.Length <= 1000, "Capacidad, estado o restricciones inválidos.");
        x.Name = r.Name.Trim(); x.Phone = r.Phone.Trim(); x.Status = r.Status; x.CapacityKg = r.CapacityKg; x.MaxConcurrentOrders = r.MaxConcurrentOrders; x.Restrictions = r.Restrictions;
    }
    public static Point Point(double lat, double lng)
    {
        TariffRules.Require(double.IsFinite(lat) && double.IsFinite(lng) && lat is >= -90 and <= 90 && lng is >= -180 and <= 180, "Coordenadas inválidas.");
        return new Point(lng, lat) { SRID = 4326 };
    }
    private static void SetZone(CoverageZone x, ZoneRequest r)
    {
        Commands.Text(r.Name, "Nombre", 160);
        TariffRules.Require(Enum.IsDefined(r.Level) && r.Modes.Length > 0 && r.Modes.All(Enum.IsDefined) && r.StartHour is >= 0 and <= 23 && r.EndHour is >= 0 and <= 24 && r.StartHour != r.EndHour, "Modalidades u horario inválidos.");
        TariffRules.Require(r.Coordinates.Length is >= 4 and <= 1000 && r.Coordinates.All(c => c.Length == 2), "Polígono inválido; use [longitud, latitud] y cierre el anillo.");
        var coords = r.Coordinates.Select(c => Point(c[1], c[0]).Coordinate).ToArray();
        TariffRules.Require(coords[0].Equals2D(coords[^1]), "Cierre el polígono repitiendo la primera coordenada.");
        var polygon = new Polygon(new LinearRing(coords)) { SRID = 4326 };
        TariffRules.Require(polygon.IsValid && !polygon.IsEmpty && polygon.Area > 0, "Polígono inválido o autointersectado.");
        x.Name = r.Name.Trim(); x.Level = r.Level; x.Boundary = polygon; x.ModesJson = Json.Write(r.Modes.Distinct()); x.StartHour = r.StartHour; x.EndHour = r.EndHour; x.Restrictions = r.Restrictions; x.Active = r.Active;
    }
}
