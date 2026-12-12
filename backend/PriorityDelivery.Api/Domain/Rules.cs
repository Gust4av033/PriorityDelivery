using System.Text.Json;
using System.Text.Json.Serialization;

namespace PriorityDelivery.Api.Domain;

public enum ServiceMode { Standard, Express, Urgent, Emergency }
public enum PackageSize { Small, Medium, Large }
public enum OrderStatus { Requested, Quoted, PendingConfirmation, Scheduled, Confirmed, ToPickup, AtPickup, Collected, InTransit, AtDelivery, Delivered, Incident, Returning, Returned, Cancelled }
public enum CourierStatus { Available, AvailableOnRoute, Busy, Exclusive, OffDuty }
public enum CoverageLevel { A, B, C }

public sealed class RuleViolation(string message) : Exception(message);
public sealed class Conflict(string message) : Exception(message);

public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T Read<T>(string value) => JsonSerializer.Deserialize<T>(value, Options) ?? throw new RuleViolation("Datos inválidos.");
}

public record ModePrice(decimal Base, decimal PerKm);
public record TariffRules
{
    public Dictionary<ServiceMode, ModePrice> Modes { get; init; } = new()
    {
        [ServiceMode.Standard] = new(3.50m, .35m),
        [ServiceMode.Express] = new(5m, .45m),
        [ServiceMode.Urgent] = new(7.50m, .55m),
        [ServiceMode.Emergency] = new(10m, .65m)
    };
    public decimal IncludedKm { get; init; } = 3;
    public decimal PickupIncludedKm { get; init; } = 2;
    public decimal PickupPerKm { get; init; } = .35m;
    public int FreeWaitMinutes { get; init; } = 10;
    public decimal WaitPerMinute { get; init; } = .15m;
    public decimal MediumFee { get; init; } = 1;
    public decimal LargeFee { get; init; } = 2.50m;
    public decimal ReturnPerKm { get; init; } = .25m;
    public decimal ReturnThresholdKm { get; init; } = 20;
    public decimal HolidayFee { get; init; } = 3;
    public decimal NightFee { get; init; } = 0;
    public decimal TaxRate { get; init; } = 0;
    public int DayEtaMarginMinutes { get; init; } = 15;
    public int NightEtaMarginMinutes { get; init; } = 5;
    public decimal MaxDeclaredValue { get; init; } = 100;
    public decimal MaxAccumulatedValue { get; init; } = 150;
    public decimal MaxWeightKg { get; init; } = 5;
    public decimal MaxLengthCm { get; init; } = 38;
    public decimal MaxWidthCm { get; init; } = 28;
    public decimal MaxHeightCm { get; init; } = 26;
    public int QuoteValidityMinutes { get; init; } = 30;
    public int StopMinutes { get; init; } = 3;
    public int ProlongedStopMinutes { get; init; } = 7;
    public int DeviationMeters { get; init; } = 200;
    public int ApproachMeters { get; init; } = 300;
    public int LocationLossMinutes { get; init; } = 2;
    public int MaxGpsAccuracyMeters { get; init; } = 50;
    public int StationaryRadiusMeters { get; init; } = 25;
    public double MovementSpeedMetersPerSecond { get; init; } = 1.5;
    public int SustainedDeviationSeconds { get; init; } = 60;
    public int MaxGpsGapSeconds { get; init; } = 90;

