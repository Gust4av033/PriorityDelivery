using System.Globalization;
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
public record PriceLine(string Code, decimal Amount)
{
    public string? Concept { get; init; }
    public decimal? Quantity { get; init; }
    public string? Unit { get; init; }
    public decimal? Rate { get; init; }
    public string? Calculation { get; init; }
}
public record PriceResult(string Currency, IReadOnlyList<PriceLine> Lines, decimal Subtotal, decimal Tax, decimal Total)
{
    public decimal? TaxRate { get; init; }
}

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
    private static string ModeName(ServiceMode mode) => mode switch
    {
        ServiceMode.Standard => "Estándar",
        ServiceMode.Express => "Express",
        ServiceMode.Urgent => "Urgente directo",
        ServiceMode.Emergency => "Emergencia 24/7",
        _ => mode.ToString()
    };
    private static string Num(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    private static string Amount(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
    private static PriceLine Line(string code, decimal quantity, string unit, decimal rate, string concept, string calculation)
    {
        var amount = Money(quantity * rate);
        return new PriceLine(code, amount)
        {
            Concept = concept,
            Quantity = quantity,
            Unit = unit,
            Rate = rate,
            Calculation = calculation
        };
    }
    public static PriceResult Calculate(TariffRules rules, ServiceMode mode, Cargo cargo, PriceInput input)
    {
        rules.Validate(); ValidateCargo(cargo, rules);
        TariffRules.Require(Enum.IsDefined(mode), "Modalidad inválida.");
        TariffRules.Require(input.DeliveryKm >= 0 && input.PickupKm >= 0 && input.ReturnKm >= 0 && input.WaitMinutes >= 0 && input.NavigationMinutes > 0 && input.DeliveryKm <= 1000 && input.PickupKm <= 1000 && input.ReturnKm <= 1000 && input.WaitMinutes <= 1440 && input.NavigationMinutes <= 1440, "Distancia, espera o navegación inválida.");
        var price = rules.Modes[mode];
        var extraDeliveryKm = Math.Max(0, input.DeliveryKm - rules.IncludedKm);
        var extraPickupKm = Math.Max(0, input.PickupKm - rules.PickupIncludedKm);
        var extraWaitMinutes = Math.Max(0, input.WaitMinutes - rules.FreeWaitMinutes);
        var packageFee = cargo.Size switch { PackageSize.Medium => rules.MediumFee, PackageSize.Large => rules.LargeFee, _ => 0 };
        var packageName = cargo.Size switch { PackageSize.Medium => "mediano", PackageSize.Large => "grande", _ => "pequeño" };
        // Solo el tramo de entrega que excede el umbral configurable habilita retorno imputable.
        var maxReturnKm = Math.Max(0, input.DeliveryKm - rules.ReturnThresholdKm);
        var returnKm = input.Interdepartmental ? Math.Min(input.ReturnKm, maxReturnKm) : 0;
        var nightApplies = mode != ServiceMode.Emergency && IsNight(input.ServiceAt);

        var deliveryCalculation = extraDeliveryKm > 0
            ? $"({Num(input.DeliveryKm)} km − {Num(rules.IncludedKm)} km incluidos) = {Num(extraDeliveryKm)} km × USD {Num(price.PerKm)}/km = USD {Amount(Money(extraDeliveryKm * price.PerKm))}"
            : $"Sin excedente: {Num(input.DeliveryKm)} km dentro de los {Num(rules.IncludedKm)} km incluidos";
        var pickupCalculation = extraPickupKm > 0
            ? $"({Num(input.PickupKm)} km − {Num(rules.PickupIncludedKm)} km incluidos) = {Num(extraPickupKm)} km × USD {Num(rules.PickupPerKm)}/km = USD {Amount(Money(extraPickupKm * rules.PickupPerKm))}"
            : $"Sin excedente: {Num(input.PickupKm)} km dentro de los {Num(rules.PickupIncludedKm)} km incluidos";
        var waitCalculation = extraWaitMinutes > 0
            ? $"({input.WaitMinutes} min − {rules.FreeWaitMinutes} min incluidos) = {Num(extraWaitMinutes)} min × USD {Num(rules.WaitPerMinute)}/min = USD {Amount(Money(extraWaitMinutes * rules.WaitPerMinute))}"
            : $"Sin excedente: {input.WaitMinutes} min dentro de los {rules.FreeWaitMinutes} min incluidos";
        var returnCalculation = !input.Interdepartmental
            ? "No aplica: el servicio no fue marcado como interdepartamental"
            : input.DeliveryKm <= rules.ReturnThresholdKm
                ? $"No aplica: {Num(input.DeliveryKm)} km de entrega no superan el umbral de {Num(rules.ReturnThresholdKm)} km"
                : $"mín({Num(input.ReturnKm)} km de retorno, {Num(maxReturnKm)} km habilitados) = {Num(returnKm)} km × USD {Num(rules.ReturnPerKm)}/km = USD {Amount(Money(returnKm * rules.ReturnPerKm))}";
        var holidayCalculation = input.Holiday
            ? $"1 servicio × USD {Num(rules.HolidayFee)} = USD {Amount(Money(rules.HolidayFee))}"
            : "No aplica: el operador no declaró día festivo";
        var nightCalculation = nightApplies
            ? $"1 servicio × USD {Num(rules.NightFee)} = USD {Amount(Money(rules.NightFee))}"
            : mode == ServiceMode.Emergency
                ? "No aplica: Emergencia no acumula recargo nocturno"
                : "No aplica: inicio fuera de 21:00–06:00 (hora de El Salvador)";

        var lines = new List<PriceLine>
        {
            Line("base", 1, "servicio", price.Base, $"Tarifa base · {ModeName(mode)}", $"1 servicio × USD {Num(price.Base)} = USD {Amount(Money(price.Base))}"),
            Line("delivery", extraDeliveryKm, "km", price.PerKm, $"Km adicionales de entrega (incluye {Num(rules.IncludedKm)} km)", deliveryCalculation),
            Line("pickup", extraPickupKm, "km", rules.PickupPerKm, $"Km adicionales hasta recolección (incluye {Num(rules.PickupIncludedKm)} km)", pickupCalculation),
            Line("wait", extraWaitMinutes, "min", rules.WaitPerMinute, $"Espera adicional (incluye {rules.FreeWaitMinutes} min sin recargo)", waitCalculation),
            Line("package", 1, "envío", packageFee, $"Recargo por tamaño {packageName}", $"1 envío × USD {Num(packageFee)} = USD {Amount(Money(packageFee))}"),
            Line("return", returnKm, "km", rules.ReturnPerKm, $"Retorno interdepartamental (umbral de entrega: {Num(rules.ReturnThresholdKm)} km)", returnCalculation),
            Line("holiday", input.Holiday ? 1 : 0, "servicio", rules.HolidayFee, "Recargo por día festivo (declarado por el operador)", holidayCalculation),
            Line("night", nightApplies ? 1 : 0, "servicio", rules.NightFee, "Recargo nocturno (21:00–06:00 hora de El Salvador; no aplica a Emergencia)", nightCalculation)
        };
        var subtotal = lines.Sum(x => x.Amount);
        var tax = Money(subtotal * rules.TaxRate);
        return new PriceResult("USD", lines, subtotal, tax, subtotal + tax) { TaxRate = rules.TaxRate };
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
