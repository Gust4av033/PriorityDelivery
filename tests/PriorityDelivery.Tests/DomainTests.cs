using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Modules;
using Xunit;

namespace PriorityDelivery.Tests;

public class DomainTests
{
    private static readonly Cargo Small = new("Documentos", PackageSize.Small, 1, 20, 15, 2, 20, "Íntegro", null);
    private static readonly PriceInput Day = new(3, 2, 10, 0, false, false, DateTimeOffset.Parse("2026-12-08T18:00:00Z"), 30);
    [Theory]
    [InlineData(ServiceMode.Standard, 3.50)]
    [InlineData(ServiceMode.Express, 5)]
    [InlineData(ServiceMode.Urgent, 7.50)]
    [InlineData(ServiceMode.Emergency, 10)]
    public void Base_includes_first_three_km(ServiceMode mode, decimal expected) => Assert.Equal(expected, Pricing.Calculate(new(), mode, Small, Day).Total);
    [Fact]
    public void Surcharges_are_itemized_and_exact()
    {
        var price = Pricing.Calculate(new(), ServiceMode.Standard, Small with { Size = PackageSize.Medium }, Day with { DeliveryKm = 5, PickupKm = 4, WaitMinutes = 12, Holiday = true });
        Assert.Equal(9.20m, price.Total); Assert.Equal(8, price.Lines.Count);
    }
    [Theory]
    [InlineData(19, 30, 0)]
    [InlineData(20, 30, 0)]
    [InlineData(21, 30, .25)]
    [InlineData(50, 10, 2.50)]
    [InlineData(50, 50, 7.50)]
    public void Return_is_capped_by_delivery_km_over_threshold(decimal delivery, decimal back, decimal expected)
    {
        var price = Pricing.Calculate(new(), ServiceMode.Standard, Small, Day with { DeliveryKm = delivery, ReturnKm = back, Interdepartmental = true });
        Assert.Equal(expected, price.Lines.Single(x => x.Code == "return").Amount);
    }
    [Fact] public void Local_trip_has_no_return_charge() => Assert.Equal(0, Pricing.Calculate(new(), ServiceMode.Standard, Small, Day with { DeliveryKm = 50, ReturnKm = 30 }).Lines.Single(x => x.Code == "return").Amount);
    [Theory]
    [InlineData("2026-12-08T11:59:00Z", true)]
    [InlineData("2026-12-08T12:00:00Z", false)]
    [InlineData("2026-12-09T02:59:00Z", false)]
    [InlineData("2026-12-09T03:00:00Z", true)]
    public void Night_uses_El_Salvador_boundaries(string at, bool night) => Assert.Equal(night, Pricing.IsNight(DateTimeOffset.Parse(at)));
    [Fact]
    public void Emergency_never_duplicates_night_charge()
    {
        var rules = new TariffRules { NightFee = 4 };
        var input = Day with { ServiceAt = DateTimeOffset.Parse("2026-12-09T04:00:00Z") };
        Assert.Equal(10, Pricing.Calculate(rules, ServiceMode.Emergency, Small, input).Total);
        Assert.Equal(7.50m, Pricing.Calculate(rules, ServiceMode.Standard, Small, input).Total);
    }
    [Fact] public void Tax_is_rounded_on_subtotal() => Assert.Equal(3.96m, Pricing.Calculate(new() { TaxRate = .13m }, ServiceMode.Standard, Small, Day).Total);
    [Fact] public void Negative_distances_are_rejected() => Assert.Throws<RuleViolation>(() => Pricing.Calculate(new(), ServiceMode.Standard, Small, Day with { DeliveryKm = -1 }));
    [Fact] public void Excessive_cargo_is_rejected() => Assert.Throws<RuleViolation>(() => Pricing.Calculate(new(), ServiceMode.Standard, Small with { WeightKg = 5.01m }, Day));
    [Fact] public void Invalid_dimensions_are_rejected() => Assert.Throws<RuleViolation>(() => Pricing.ValidateCargo(Small with { LengthCm = 39 }, new()));
    [Fact] public void Invalid_tariffs_are_rejected() => Assert.Throws<RuleViolation>(() => (new TariffRules { TaxRate = 1.01m }).Validate());
    [Theory]
    [InlineData(OrderStatus.Delivered)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Returned)]
    public void Terminal_states_cannot_reopen(OrderStatus status) => Assert.Throws<RuleViolation>(() => Workflow.Check(status, OrderStatus.Requested));
    [Fact] public void Cannot_skip_custody() => Assert.Throws<RuleViolation>(() => Workflow.Check(OrderStatus.Confirmed, OrderStatus.Delivered));
    [Fact]
    public void Adjacent_reservations_do_not_overlap()
    { var start = Day.ServiceAt; Assert.False(Workflow.Overlaps(start, start.AddHours(1), start.AddHours(1), start.AddHours(2))); }
    [Fact]
    public void Intersecting_reservations_overlap()
    { var start = Day.ServiceAt; Assert.True(Workflow.Overlaps(start, start.AddHours(2), start.AddHours(1), start.AddHours(3))); }
    [Theory]
    [InlineData("=1+1", "\"'=1+1\"")]
    [InlineData("normal", "\"normal\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    public void Csv_escapes_formula_injection(string input, string expected) => Assert.Equal(expected, ReportingEndpoints.Csv(input));

    [Fact]
    public void Breakdown_exposes_concept_quantity_unit_rate_and_calculation()
    {
        var price = Pricing.Calculate(new(), ServiceMode.Standard, Small with { Size = PackageSize.Medium },
            Day with { DeliveryKm = 5, PickupKm = 4, WaitMinutes = 12, Holiday = true });
        Assert.Equal(8, price.Lines.Count);
        Assert.Equal(0m, price.TaxRate);
        var delivery = price.Lines.Single(x => x.Code == "delivery");
        Assert.Equal("Km adicionales de entrega (incluye 3 km)", delivery.Concept);
        Assert.Equal(2m, delivery.Quantity);
        Assert.Equal("km", delivery.Unit);
        Assert.Equal(.35m, delivery.Rate);
        Assert.Equal(0.70m, delivery.Amount);
        Assert.Contains("2 km × USD 0.35/km = USD 0.70", delivery.Calculation);
        var wait = price.Lines.Single(x => x.Code == "wait");
        Assert.Equal(2m, wait.Quantity);
        Assert.Equal("min", wait.Unit);
        Assert.Contains("2 min × USD 0.15/min = USD 0.30", wait.Calculation);
        Assert.Equal("servicio", price.Lines.Single(x => x.Code == "base").Unit);
        Assert.Equal("envío", price.Lines.Single(x => x.Code == "package").Unit);
    }

    [Fact]
    public void Included_km_pickup_and_wait_boundaries_are_not_charged()
    {
        var price = Pricing.Calculate(new(), ServiceMode.Standard, Small, Day);
        Assert.Equal(3.50m, price.Total);
        foreach (var code in new[] { "delivery", "pickup", "wait", "package", "return", "holiday", "night" })
        {
            var line = price.Lines.Single(x => x.Code == code);
            Assert.Equal(0m, line.Amount);
            Assert.False(string.IsNullOrWhiteSpace(line.Calculation));
        }
        foreach (var code in new[] { "delivery", "pickup", "wait" })
            Assert.Contains("Sin excedente", price.Lines.Single(x => x.Code == code).Calculation);
    }

    [Fact]
    public void Fractional_excess_is_rounded_away_from_zero_per_line()
    {
        var price = Pricing.Calculate(new(), ServiceMode.Standard, Small, Day with { DeliveryKm = 3.1m });
        var delivery = price.Lines.Single(x => x.Code == "delivery");
        Assert.Equal(.1m, delivery.Quantity);
        Assert.Equal(.04m, delivery.Amount);
        Assert.Equal(3.54m, price.Subtotal);
        Assert.Equal(3.54m, price.Total);
    }

    [Fact]
    public void Configured_rules_are_applied_instead_of_hardcoded_values_and_tax_uses_subtotal()
    {
        var rules = new TariffRules
        {
            IncludedKm = 5, PickupIncludedKm = 1, PickupPerKm = .50m,
            FreeWaitMinutes = 5, WaitPerMinute = .20m, MediumFee = 1.50m, LargeFee = 3.00m,
            ReturnPerKm = .40m, ReturnThresholdKm = 10, HolidayFee = 2.50m, NightFee = 4.00m, TaxRate = .13m
        };
        var input = Day with { DeliveryKm = 8, PickupKm = 4, WaitMinutes = 12, ReturnKm = 5, Interdepartmental = true, Holiday = true };
        var price = Pricing.Calculate(rules, ServiceMode.Standard, Small with { Size = PackageSize.Large }, input);
        Assert.Equal(1.05m, price.Lines.Single(x => x.Code == "delivery").Amount);
        Assert.Equal(1.50m, price.Lines.Single(x => x.Code == "pickup").Amount);
        Assert.Equal(1.40m, price.Lines.Single(x => x.Code == "wait").Amount);
        Assert.Equal(3.00m, price.Lines.Single(x => x.Code == "package").Amount);
        Assert.Equal(0m, price.Lines.Single(x => x.Code == "return").Amount);
        Assert.Equal(2.50m, price.Lines.Single(x => x.Code == "holiday").Amount);
        Assert.Equal(0m, price.Lines.Single(x => x.Code == "night").Amount);
        Assert.Equal(12.95m, price.Subtotal);
        Assert.Equal(.13m, price.TaxRate);
        Assert.Equal(1.68m, price.Tax);
        Assert.Equal(14.63m, price.Total);
    }

    [Fact]
    public void Large_package_fee_is_itemized_and_night_fee_only_when_configured()
    {
        var day = Pricing.Calculate(new(), ServiceMode.Standard, Small with { Size = PackageSize.Large }, Day);
        Assert.Equal(2.50m, day.Lines.Single(x => x.Code == "package").Amount);
        Assert.Equal(6.00m, day.Total);
        var night = Pricing.Calculate(new TariffRules { NightFee = 2m }, ServiceMode.Express, Small,
            Day with { ServiceAt = DateTimeOffset.Parse("2026-12-09T04:00:00Z") });
        Assert.Equal(2m, night.Lines.Single(x => x.Code == "night").Amount);
        Assert.Equal(7m, night.Total);
    }

    [Fact]
    public void Historical_price_json_without_breakdown_metadata_remains_readable()
    {
        const string legacy = """{"currency":"USD","lines":[{"code":"base","amount":3.50},{"code":"delivery","amount":0.70}],"subtotal":4.20,"tax":0,"total":4.20}""";
        var old = Json.Read<PriceResult>(legacy);
        Assert.Equal(2, old.Lines.Count);
        Assert.Null(old.Lines[0].Concept);
        Assert.Null(old.Lines[0].Quantity);
        Assert.Null(old.TaxRate);
        Assert.Equal(4.20m, old.Total);
        var current = Pricing.Calculate(new(), ServiceMode.Standard, Small, Day with { DeliveryKm = 5 });
        var roundTrip = Json.Read<PriceResult>(Json.Write(current));
        Assert.Equal(current.Lines.Count, roundTrip.Lines.Count);
        Assert.Equal("Km adicionales de entrega (incluye 3 km)", roundTrip.Lines.Single(x => x.Code == "delivery").Concept);
        Assert.Equal(2m, roundTrip.Lines.Single(x => x.Code == "delivery").Quantity);
        Assert.Equal(.35m, roundTrip.Lines.Single(x => x.Code == "delivery").Rate);
        Assert.Equal(0m, roundTrip.TaxRate);
    }
}