    public void Validate()
    {
        Require(Modes.Count == 4 && Enum.GetValues<ServiceMode>().All(Modes.ContainsKey), "Configure las cuatro modalidades.");
        Require(Modes.Values.All(x => x.Base >= 0 && x.PerKm >= 0), "Las tarifas no pueden ser negativas.");
        Require(new[] { IncludedKm, PickupIncludedKm, PickupPerKm, WaitPerMinute, MediumFee, LargeFee, ReturnPerKm,
            ReturnThresholdKm, HolidayFee, NightFee, TaxRate }.All(x => x >= 0), "Los parámetros no pueden ser negativos.");
        Require(TaxRate <= 1 && FreeWaitMinutes >= 0 && DayEtaMarginMinutes >= 0 && NightEtaMarginMinutes >= 0, "Impuestos o márgenes inválidos.");
        Require(MaxDeclaredValue > 0 && MaxAccumulatedValue >= MaxDeclaredValue && MaxWeightKg > 0 && MaxLengthCm > 0 && MaxWidthCm > 0 && MaxHeightCm > 0, "Límites de mercancía inválidos.");
        Require(QuoteValidityMinutes is > 0 and <= 1440 && StopMinutes > 0 && ProlongedStopMinutes >= StopMinutes && DeviationMeters > 0 && ApproachMeters > 0 && LocationLossMinutes > 0, "Umbrales inválidos.");
        Require(MaxGpsAccuracyMeters is > 0 and <= 200 && StationaryRadiusMeters is > 0 and <= 200 && MovementSpeedMetersPerSecond is > 0 and <= 10 && SustainedDeviationSeconds is >= 10 and <= 600 && MaxGpsGapSeconds is >= 5 and <= 120, "Precisión o umbrales GPS inválidos.");
    }
    public static void Require(bool valid, string message) { if (!valid) throw new RuleViolation(message); }
}

public record Cargo(string Description, PackageSize Size, decimal WeightKg, decimal LengthCm, decimal WidthCm, decimal HeightCm, decimal DeclaredValue, string ExteriorCondition, string? Seal);
public record PriceInput(decimal DeliveryKm, decimal PickupKm, int WaitMinutes, decimal ReturnKm, bool Interdepartmental, bool Holiday, DateTimeOffset ServiceAt, int NavigationMinutes);
public record PriceLine(string Code, decimal Amount);
public record PriceResult(string Currency, IReadOnlyList<PriceLine> Lines, decimal Subtotal, decimal Tax, decimal Total);

public static class Pricing
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/El_Salvador");
    public static bool IsNight(DateTimeOffset at) { var hour = TimeZoneInfo.ConvertTime(at, Zone).Hour; return hour < 6 || hour >= 21; }
    public static decimal Money(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    public static void ValidateCargo(Cargo cargo, TariffRules rules)
    {
        TariffRules.Require(!string.IsNullOrWhiteSpace(cargo.Description) && cargo.Description.Length <= 1000 && !string.IsNullOrWhiteSpace(cargo.ExteriorCondition), "Declare el contenido y estado exterior.");
        TariffRules.Require(Enum.IsDefined(cargo.Size), "Tamaño inválido.");
        TariffRules.Require(cargo.WeightKg > 0 && cargo.WeightKg <= rules.MaxWeightKg && cargo.DeclaredValue >= 0 && cargo.DeclaredValue <= rules.MaxDeclaredValue, "Mercancía fuera de los límites provisionales de peso o valor.");
        TariffRules.Require(cargo.LengthCm > 0 && cargo.LengthCm <= rules.MaxLengthCm && cargo.WidthCm > 0 && cargo.WidthCm <= rules.MaxWidthCm && cargo.HeightCm > 0 && cargo.HeightCm <= rules.MaxHeightCm, "Dimensiones fuera de los límites provisionales.");
    }
    public static PriceResult Calculate(TariffRules rules, ServiceMode mode, Cargo cargo, PriceInput input)
    {
        rules.Validate(); ValidateCargo(cargo, rules);
        TariffRules.Require(Enum.IsDefined(mode), "Modalidad inválida.");
        TariffRules.Require(input.DeliveryKm >= 0 && input.PickupKm >= 0 && input.ReturnKm >= 0 && input.WaitMinutes >= 0 && input.NavigationMinutes > 0 && input.DeliveryKm <= 1000 && input.PickupKm <= 1000 && input.ReturnKm <= 1000 && input.WaitMinutes <= 1440 && input.NavigationMinutes <= 1440, "Distancia, espera o navegación inválida.");
        var price = rules.Modes[mode];
        // Solo el tramo de entrega que excede 20 km habilita retorno imputable.
        var returnKm = input.Interdepartmental ? Math.Min(input.ReturnKm, Math.Max(0, input.DeliveryKm - rules.ReturnThresholdKm)) : 0;
        var lines = new List<PriceLine>
        {
            new("base", price.Base), new("delivery", Math.Max(0, input.DeliveryKm - rules.IncludedKm) * price.PerKm),
            new("pickup", Math.Max(0, input.PickupKm - rules.PickupIncludedKm) * rules.PickupPerKm),
            new("wait", Math.Max(0, input.WaitMinutes - rules.FreeWaitMinutes) * rules.WaitPerMinute),
            new("package", cargo.Size switch { PackageSize.Medium => rules.MediumFee, PackageSize.Large => rules.LargeFee, _ => 0 }),
            new("return", returnKm * rules.ReturnPerKm), new("holiday", input.Holiday ? rules.HolidayFee : 0),
            new("night", mode != ServiceMode.Emergency && IsNight(input.ServiceAt) ? rules.NightFee : 0)
        };
        lines = lines.Select(x => x with { Amount = Money(x.Amount) }).ToList();
        var subtotal = lines.Sum(x => x.Amount); var tax = Money(subtotal * rules.TaxRate);
        return new("USD", lines, subtotal, tax, subtotal + tax);
    }
}

