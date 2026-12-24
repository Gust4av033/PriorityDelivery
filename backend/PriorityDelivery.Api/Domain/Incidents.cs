namespace PriorityDelivery.Api.Domain;

public enum IncidentKind { Damage, Delay, ConnectionLoss, Breakdown, Cancellation, Claim, Return, Other }
public enum CaseStatus { Open, Investigating, Resolved }
public class IncidentCase : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public IncidentKind Kind { get; set; }
    public CaseStatus Status { get; set; }
    public string Description { get; set; } = "";
    public string Cause { get; set; } = "";
    public string Responsible { get; set; } = "";
    public string Resolution { get; set; } = "";
    public DateTimeOffset? ResolvedAt { get; set; }
    public Guid? CompensationId { get; set; }
    public LedgerEntry? Compensation { get; set; }
}
public class CaseEvent : Entity
{
    public Guid CaseId { get; set; }
    public IncidentCase Case { get; set; } = null!;
    public string Action { get; set; } = "";
    public string Note { get; set; } = "";
    public string Actor { get; set; } = "";
}
public class CaseEvidence : Entity
{
    public Guid CaseId { get; set; }
    public IncidentCase Case { get; set; } = null!;
    public Guid EvidenceId { get; set; }
    public Evidence Evidence { get; set; } = null!;
}
// Mediciones declaradas por el operador; no se presentan como telemetría automática.
public class OrderMeasurement : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public Guid? SupersedesId { get; set; }
    public OrderMeasurement? Supersedes { get; set; }
    public decimal DistanceKm { get; set; }
    public decimal OperatingMinutes { get; set; }
    public string Basis { get; set; } = "";
    public string Actor { get; set; } = "";
}
