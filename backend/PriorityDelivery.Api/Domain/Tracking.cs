using NetTopologySuite.Geometries;

namespace PriorityDelivery.Api.Domain;

public class TrackingDevice : Entity
{
    public Guid CourierId { get; set; }
    public Courier Courier { get; set; } = null!;
    public string Name { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public bool Active { get; set; } = true;
    public string RevocationReason { get; set; } = "";
    public long LastSequence { get; set; } = -1;
    public DateTimeOffset? LastCapturedAt { get; set; }
    public DateTimeOffset? LastReceivedAt { get; set; }
    public DateTimeOffset? LastValidAt { get; set; }
    public Point? LastPosition { get; set; }
}
public class TelemetryEvent : Entity
{
    public Guid DeviceId { get; set; }
    public TrackingDevice Device { get; set; } = null!;
    public Guid EventId { get; set; }
    public Guid? OrderId { get; set; }
    public DeliveryOrder? Order { get; set; }
    public long Sequence { get; set; }
    public DateTimeOffset CapturedAt { get; set; }
    public Point Position { get; set; } = null!;
    public double AccuracyMeters { get; set; }
    public double? SpeedMetersPerSecond { get; set; }
    public double? HeadingDegrees { get; set; }
    public string Fingerprint { get; set; } = "";
    public bool Late { get; set; }
}
public enum RouteTarget { Pickup, Delivery, Return }
public class OrderRoute : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public RouteTarget Target { get; set; }
    public LineString Path { get; set; } = null!;
    public int NavigationMinutes { get; set; }
    public decimal DistanceKm { get; set; }
    public decimal EstimatedCost { get; set; }
    public decimal EstimatedMargin { get; set; }
    public string Source { get; set; } = "";
    public string SafetyNotes { get; set; } = "";
    public string Reason { get; set; } = "";
    public string EvaluationJson { get; set; } = "";
    public string Actor { get; set; } = "";
}
public class TrackingState : Entity
{
    public OrderStatus? LastOrderStatus { get; set; }
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public DateTimeOffset MonitoringSince { get; set; }
    public DateTimeOffset? LastValidAt { get; set; }
    public Point? LastPosition { get; set; }
    public DateTimeOffset? StationarySince { get; set; }
    public Point? StationaryAnchor { get; set; }
    public double AnchorAccuracy { get; set; }
    public bool StopRaised { get; set; }
    public bool ProlongedRaised { get; set; }
    public bool LossRaised { get; set; }
    public DateTimeOffset? DeviationSince { get; set; }
    public bool DeviationRaised { get; set; }
    public Guid? ActiveRouteId { get; set; }
    public int ApproachedTargets { get; set; }
}
public class TrackingNotice : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public string Kind { get; set; } = "";
    public string Message { get; set; } = "";
    public string DedupKey { get; set; } = "";
    public bool CustomerRelevant { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public Guid TariffVersionId { get; set; }
    public TariffVersion TariffVersion { get; set; } = null!;
}
public class NoticeAcknowledgement : Entity
{
    public Guid NoticeId { get; set; }
    public TrackingNotice Notice { get; set; } = null!;
    public string Actor { get; set; } = "";
}