public static class Workflow
{
    private static readonly Dictionary<OrderStatus, OrderStatus[]> Allowed = new()
    {
        [OrderStatus.Requested] = [OrderStatus.Quoted, OrderStatus.Cancelled],
        [OrderStatus.Quoted] = [OrderStatus.PendingConfirmation, OrderStatus.Cancelled],
        [OrderStatus.PendingConfirmation] = [OrderStatus.Scheduled, OrderStatus.Confirmed, OrderStatus.Cancelled],
        [OrderStatus.Scheduled] = [OrderStatus.Confirmed, OrderStatus.Cancelled],
        [OrderStatus.Confirmed] = [OrderStatus.ToPickup, OrderStatus.Incident, OrderStatus.Cancelled],
        [OrderStatus.ToPickup] = [OrderStatus.AtPickup, OrderStatus.Incident, OrderStatus.Cancelled],
        [OrderStatus.AtPickup] = [OrderStatus.Collected, OrderStatus.Incident, OrderStatus.Cancelled],
        [OrderStatus.Collected] = [OrderStatus.InTransit, OrderStatus.Incident, OrderStatus.Returning],
        [OrderStatus.InTransit] = [OrderStatus.AtDelivery, OrderStatus.Incident, OrderStatus.Returning],
        [OrderStatus.AtDelivery] = [OrderStatus.Delivered, OrderStatus.Incident, OrderStatus.Returning],
        [OrderStatus.Incident] = [OrderStatus.ToPickup, OrderStatus.AtPickup, OrderStatus.Collected, OrderStatus.InTransit, OrderStatus.AtDelivery, OrderStatus.Returning, OrderStatus.Cancelled],
        [OrderStatus.Returning] = [OrderStatus.Returned, OrderStatus.Incident]
    };
    public static bool IsTerminal(OrderStatus status) => status is OrderStatus.Delivered or OrderStatus.Returned or OrderStatus.Cancelled;
    public static bool Exclusive(ServiceMode mode) => mode is ServiceMode.Urgent or ServiceMode.Emergency;
    public static void Check(OrderStatus from, OrderStatus to)
    {
        if (!Allowed.TryGetValue(from, out var next) || !next.Contains(to)) throw new RuleViolation($"Transición inválida: {from} → {to}.");
    }
    public static bool Overlaps(DateTimeOffset start, DateTimeOffset end, DateTimeOffset otherStart, DateTimeOffset otherEnd) => start < otherEnd && otherStart < end;
}

// Los proveedores reales se conectarán aquí. No hay navegación ni tráfico simulado.
public record RouteEstimate(decimal DistanceKm, int DurationMinutes, string Provider, DateTimeOffset CalculatedAt);
public interface INavigationProvider { Task<RouteEstimate> EstimateAsync(double fromLat, double fromLng, double toLat, double toLng, CancellationToken cancellationToken); }
public record TrafficAssessment(string Provider, DateTimeOffset ObservedAt, int? DelayMinutes, string? Advisory);
public interface ITrafficProvider { Task<TrafficAssessment?> AssessAsync(IReadOnlyList<(double Latitude, double Longitude)> path, CancellationToken cancellationToken); }
public interface IMapProvider { Task<IReadOnlyList<(double Latitude, double Longitude)>> RouteGeometryAsync(double fromLat, double fromLng, double toLat, double toLng, CancellationToken cancellationToken); }
