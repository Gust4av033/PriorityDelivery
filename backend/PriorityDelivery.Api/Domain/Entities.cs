using NetTopologySuite.Geometries;

namespace PriorityDelivery.Api.Domain;

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public long Version { get; set; } = 1;
}
public class Customer : Entity
{
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public string Address { get; set; } = "";
    public bool Business { get; set; }
    public Guid? DefaultPickupAddressId { get; set; }
    public Guid? DefaultDeliveryAddressId { get; set; }
    public bool Active { get; set; } = true;
}
public class Courier : Entity
{
    public Guid? VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public CourierStatus Status { get; set; } = CourierStatus.OffDuty;
    public decimal CapacityKg { get; set; } = 5;
    public int MaxConcurrentOrders { get; set; } = 1;
    public string Restrictions { get; set; } = "";
}
public class CapacitySlot : Entity
{
    public bool Active { get; set; } = true;
    public string ChangeReason { get; set; } = "";
    public Guid? RecurrenceId { get; set; }
    public Guid CourierId { get; set; }
    public Courier Courier { get; set; } = null!;
    public DateTimeOffset Start { get; set; }
    public DateTimeOffset End { get; set; }
    public bool Blocked { get; set; }
    public string Note { get; set; } = "";
}
public class CoverageZone : Entity
{
    public string Name { get; set; } = "";
    public CoverageLevel Level { get; set; }
    public Polygon Boundary { get; set; } = null!;
    public string ModesJson { get; set; } = Json.Write(Enum.GetValues<ServiceMode>());
    public bool Active { get; set; } = true;
    public int StartHour { get; set; }
    public int EndHour { get; set; } = 24;
    public string Restrictions { get; set; } = "";
}
public class TariffVersion : Entity
{
    public string Name { get; set; } = "";
    public string RulesJson { get; set; } = Json.Write(new TariffRules());
    public string CreatedBy { get; set; } = "";
    public string Reason { get; set; } = "";
}
public class TariffPublication : Entity
{
    public Guid TariffVersionId { get; set; }
    public TariffVersion TariffVersion { get; set; } = null!;
    public string PublishedBy { get; set; } = "";
    public DateTimeOffset EffectiveFrom { get; set; }
    public string Reason { get; set; } = "";
    public string? ReviewReference { get; set; }
    public string? ApprovalReference { get; set; }
}
public class DeliveryOrder : Entity
{
    public DateTimeOffset? AssignedAt { get; set; }
    public Guid? VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public string Reference { get; set; } = "";
    public string RecipientName { get; set; } = "";
    public string RecipientPhone { get; set; } = "";
    public string PickupAddress { get; set; } = "";
    public string DeliveryAddress { get; set; } = "";
    public Point Pickup { get; set; } = null!;
    public Point Destination { get; set; } = null!;
    public ServiceMode Mode { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Requested;
    public OrderStatus? BeforeIncident { get; set; }
    public string CargoJson { get; set; } = "";
    public Guid? CurrentQuoteId { get; set; }
    public Guid? AcceptedQuoteId { get; set; }
    public decimal? AcceptedTotal { get; set; }
    public Guid? CourierId { get; set; }
    public Courier? Courier { get; set; }
    public DateTimeOffset? ServiceAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? ReservationEnd { get; set; }
    public DateTimeOffset? OriginalEta { get; set; }
    public DateTimeOffset? UpdatedEta { get; set; }
    public DateTimeOffset? PickupWindowStart { get; set; }
    public DateTimeOffset? PickupWindowEnd { get; set; }
    public DateTimeOffset? DeliveryWindowStart { get; set; }
    public DateTimeOffset? DeliveryWindowEnd { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? CancellationReason { get; set; }
    public bool LostRequest { get; set; }
    public string? AcceptedBy { get; set; }
    public string? ConditionsSnapshot { get; set; }
    public string? AcceptanceActor { get; set; }
}
public class Quote : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public Guid TariffVersionId { get; set; }
    public TariffVersion TariffVersion { get; set; } = null!;
    public string InputsJson { get; set; } = "";
    public string PriceJson { get; set; } = "";
    public string ConditionsJson { get; set; } = "";
    public decimal Total { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public bool ManualCoverageRequired { get; set; }
}
public class OrderEvent : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public OrderStatus From { get; set; }
    public OrderStatus To { get; set; }
    public string Actor { get; set; } = "";
    public string Note { get; set; } = "";
}
public class LedgerEntry : Entity
{
    public Guid? ReversesEntryId { get; set; }
    public LedgerEntry? ReversesEntry { get; set; }
    public Guid? VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public Guid? OrderId { get; set; }
    public DeliveryOrder? Order { get; set; }
    public string Kind { get; set; } = "Cost";
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public DateTimeOffset OccurredAt { get; set; }
}
public class AuditEntry : Entity
{
    public string Actor { get; set; } = "";
    public string EntityType { get; set; } = "";
    public Guid EntityId { get; set; }
    public string Action { get; set; } = "";
    public string ChangesJson { get; set; } = "";
}
public class IdempotencyRecord : Entity
{
    public string Actor { get; set; } = "";
    public string Key { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string ResponseJson { get; set; } = "";
    public int StatusCode { get; set; }
}