public record GpsSample(DateTimeOffset At, double Latitude, double Longitude, double Accuracy, double? Speed);
public record TrackingDetection(string Kind, DateTimeOffset EpisodeAt, bool Relevant);
public static class TrackingDetectionRules
{
    public static bool Monitored(OrderStatus status) => status is OrderStatus.ToPickup or OrderStatus.AtPickup or OrderStatus.Collected or OrderStatus.InTransit or OrderStatus.AtDelivery or OrderStatus.Returning or OrderStatus.Incident;
    public static bool Traveling(OrderStatus status) => status is OrderStatus.ToPickup or OrderStatus.Collected or OrderStatus.InTransit or OrderStatus.Returning;
    public static RouteTarget Target(OrderStatus status) => status is OrderStatus.ToPickup or OrderStatus.AtPickup ? RouteTarget.Pickup : status == OrderStatus.Returning ? RouteTarget.Return : RouteTarget.Delivery;
    public static IReadOnlyList<TrackingDetection> Apply(TrackingState state, GpsSample sample, OrderStatus status, TariffRules rules, double targetDistance, double? routeDistance, Guid? routeId)
    {
        var events = new List<TrackingDetection>();
        if (sample.Accuracy > rules.MaxGpsAccuracyMeters || sample.At <= state.LastValidAt) return events;
        if (state.LastOrderStatus != status) { ResetMotion(state); state.LastOrderStatus = status; }
        var gap = state.LastValidAt.HasValue && sample.At - state.LastValidAt > TimeSpan.FromSeconds(rules.MaxGpsGapSeconds);
        if (state.LossRaised) { events.Add(new("LocationRestored", sample.At, true)); state.LossRaised = false; }
        var point = new Point(sample.Longitude, sample.Latitude) { SRID = 4326 };
        if (gap) ResetMotion(state);
        if (Traveling(status))
        {
            var radius = Math.Max(rules.StationaryRadiusMeters, state.AnchorAccuracy + sample.Accuracy);
            var moving = sample.Speed > rules.MovementSpeedMetersPerSecond || state.StationaryAnchor is not null && Meters(state.StationaryAnchor.Y, state.StationaryAnchor.X, sample.Latitude, sample.Longitude) > radius;
            if (moving)
            {
                if (state.StopRaised) events.Add(new("MovementRestored", sample.At, false));
                ResetStationary(state);
            }
            else
            {
                if (!state.StationarySince.HasValue) { state.StationarySince = sample.At; state.StationaryAnchor = point; state.AnchorAccuracy = sample.Accuracy; }
                var elapsed = sample.At - state.StationarySince!.Value;
                if (!state.StopRaised && elapsed >= TimeSpan.FromMinutes(rules.StopMinutes)) { state.StopRaised = true; events.Add(new("Stopped", state.StationarySince.Value, false)); }
                if (!state.ProlongedRaised && elapsed >= TimeSpan.FromMinutes(rules.ProlongedStopMinutes)) { state.ProlongedRaised = true; events.Add(new("ProlongedStop", state.StationarySince.Value, true)); }
            }
            var bit = 1 << (int)Target(status);
            if (targetDistance + sample.Accuracy <= rules.ApproachMeters && (state.ApproachedTargets & bit) == 0)
            { state.ApproachedTargets |= bit; events.Add(new("Approaching" + Target(status), sample.At, false)); }
            if (state.ActiveRouteId != routeId) { state.DeviationSince = null; state.DeviationRaised = false; state.ActiveRouteId = routeId; }
            if (routeDistance - sample.Accuracy > rules.DeviationMeters)
            {
                state.DeviationSince ??= sample.At;
                if (!state.DeviationRaised && sample.At - state.DeviationSince >= TimeSpan.FromSeconds(rules.SustainedDeviationSeconds))
                { state.DeviationRaised = true; events.Add(new("RouteDeviation", state.DeviationSince.Value, true)); }
            }
            else
            {
                if (state.DeviationRaised) events.Add(new("RouteRestored", sample.At, false));
                state.DeviationSince = null; state.DeviationRaised = false;
            }
        }
        else ResetMotion(state);
        state.LastPosition = point; state.LastValidAt = sample.At;
        return events;
    }
    public static TrackingDetection? Loss(TrackingState state, DateTimeOffset now, TariffRules rules)
    {
        var since = state.LastValidAt ?? state.MonitoringSince;
        if (state.LossRaised || now - since < TimeSpan.FromMinutes(rules.LocationLossMinutes)) return null;
        state.LossRaised = true; ResetMotion(state); return new("LocationLost", since, true);
    }
    private static void ResetMotion(TrackingState state)
    { ResetStationary(state); state.DeviationSince = null; state.DeviationRaised = false; }
    private static void ResetStationary(TrackingState state)
    { state.StationarySince = null; state.StationaryAnchor = null; state.StopRaised = false; state.ProlongedRaised = false; }
    public static double Meters(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var a = Math.Pow(Math.Sin(Rad(lat2 - lat1) / 2), 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Pow(Math.Sin(Rad(lon2 - lon1) / 2), 2);
        return 6371008.8 * 2 * Math.Atan2(Math.Sqrt(Math.Clamp(a, 0, 1)), Math.Sqrt(Math.Clamp(1 - a, 0, 1)));
    }
    public static double DistanceToPath(Point point, LineString path)
    {
        // Proyección local métrica, suficiente para umbrales operativos de cientos de metros.
        var lat = point.Y * Math.PI / 180; var scaleX = 111195.08 * Math.Cos(lat); const double scaleY = 111195.08;
        var best = double.MaxValue;
        for (var i = 1; i < path.NumPoints; i++)
        {
            var a = path.GetCoordinateN(i - 1); var b = path.GetCoordinateN(i);
            var ax = (a.X - point.X) * scaleX; var ay = (a.Y - point.Y) * scaleY;
            var bx = (b.X - point.X) * scaleX; var by = (b.Y - point.Y) * scaleY;
            var dx = bx - ax; var dy = by - ay; var length = dx * dx + dy * dy;
            var t = length == 0 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / length, 0, 1);
            best = Math.Min(best, Math.Sqrt(Math.Pow(ax + t * dx, 2) + Math.Pow(ay + t * dy, 2)));
        }
        return best;
    }
}
