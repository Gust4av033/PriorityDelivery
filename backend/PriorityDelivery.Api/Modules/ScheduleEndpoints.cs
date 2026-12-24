using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;
public record SlotUpdateRequest(long Version, DateTimeOffset Start, DateTimeOffset End, bool Blocked, string Note, bool Active, string Reason);
public record RecurringSlotRequest(Guid CourierId, DateOnly From, DateOnly Through, DayOfWeek[] Days, TimeOnly Start, TimeOnly End, bool Blocked, string Note);
public record ReservationRequest(long Version, Guid CourierId, DateTimeOffset ReservationEnd, string Reason, bool RouteReviewed);

public static class ScheduleEndpoints
{
    public static void MapSchedules(this RouteGroupBuilder api)
    {
        api.MapPut("/availability/{id:guid}", (Guid id, SlotUpdateRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var slot = await db.CapacitySlots.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(slot, r.Version); Validate(r.Start, r.End, r.Note); Commands.Text(r.Reason, "Motivo del cambio");
            slot.Start = r.Start; slot.End = r.End; slot.Blocked = r.Blocked; slot.Note = r.Note; slot.Active = r.Active; slot.ChangeReason = r.Reason;
            var slots = await db.CapacitySlots.Where(x => x.CourierId == slot.CourierId).ToListAsync();
            var orders = await Active(db, slot.CourierId);
            foreach (var order in orders) CheckSlots(slots, order.ServiceAt!.Value, order.ReservationEnd!.Value);
            return Commands.View(() => new { slot.Id, slot.Version, slot.Active, slot.Start, slot.End, slot.Note, slot.Blocked, slot.ChangeReason });
        })).RequireAuthorization("Operate");
        api.MapPost("/availability/recurring", (RecurringSlotRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            _ = await db.Couriers.FindAsync(r.CourierId) ?? throw new KeyNotFoundException(); Commands.Text(r.Note, "Descripción");
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Pricing.Zone).DateTime);
            TariffRules.Require(r.From >= today && r.Through >= r.From && r.Through.DayNumber - r.From.DayNumber < 90 && r.Through <= today.AddDays(180) && r.Days.Length is > 0 and <= 7 && r.Days.All(Enum.IsDefined) && r.Start != r.End, "Indique días e intervalo de hasta 90 días, dentro de los próximos 180 días.");
            var recurrenceId = Guid.NewGuid(); var created = new List<CapacitySlot>(); var orders = await Active(db, r.CourierId);
            for (var day = r.From; day <= r.Through; day = day.AddDays(1))
            {
                if (!r.Days.Contains(day.DayOfWeek)) continue;
                var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(r.Start, DateTimeKind.Unspecified), Pricing.Zone));
                var endDay = r.End < r.Start ? day.AddDays(1) : day;
                var end = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(endDay.ToDateTime(r.End, DateTimeKind.Unspecified), Pricing.Zone));
                if (r.Blocked) TariffRules.Require(!orders.Any(o => Workflow.Overlaps(start, end, o.ServiceAt!.Value, o.ReservationEnd!.Value)), "Un descanso recurrente afectaría pedidos confirmados.");
                TariffRules.Require(!await db.CapacitySlots.AnyAsync(x => x.CourierId == r.CourierId && x.Active && x.Start == start && x.End == end && x.Blocked == r.Blocked), "Ya existe un intervalo idéntico. No se duplicó la serie.");
                created.Add(new CapacitySlot { CourierId = r.CourierId, Start = start, End = end, Blocked = r.Blocked, Note = r.Note, RecurrenceId = recurrenceId });
            }
            TariffRules.Require(created.Count > 0, "El intervalo no contiene los días seleccionados."); db.CapacitySlots.AddRange(created); return new { recurrenceId, count = created.Count, ids = created.Select(x => x.Id) };
        })).RequireAuthorization("Operate");
        api.MapPost("/orders/{id:guid}/reservation", (Guid id, ReservationRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var order = await db.Orders.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(order, r.Version); Commands.Text(r.Reason, "Motivo de reserva");
            TariffRules.Require(order.AcceptedQuoteId.HasValue && !Workflow.IsTerminal(order.Status) && r.RouteReviewed, "Requiere un servicio activo y revisión de ruta/compromisos.");
            var effective = order.Status == OrderStatus.Incident ? order.BeforeIncident : order.Status; var reassigned = order.CourierId != r.CourierId;
            TariffRules.Require(!reassigned || effective is OrderStatus.Confirmed or OrderStatus.ToPickup or OrderStatus.AtPickup, "No se reasigna mercancía bajo custodia sin un procedimiento de transferencia. Resuelva la devolución primero.");
            var now = DateTimeOffset.UtcNow; var start = order.ServiceAt!.Value;
            TariffRules.Require(r.ReservationEnd.Offset == TimeSpan.Zero && r.ReservationEnd > now && r.ReservationEnd > start && r.ReservationEnd <= start.AddDays(1) && r.ReservationEnd >= order.UpdatedEta, "Reserva inválida o menor al ETA actual; máximo 24 horas desde inicio.");
            var courier = await db.Couriers.FindAsync(r.CourierId) ?? throw new KeyNotFoundException();
            TariffRules.Require(courier.Status is CourierStatus.Available or CourierStatus.AvailableOnRoute || !reassigned && courier.Status is CourierStatus.Busy or CourierStatus.Exclusive, "Repartidor no disponible.");
            CheckSlots(await db.CapacitySlots.Where(x => x.CourierId == courier.Id).ToListAsync(), start, r.ReservationEnd);
            var commitments = (await Active(db, courier.Id)).Where(x => x.Id != id).ToList();
            TariffRules.Require(!commitments.Any(x => x.ReservationEnd < now), "Hay otro servicio vencido sin resolver.");
            var overlaps = commitments.Where(x => Workflow.Overlaps(start, r.ReservationEnd, x.ServiceAt!.Value, x.ReservationEnd!.Value)).ToList();
            TariffRules.Require(overlaps.Count < courier.MaxConcurrentOrders && (overlaps.Count == 0 || !Workflow.Exclusive(order.Mode) && overlaps.All(x => !Workflow.Exclusive(x.Mode))), "La reserva invade capacidad o exclusividad.");
            var cargo = Json.Read<Cargo>(order.CargoJson); var vehicle = await VehicleEndpoints.CheckVehicle(db, courier, cargo, r.ReservationEnd);
            var cargos = overlaps.Select(x => Json.Read<Cargo>(x.CargoJson)).Append(cargo).ToArray();
            var ids = overlaps.Select(x => x.AcceptedQuoteId).Append(order.AcceptedQuoteId).ToArray();
            var quotes = await db.Quotes.Include(x => x.TariffVersion).Where(x => ids.Contains(x.Id)).ToListAsync();
            var maxValue = quotes.Min(x => Json.Read<TariffRules>(x.TariffVersion.RulesJson).MaxAccumulatedValue);
            TariffRules.Require(cargos.Sum(x => x.WeightKg) <= Math.Min(vehicle.CapacityKg, courier.CapacityKg) && cargos.Sum(x => x.DeclaredValue) <= maxValue, "La reserva excede peso o valor acumulado.");
            var previous = order.CourierId; order.CourierId = courier.Id; order.VehicleId = vehicle.Id; order.ReservationEnd = r.ReservationEnd;
            if (reassigned)
            {
                order.AssignedAt = now;
                var state = await db.TrackingStates.SingleOrDefaultAsync(x => x.OrderId == id);
                if (state is not null) db.Entry(state).CurrentValues.SetValues(new TrackingState { Id = state.Id, Version = state.Version, CreatedAt = state.CreatedAt, OrderId = id, MonitoringSince = now });
            }
            db.OrderEvents.Add(new OrderEvent { OrderId = id, From = order.Status, To = order.Status, Actor = ctx.User.Identity!.Name!, Note = $"Reserva hasta {r.ReservationEnd:O}; repartidor {previous} → {courier.Id}. {r.Reason}" });
            return Commands.View(() => Views.Order(order));
        })).RequireAuthorization("Operate");
    }
    private static Task<List<DeliveryOrder>> Active(AppDbContext db, Guid courierId) => db.Orders.Where(o => o.CourierId == courierId && o.AcceptedQuoteId != null && o.Status != OrderStatus.Delivered && o.Status != OrderStatus.Returned && o.Status != OrderStatus.Cancelled).ToListAsync();
    private static void Validate(DateTimeOffset start, DateTimeOffset end, string note) { Commands.Text(note, "Descripción"); TariffRules.Require(start.Offset == TimeSpan.Zero && end.Offset == TimeSpan.Zero && start < end && end - start <= TimeSpan.FromDays(7), "Use un intervalo UTC de hasta siete días."); }
    private static void CheckSlots(IEnumerable<CapacitySlot> slots, DateTimeOffset start, DateTimeOffset end) => TariffRules.Require(slots.Any(s => s.Active && !s.Blocked && s.Start <= start && s.End >= end) && !slots.Any(s => s.Active && s.Blocked && Workflow.Overlaps(start, end, s.Start, s.End)), "El cambio dejaría un pedido sin horario de trabajo o afectado por un bloqueo.");
}
