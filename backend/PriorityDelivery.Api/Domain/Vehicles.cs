namespace PriorityDelivery.Api.Domain;

public enum VehicleStatus { Ready, Maintenance, Retired }
public enum VehicleLogKind { Odometer, Fuel, Maintenance, Expense }
public class Vehicle : Entity
{
    public string Plate { get; set; } = "";
    public string Model { get; set; } = "";
    public VehicleStatus Status { get; set; } = VehicleStatus.Ready;
    public decimal CapacityKg { get; set; } = 5;
    public decimal MaxLengthCm { get; set; } = 38;
    public decimal MaxWidthCm { get; set; } = 28;
    public decimal MaxHeightCm { get; set; } = 26;
    public decimal OdometerKm { get; set; }
    public decimal? MaintenanceDueKm { get; set; }
    public DateTimeOffset? MaintenanceDueAt { get; set; }
    public string Notes { get; set; } = "";
}
public class VehicleLog : Entity
{
    public Guid VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;
    public Guid? OrderId { get; set; }
    public DeliveryOrder? Order { get; set; }
    public Guid? LedgerEntryId { get; set; }
    public LedgerEntry? LedgerEntry { get; set; }
    public VehicleLogKind Kind { get; set; }
    public decimal? OdometerKm { get; set; }
    public decimal? Liters { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string Description { get; set; } = "";
    public string Actor { get; set; } = "";
}
