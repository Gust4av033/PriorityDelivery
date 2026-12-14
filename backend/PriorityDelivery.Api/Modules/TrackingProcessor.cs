using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public sealed class TrackingProcessor(AppDbContext db)
{
    public async Task Process(DeliveryOrder order, TelemetryEvent sample)
    {
        if (!TrackingDetectionRules.Monitored(order.Status) || sample.Late) return;
        var quote = await db.Quotes.Include(x => x.TariffVersion).SingleAsync(x => x.Id == order.AcceptedQuoteId);
        var rules = Json.Read<TariffRules>(quote.TariffVersion.RulesJson); var state = await State(order);
        var target = TrackingDetectionRules.Target(order.Status);
        var destination = target == RouteTarget.Delivery ? order.Destination : order.Pickup;
        var route = await db.OrderRoutes.Where(x => x.OrderId == order.Id && x.Target == target && (order.AssignedAt == null || x.CreatedAt >= order.AssignedAt)).OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync();
        var detections = TrackingDetectionRules.Apply(state, new(sample.CapturedAt, sample.Position.Y, sample.Position.X, sample.AccuracyMeters, sample.SpeedMetersPerSecond), order.Status, rules,
            TrackingDetectionRules.Meters(sample.Position.Y, sample.Position.X, destination.Y, destination.X), route is null ? null : TrackingDetectionRules.DistanceToPath(sample.Position, route.Path), route?.Id);
        foreach (var detection in detections) await Notice(order, quote.TariffVersionId, detection);
    }
    // El invocador mantiene el mismo bloqueo transaccional que las escrituras operativas.
    public async Task<int> Sweep(DateTimeOffset now)
    {
        var orders = await db.Orders.Where(x => x.AcceptedQuoteId != null && x.Status != OrderStatus.Confirmed && x.Status != OrderStatus.Delivered && x.Status != OrderStatus.Returned && x.Status != OrderStatus.Cancelled).ToListAsync();
        var count = 0;
        foreach (var order in orders.Where(x => TrackingDetectionRules.Monitored(x.Status)))
        {
            // Sin dispositivo configurado no se afirma que se perdió una señal que nunca se esperaba.
            if (!await db.TrackingDevices.AnyAsync(x => x.CourierId == order.CourierId && x.Active)) continue;
            var quote = await db.Quotes.Include(x => x.TariffVersion).SingleAsync(x => x.Id == order.AcceptedQuoteId);
            var state = await State(order);
            var detection = TrackingDetectionRules.Loss(state, now, Json.Read<TariffRules>(quote.TariffVersion.RulesJson));
            if (detection is not null) { await Notice(order, quote.TariffVersionId, detection); count++; }
        }
        return count;
    }
    private async Task<TrackingState> State(DeliveryOrder order)
    {
        var state = db.TrackingStates.Local.FirstOrDefault(x => x.OrderId == order.Id) ?? await db.TrackingStates.SingleOrDefaultAsync(x => x.OrderId == order.Id);
        if (state is not null) return state;
        var since = await db.OrderEvents.Where(x => x.OrderId == order.Id && x.To == OrderStatus.ToPickup).MinAsync(x => (DateTimeOffset?)x.CreatedAt) ?? order.ConfirmedAt ?? DateTimeOffset.UtcNow;
        state = new TrackingState { OrderId = order.Id, MonitoringSince = since }; db.TrackingStates.Add(state); return state;
    }
    private async Task Notice(DeliveryOrder order, Guid tariffId, TrackingDetection detection)
    {
        var key = $"{order.Id}:{detection.Kind}:{detection.EpisodeAt.UtcTicks}";
        if (db.TrackingNotices.Local.Any(x => x.DedupKey == key) || await db.TrackingNotices.AnyAsync(x => x.DedupKey == key)) return;
        var message = detection.Kind switch
        {
            "Stopped" => "Inmovilidad observada durante el umbral configurado. Causa no determinada.",
            "ProlongedStop" => "Inmovilidad prolongada. Verificar estado y seguridad del servicio.",
            "MovementRestored" => "Se ha observado movimiento nuevamente.",
            "LocationLost" => "Sin ubicación válida durante el umbral configurado. Verificar conexión y dispositivo.",
            "LocationRestored" => "Se recibió nuevamente una ubicación válida.",
            "RouteDeviation" => "Posición fuera del corredor de la ruta planificada durante el umbral configurado.",
            "RouteRestored" => "La posición volvió al corredor de la ruta planificada.",
            "ApproachingPickup" => "Aproximación al punto de recolección.",
            "ApproachingReturn" => "Aproximación al punto de devolución.",
            _ => "Aproximación al punto de entrega."
        };
        db.TrackingNotices.Add(new TrackingNotice { OrderId = order.Id, Kind = detection.Kind, Message = message, DedupKey = key, OccurredAt = detection.EpisodeAt, TariffVersionId = tariffId, CustomerRelevant = detection.Relevant || Workflow.Exclusive(order.Mode) });
    }
}

public sealed class TrackingWatchdog(IServiceScopeFactory scopes, IHubContext<OperationsHub> hub, ILogger<TrackingWatchdog> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await using var tx = await db.Database.BeginTransactionAsync(stoppingToken);
                await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(71204701)", stoppingToken);
                var count = await scope.ServiceProvider.GetRequiredService<TrackingProcessor>().Sweep(DateTimeOffset.UtcNow);
                await db.SaveChangesAsync(stoppingToken); await tx.CommitAsync(stoppingToken);
                if (count > 0) await hub.Clients.All.SendAsync("operations.changed", new { at = DateTimeOffset.UtcNow }, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "No se pudo comprobar la vigencia de ubicaciones; se reintentará."); }
        }
    }
}
