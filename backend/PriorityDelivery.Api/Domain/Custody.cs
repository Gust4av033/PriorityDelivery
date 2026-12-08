namespace PriorityDelivery.Api.Domain;

public interface ISensitiveRequest;
public class EvidenceBlob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public byte[] Content { get; set; } = [];
}
public class Evidence : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public Guid BlobId { get; set; }
    public EvidenceBlob Blob { get; set; } = null!;
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public int Size { get; set; }
    public string Sha256 { get; set; } = "";
    public string Description { get; set; } = "";
    public string Actor { get; set; } = "";
}
public enum CustodyStage { Pickup, Delivery, Return }
public class CustodyChallenge : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public CustodyStage Stage { get; set; }
    public string CodeHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public int Attempts { get; set; }
}
public class CustodyReceipt : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public Guid ChallengeId { get; set; }
    public CustodyChallenge Challenge { get; set; } = null!;
    public CustodyStage Stage { get; set; }
    public string PersonName { get; set; } = "";
    public string ExteriorCondition { get; set; } = "";
    public string Notes { get; set; } = "";
    public Guid? EvidenceId { get; set; }
    public Evidence? Evidence { get; set; }
    public string Actor { get; set; } = "";
}
