namespace PriorityDelivery.Api.Domain;

public enum LegalDocumentKind { Terms, Privacy }
public class LegalDocument : Entity
{
    public LegalDocumentKind Kind { get; set; }
    public int Revision { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string ReviewReference { get; set; } = "";
    public string Actor { get; set; } = "";
}
public class LegalDossier : Entity
{
    public Guid OrderId { get; set; }
    public DeliveryOrder Order { get; set; } = null!;
    public int Revision { get; set; }
    public Guid TermsId { get; set; }
    public LegalDocument Terms { get; set; } = null!;
    public Guid PrivacyId { get; set; }
    public LegalDocument Privacy { get; set; } = null!;
    public string SnapshotJson { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Actor { get; set; } = "";
}
public class LegalAcceptance : Entity
{
    public Guid DossierId { get; set; }
    public LegalDossier Dossier { get; set; } = null!;
    public string DossierSha256 { get; set; } = "";
    public string PersonName { get; set; } = "";
    public string Method { get; set; } = "";
    public string Actor { get; set; } = "";
    public Guid? EvidenceId { get; set; }
    public Evidence? Evidence { get; set; }
    public Guid? ChallengeId { get; set; }
    public LegalAcceptanceChallenge? Challenge { get; set; }
    public string Notes { get; set; } = "";
}
public class LegalAcceptanceChallenge : Entity
{
    public Guid DossierId { get; set; }
    public LegalDossier Dossier { get; set; } = null!;
    public string TokenHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string RevocationReason { get; set; } = "";
}
