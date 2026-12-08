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
}
