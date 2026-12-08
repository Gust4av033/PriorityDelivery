using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public record VehicleRequest(long Version, string Plate, string Model, VehicleStatus Status, decimal CapacityKg, decimal MaxLengthCm, decimal MaxWidthCm, decimal MaxHeightCm, decimal OdometerKm, decimal? MaintenanceDueKm, DateTimeOffset? MaintenanceDueAt, string Notes);
public record VehicleAssignmentRequest(long Version, Guid VehicleId);
public record VehicleLogRequest(long Version, VehicleLogKind Kind, decimal? OdometerKm, decimal? Liters, decimal Amount, DateTimeOffset OccurredAt, string Description, Guid? OrderId, decimal? NextMaintenanceKm, DateTimeOffset? NextMaintenanceAt);

public static class VehicleEndpoints
{
    public static object VehicleView(Vehicle x) => new { x.Id, x.Version, x.Plate, x.Model, x.Status, x.CapacityKg, x.MaxLengthCm, x.MaxWidthCm, x.MaxHeightCm, x.OdometerKm, x.MaintenanceDueKm, x.MaintenanceDueAt, x.Notes, maintenanceDue = x.MaintenanceDueKm <= x.OdometerKm || x.MaintenanceDueAt <= DateTimeOffset.UtcNow };
    public static void MapVehicles(this RouteGroupBuilder api)
    {
        api.MapGet("/vehicles", async (AppDbContext db) => (await db.Vehicles.AsNoTracking().OrderBy(x => x.Plate).ToListAsync()).Select(VehicleView));
        api.MapGet("/vehicles/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var vehicle = await db.Vehicles.FindAsync(id) ?? throw new KeyNotFoundException();
            var logs = await db.VehicleLogs.AsNoTracking().Where(x => x.VehicleId == id).OrderByDescending(x => x.OccurredAt).Take(500).Select(x => new { x.Id, x.Kind, x.OrderId, x.LedgerEntryId, x.OdometerKm, x.Liters, x.Amount, x.OccurredAt, x.Description, x.Actor }).ToListAsync();
            return new { vehicle = VehicleView(vehicle), logs };
        });
        api.MapPost("/vehicles", (VehicleRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var x = new Vehicle(); SetVehicle(x, r); TariffRules.Require(!await db.Vehicles.AnyAsync(v => v.Plate == x.Plate), "La matrícula ya existe.");
            db.Vehicles.Add(x); return Commands.View(() => VehicleView(x));
        })).RequireAuthorization("Operate");
        api.MapPut("/vehicles/{id:guid}", (Guid id, VehicleRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var x = await db.Vehicles.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version);
            TariffRules.Require(r.OdometerKm == x.OdometerKm, "Registre kilometraje mediante un movimiento para conservar el historial.");
            var active = await db.Orders.Where(o => o.VehicleId == id && o.AcceptedQuoteId != null && o.Status != OrderStatus.Delivered && o.Status != OrderStatus.Returned && o.Status != OrderStatus.Cancelled).ToListAsync();
            TariffRules.Require(active.Count == 0 || (r.CapacityKg >= x.CapacityKg && r.MaxLengthCm >= x.MaxLengthCm && r.MaxWidthCm >= x.MaxWidthCm && r.MaxHeightCm >= x.MaxHeightCm), "No reduzca la capacidad con pedidos comprometidos.");
            TariffRules.Require(!await db.Vehicles.AnyAsync(v => v.Id != id && v.Plate == r.Plate.Trim().ToUpperInvariant()), "La matrícula ya existe.");
            if (x.Status == VehicleStatus.Ready && r.Status != VehicleStatus.Ready)
                foreach (var order in active.Where(o => o.Status != OrderStatus.Incident))
                {
                    order.BeforeIncident = order.Status; order.Status = OrderStatus.Incident;
                    db.OrderEvents.Add(new OrderEvent { OrderId = order.Id, From = order.BeforeIncident.Value, To = order.Status, Actor = ctx.User.Identity!.Name!, Note = "Vehículo fuera de disponibilidad: " + r.Notes });
                }
            SetVehicle(x, r); return Commands.View(() => VehicleView(x));
        })).RequireAuthorization("Operate");
        api.MapPost("/couriers/{id:guid}/vehicle", (Guid id, VehicleAssignmentRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var courier = await db.Couriers.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(courier, r.Version);
            var vehicle = await db.Vehicles.FindAsync(r.VehicleId) ?? throw new KeyNotFoundException();
            TariffRules.Require(vehicle.Status == VehicleStatus.Ready, "El vehículo no está disponible.");
            TariffRules.Require(!await db.Couriers.AnyAsync(c => c.Id != id && c.VehicleId == vehicle.Id), "El vehículo pertenece a otro perfil de repartidor.");
            TariffRules.Require(!await db.Orders.AnyAsync(o => o.CourierId == id && o.AcceptedQuoteId != null && o.Status != OrderStatus.Delivered && o.Status != OrderStatus.Returned && o.Status != OrderStatus.Cancelled), "Reasigne o cierre los compromisos antes de cambiar el vehículo del perfil.");
            courier.VehicleId = vehicle.Id; return Commands.View(() => Views.Courier(courier));
        })).RequireAuthorization("Operate");
        api.MapPost("/vehicles/{id:guid}/logs", (Guid id, VehicleLogRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var x = await db.Vehicles.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version);
            Commands.Text(r.Description, "Concepto", 1000);
            TariffRules.Require(Enum.IsDefined(r.Kind) && r.Amount is >= 0 and <= 1000000 && Pricing.Money(r.Amount) == r.Amount && r.OccurredAt.Offset == TimeSpan.Zero && r.OccurredAt <= DateTimeOffset.UtcNow && r.OccurredAt > DateTimeOffset.UtcNow.AddYears(-5), "Movimiento o fecha inválidos.");
            TariffRules.Require(r.Kind != VehicleLogKind.Fuel || r.Liters is > 0 and <= 1000, "Indique litros de combustible.");
            TariffRules.Require(r.Kind != VehicleLogKind.Odometer || r.OdometerKm.HasValue && r.Amount == 0, "Una lectura requiere kilometraje y no registra un importe.");
            TariffRules.Require(r.Kind == VehicleLogKind.Odometer || r.Amount > 0, "Registre el costo real del movimiento.");
            if (r.OdometerKm.HasValue)
            {
                TariffRules.Require(r.OdometerKm >= x.OdometerKm && r.OdometerKm <= 10000000, "El kilometraje no puede retroceder.");
                var latest = await db.VehicleLogs.Where(l => l.VehicleId == id && l.OdometerKm != null).MaxAsync(l => (DateTimeOffset?)l.OccurredAt);
                TariffRules.Require(latest == null || r.OccurredAt >= latest, "La lectura debe ser posterior a la última registrada.");
                x.OdometerKm = r.OdometerKm.Value;
            }
            if (r.OrderId.HasValue) TariffRules.Require(await db.Orders.AnyAsync(o => o.Id == r.OrderId && o.VehicleId == id), "El pedido no está vinculado a este vehículo.");
            if (r.Kind == VehicleLogKind.Maintenance)
            {
                TariffRules.Require(r.NextMaintenanceKm == null || r.NextMaintenanceKm > x.OdometerKm, "El próximo mantenimiento debe ser posterior al kilometraje actual.");
                TariffRules.Require(r.NextMaintenanceAt == null || r.NextMaintenanceAt.Value.Offset == TimeSpan.Zero && r.NextMaintenanceAt > r.OccurredAt, "Fecha de próximo mantenimiento inválida.");
                x.MaintenanceDueKm = r.NextMaintenanceKm; x.MaintenanceDueAt = r.NextMaintenanceAt;
            }
            var log = new VehicleLog { VehicleId = id, OrderId = r.OrderId, Kind = r.Kind, OdometerKm = r.OdometerKm, Liters = r.Kind == VehicleLogKind.Fuel ? r.Liters : null, Amount = r.Amount, OccurredAt = r.OccurredAt, Description = r.Description, Actor = ctx.User.Identity!.Name! };
            if (r.Amount > 0)
            {
                var entry = new LedgerEntry { VehicleId = id, OrderId = r.OrderId, Amount = r.Amount, Kind = "Cost", Description = $"{x.Plate} · {r.Kind}: {r.Description}", OccurredAt = r.OccurredAt };
                db.Ledger.Add(entry); log.LedgerEntryId = entry.Id;
            }
            db.VehicleLogs.Add(log); db.Entry(x).Property(v => v.Notes).IsModified = true;
            return Commands.View(() => new { logId = log.Id, ledgerEntryId = log.LedgerEntryId, vehicle = VehicleView(x) });
        })).RequireAuthorization("Operate");
    }
    public static async Task<Vehicle> CheckVehicle(AppDbContext db, Courier courier, Cargo cargo, DateTimeOffset serviceAt)
    {
        var vehicle = courier.VehicleId.HasValue ? await db.Vehicles.FindAsync(courier.VehicleId.Value) : null;
        TariffRules.Require(vehicle != null, "Asigne un vehículo al repartidor antes de confirmar.");
        TariffRules.Require(vehicle!.Status == VehicleStatus.Ready && !(vehicle.MaintenanceDueKm <= vehicle.OdometerKm) && !(vehicle.MaintenanceDueAt <= serviceAt), "El vehículo está fuera de servicio o tiene mantenimiento vencido.");
        TariffRules.Require(cargo.WeightKg <= vehicle.CapacityKg && cargo.LengthCm <= vehicle.MaxLengthCm && cargo.WidthCm <= vehicle.MaxWidthCm && cargo.HeightCm <= vehicle.MaxHeightCm, "La mercancía supera la capacidad física registrada del vehículo.");
        return vehicle;
    }
    private static void SetVehicle(Vehicle x, VehicleRequest r)
    {
        Commands.Text(r.Plate, "Matrícula", 30); Commands.Text(r.Model, "Modelo", 160); TariffRules.Require(Enum.IsDefined(r.Status) && r.Notes.Length <= 1000, "Estado u observaciones inválidos.");
        TariffRules.Require(r.CapacityKg is > 0 and <= 100 && r.MaxLengthCm is > 0 and <= 300 && r.MaxWidthCm is > 0 and <= 300 && r.MaxHeightCm is > 0 and <= 300 && r.OdometerKm is >= 0 and <= 10000000, "Capacidad o kilometraje inválidos.");
        TariffRules.Require(r.MaintenanceDueKm == null || r.MaintenanceDueKm > 0, "Kilometraje de mantenimiento inválido.");
        TariffRules.Require(r.MaintenanceDueAt == null || r.MaintenanceDueAt.Value.Offset == TimeSpan.Zero, "La fecha debe ser UTC.");
        x.Plate = r.Plate.Trim().ToUpperInvariant(); x.Model = r.Model; x.Status = r.Status; x.CapacityKg = r.CapacityKg; x.MaxLengthCm = r.MaxLengthCm; x.MaxWidthCm = r.MaxWidthCm; x.MaxHeightCm = r.MaxHeightCm; x.OdometerKm = r.OdometerKm; x.MaintenanceDueKm = r.MaintenanceDueKm; x.MaintenanceDueAt = r.MaintenanceDueAt; x.Notes = r.Notes;
    }
}
