using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public record RouteRequest(long OrderVersion, RouteTarget Target, double[][] Coordinates, int NavigationMinutes, decimal DistanceKm, decimal EstimatedCost, string Source, string SafetyNotes, string Reason, bool LocationConfirmed, bool SharedCompatible, bool AcceptNegativeMargin);

public static class RouteEndpoints
{
    public static void MapRoutes(this RouteGroupBuilder api)
    {
        api.MapGet("/orders/{id:guid}/routes", async (Guid id, AppDbContext db) =>
        {
            if (!await db.Orders.AnyAsync(x => x.Id == id)) throw new KeyNotFoundException();
            var routes = await db.OrderRoutes.AsNoTracking().Where(x => x.OrderId == id).OrderByDescending(x => x.CreatedAt).ToListAsync();
            return routes.Select(View);
        });
        api.MapGet("/orders/{id:guid}/route-evaluation", async (Guid id, Guid? courierId, AppDbContext db) =>
        {
            var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException();
            var selected = courierId ?? order.CourierId;
            var courier = selected.HasValue ? await db.Couriers.AsNoTracking().Include(x => x.Vehicle).SingleOrDefaultAsync(x => x.Id == selected) : null;
            var commitments = selected.HasValue ? await db.Orders.AsNoTracking().Where(x => x.CourierId == selected && x.Id != id && x.AcceptedQuoteId != null && x.Status != OrderStatus.Delivered && x.Status != OrderStatus.Returned && x.Status != OrderStatus.Cancelled).ToListAsync() : [];
            var device = selected.HasValue ? await db.TrackingDevices.AsNoTracking().SingleOrDefaultAsync(x => x.CourierId == selected && x.Active) : null;
            return new { courier = courier is null ? null : Views.Courier(courier), position = device?.LastPosition is null ? null : new { latitude = device.LastPosition.Y, longitude = device.LastPosition.X, capturedAt = device.LastValidAt, stale = device.LastValidAt < DateTimeOffset.UtcNow.AddMinutes(-2) }, capacityKg = courier?.Vehicle?.CapacityKg, orderWeightKg = Json.Read<Cargo>(order.CargoJson).WeightKg, exclusive = Workflow.Exclusive(order.Mode), commitments = commitments.Select(x => new { x.Id, x.Reference, x.Mode, x.Status, x.ServiceAt, x.ReservationEnd, x.DeliveryWindowEnd, weightKg = Json.Read<Cargo>(x.CargoJson).WeightKg }), navigationProviderConfigured = false, safetyReviewRequired = true, price = order.AcceptedTotal };
        });
        api.MapPost("/orders/{id:guid}/routes", (Guid id, RouteRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var order = await db.Orders.Include(x => x.Courier).SingleOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException(); Commands.Version(order, r.OrderVersion);
            TariffRules.Require(order.AcceptedQuoteId.HasValue && order.Courier is not null && !Workflow.IsTerminal(order.Status), "Planifique una ruta para un servicio confirmado activo.");
            TariffRules.Require(Enum.IsDefined(r.Target) && r.NavigationMinutes is > 0 and <= 1440 && r.DistanceKm is > 0 and <= 10000 && r.EstimatedCost is >= 0 and <= 1000000 && decimal.Round(r.DistanceKm, 2) == r.DistanceKm && decimal.Round(r.EstimatedCost, 2) == r.EstimatedCost, "Objetivo, distancia, tiempo o costo inválidos.");
            var effectiveStatus = order.Status == OrderStatus.Incident ? order.BeforeIncident ?? order.Status : order.Status;
            TariffRules.Require(r.Target == TrackingDetectionRules.Target(effectiveStatus) || effectiveStatus == OrderStatus.Confirmed && r.Target == RouteTarget.Pickup, "La ruta debe corresponder a la etapa actual del pedido.");
            Commands.Text(r.Source, "Fuente de navegación", 180); Commands.Text(r.SafetyNotes, "Revisión de seguridad y restricciones"); Commands.Text(r.Reason, "Motivo de ruta");
            TariffRules.Require(r.Coordinates.Length is >= 2 and <= 500 && r.Coordinates.All(x => x.Length == 2), "Use de 2 a 500 coordenadas [longitud,latitud].");
            var points = r.Coordinates.Select(p => CatalogEndpoints.Point(p[1], p[0])).ToArray();
            var target = r.Target == RouteTarget.Delivery ? order.Destination : order.Pickup;
            TariffRules.Require(TrackingDetectionRules.Meters(points[^1].Y, points[^1].X, target.Y, target.X) <= 100, "La ruta debe terminar en el punto correspondiente del pedido (tolerancia 100 m).");
            var device = await db.TrackingDevices.SingleOrDefaultAsync(x => x.CourierId == order.CourierId && x.Active); var now = DateTimeOffset.UtcNow;
            var fresh = device?.LastPosition is not null && device.LastValidAt >= now.AddMinutes(-2);
            if (fresh) TariffRules.Require(TrackingDetectionRules.Meters(points[0].Y, points[0].X, device!.LastPosition!.Y, device.LastPosition.X) <= 300, "El inicio de la ruta no coincide con la posición GPS reciente.");
            else TariffRules.Require(r.LocationConfirmed, "Sin GPS reciente, confirme manualmente la ubicación de inicio.");
            double lowerBound = 0; for (var i = 1; i < points.Length; i++) lowerBound += TrackingDetectionRules.Meters(points[i - 1].Y, points[i - 1].X, points[i].Y, points[i].X);
            TariffRules.Require((double)r.DistanceKm * 1000 + 50 >= lowerBound, "La distancia declarada es menor que la geometría planificada.");
            var quote = await db.Quotes.Include(x => x.TariffVersion).SingleAsync(x => x.Id == order.AcceptedQuoteId); var rules = Json.Read<TariffRules>(quote.TariffVersion.RulesJson);
            var start = order.ServiceAt > now ? order.ServiceAt.Value : now;
            var margin = Pricing.IsNight(start) ? rules.NightEtaMarginMinutes : rules.DayEtaMarginMinutes;
            var arrival = start.AddMinutes(r.NavigationMinutes + margin);
            if (r.Target == RouteTarget.Delivery && arrival < order.DeliveryWindowStart) arrival = order.DeliveryWindowStart.Value;
            var deadline = r.Target switch { RouteTarget.Pickup => order.PickupWindowEnd, RouteTarget.Delivery => order.DeliveryWindowEnd, _ => order.ReservationEnd };
            TariffRules.Require(arrival <= deadline && arrival <= order.ReservationEnd, "La ruta excede la ventana contractual o la reserva. Registre incidencia y resuelva compromisos.");
            var cargo = Json.Read<Cargo>(order.CargoJson); var vehicle = await VehicleEndpoints.CheckVehicle(db, order.Courier!, cargo, order.ReservationEnd!.Value);
            var commitments = await db.Orders.Where(x => x.CourierId == order.CourierId && x.Id != id && x.AcceptedQuoteId != null && x.Status != OrderStatus.Delivered && x.Status != OrderStatus.Returned && x.Status != OrderStatus.Cancelled).ToListAsync();
            TariffRules.Require(!commitments.Any(x => x.ReservationEnd < now), "Hay un compromiso vencido sin resolver.");
            var overlaps = commitments.Where(x => Workflow.Overlaps(start, order.ReservationEnd.Value, x.ServiceAt!.Value, x.ReservationEnd!.Value)).ToList();
            TariffRules.Require(overlaps.Count < order.Courier!.MaxConcurrentOrders && (overlaps.Count == 0 || !Workflow.Exclusive(order.Mode) && overlaps.All(x => !Workflow.Exclusive(x.Mode)) && r.SharedCompatible), "Ruta incompatible con compromisos/exclusividad; revise los servicios compartidos.");
            var totalWeight = overlaps.Sum(x => Json.Read<Cargo>(x.CargoJson).WeightKg) + cargo.WeightKg;
            TariffRules.Require(totalWeight <= vehicle.CapacityKg && totalWeight <= order.Courier.CapacityKg, "La ruta supera la capacidad física acumulada.");
            TariffRules.Require(vehicle.MaintenanceDueKm is null || vehicle.OdometerKm + r.DistanceKm < vehicle.MaintenanceDueKm, "La ruta alcanzaría el kilometraje de mantenimiento.");
            var estimatedMargin = order.AcceptedTotal!.Value - r.EstimatedCost;
            TariffRules.Require(estimatedMargin >= 0 || r.AcceptNegativeMargin, "Confirme expresamente el margen estimado negativo.");
            var evaluation = new { locationSource = fresh ? "device-gps" : "manual-operator", device?.LastValidAt, totalWeight, vehicle.CapacityKg, commitments = overlaps.Select(x => new { x.Id, x.ReservationEnd, x.DeliveryWindowEnd }), arrival, deadline, estimatedMargin, safetyReviewed = true, sharedReview = r.SharedCompatible, navigationSource = "manual-operator", r.Source };
            var route = new OrderRoute { OrderId = id, Target = r.Target, Path = new LineString(points.Select(x => x.Coordinate).ToArray()) { SRID = 4326 }, NavigationMinutes = r.NavigationMinutes, DistanceKm = r.DistanceKm, EstimatedCost = r.EstimatedCost, EstimatedMargin = estimatedMargin, Source = r.Source, SafetyNotes = r.SafetyNotes, Reason = r.Reason, EvaluationJson = Json.Write(evaluation), Actor = ctx.User.Identity!.Name! };
            db.OrderRoutes.Add(route);
            if (r.Target == RouteTarget.Delivery) order.UpdatedEta = arrival;
            db.Entry(order).Property(x => x.Status).IsModified = true;
            db.OrderEvents.Add(new OrderEvent { OrderId = id, From = order.Status, To = order.Status, Actor = ctx.User.Identity!.Name!, Note = $"Ruta {route.Id} revalorada; {r.Reason}" });
            return Commands.View(() => new { route = View(route), order = Views.Order(order) });
        })).RequireAuthorization("Operate");
    }
    private static object View(OrderRoute x) => new { x.Id, x.Target, coordinates = x.Path.Coordinates.Select(p => new[] { p.X, p.Y }), x.NavigationMinutes, x.DistanceKm, x.EstimatedCost, x.EstimatedMargin, x.Source, x.SafetyNotes, x.Reason, evaluation = Json.Read<object>(x.EvaluationJson), x.Actor, x.CreatedAt };
}
