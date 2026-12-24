using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using PriorityDelivery.Api.Domain;

namespace PriorityDelivery.Api.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, IHttpContextAccessor accessor) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerContact> CustomerContacts => Set<CustomerContact>();
    public DbSet<CustomerAddress> CustomerAddresses => Set<CustomerAddress>();
    public DbSet<Courier> Couriers => Set<Courier>();
    public DbSet<CapacitySlot> CapacitySlots => Set<CapacitySlot>();
    public DbSet<CoverageZone> CoverageZones => Set<CoverageZone>();
    public DbSet<TariffVersion> TariffVersions => Set<TariffVersion>();
    public DbSet<TariffPublication> TariffPublications => Set<TariffPublication>();
    public DbSet<DeliveryOrder> Orders => Set<DeliveryOrder>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<OrderEvent> OrderEvents => Set<OrderEvent>();
    public DbSet<LedgerEntry> Ledger => Set<LedgerEntry>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();
    public DbSet<IdempotencyRecord> Idempotency => Set<IdempotencyRecord>();
    public DbSet<EvidenceBlob> EvidenceBlobs => Set<EvidenceBlob>();
    public DbSet<Evidence> Evidence => Set<Evidence>();
    public DbSet<CustodyChallenge> CustodyChallenges => Set<CustodyChallenge>();
    public DbSet<CustodyReceipt> CustodyReceipts => Set<CustodyReceipt>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<VehicleLog> VehicleLogs => Set<VehicleLog>();
    public DbSet<IncidentCase> Cases => Set<IncidentCase>();
    public DbSet<CaseEvent> CaseEvents => Set<CaseEvent>();
    public DbSet<CaseEvidence> CaseEvidence => Set<CaseEvidence>();
    public DbSet<OrderMeasurement> OrderMeasurements => Set<OrderMeasurement>();
    public DbSet<LegalDocument> LegalDocuments => Set<LegalDocument>();
    public DbSet<LegalDossier> LegalDossiers => Set<LegalDossier>();
    public DbSet<LegalAcceptance> LegalAcceptances => Set<LegalAcceptance>();
    public DbSet<LegalAcceptanceChallenge> LegalAcceptanceChallenges => Set<LegalAcceptanceChallenge>();
    public DbSet<TrackingDevice> TrackingDevices => Set<TrackingDevice>();
    public DbSet<TelemetryEvent> TelemetryEvents => Set<TelemetryEvent>();
    public DbSet<TrackingState> TrackingStates => Set<TrackingState>();
    public DbSet<OrderRoute> OrderRoutes => Set<OrderRoute>();
    public DbSet<TrackingNotice> TrackingNotices => Set<TrackingNotice>();
    public DbSet<NoticeAcknowledgement> NoticeAcknowledgements => Set<NoticeAcknowledgement>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.HasPostgresExtension("postgis");
        b.Entity<TariffPublication>().HasIndex(x => x.TariffVersionId).IsUnique();
        b.Entity<CustomerContact>().HasIndex(x => new { x.CustomerId, x.Active });
        b.Entity<CustomerAddress>().HasIndex(x => new { x.CustomerId, x.Active });
        b.Entity<CustomerAddress>().Property(x => x.Location).HasColumnType("geometry(Point,4326)");
        b.Entity<TrackingDevice>().HasIndex(x => x.CourierId).IsUnique().HasFilter("\"Active\" = TRUE");
        b.Entity<TrackingDevice>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<TelemetryEvent>().HasIndex(x => new { x.DeviceId, x.EventId }).IsUnique();
        b.Entity<TelemetryEvent>().HasIndex(x => new { x.DeviceId, x.Sequence }).IsUnique();
        b.Entity<TrackingState>().HasIndex(x => x.OrderId).IsUnique();
        b.Entity<OrderRoute>().HasIndex(x => new { x.OrderId, x.Target, x.CreatedAt });
        b.Entity<TrackingNotice>().HasIndex(x => x.DedupKey).IsUnique();
        b.Entity<NoticeAcknowledgement>().HasIndex(x => new { x.NoticeId, x.Actor }).IsUnique();
        b.Entity<TelemetryEvent>().Property(x => x.Position).HasColumnType("geometry(Point,4326)");
        b.Entity<TrackingDevice>().Property(x => x.LastPosition).HasColumnType("geometry(Point,4326)");
        b.Entity<TrackingState>().Property(x => x.LastPosition).HasColumnType("geometry(Point,4326)");
        b.Entity<TrackingState>().Property(x => x.StationaryAnchor).HasColumnType("geometry(Point,4326)");
        b.Entity<OrderRoute>().Property(x => x.Path).HasColumnType("geometry(LineString,4326)");
        b.Entity<LegalDocument>().HasIndex(x => new { x.Kind, x.Revision }).IsUnique();
        b.Entity<LegalDossier>().HasIndex(x => new { x.OrderId, x.Revision }).IsUnique();
        b.Entity<LegalAcceptance>().HasIndex(x => x.DossierId).IsUnique();
        b.Entity<LegalAcceptanceChallenge>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<IncidentCase>().HasIndex(x => new { x.OrderId, x.Status });
        b.Entity<CaseEvidence>().HasIndex(x => new { x.CaseId, x.EvidenceId }).IsUnique();
        b.Entity<LedgerEntry>().HasIndex(x => x.ReversesEntryId).IsUnique();
        b.Entity<OrderMeasurement>().HasIndex(x => x.SupersedesId).IsUnique();
        b.Entity<OrderMeasurement>().HasIndex(x => new { x.OrderId, x.CreatedAt });
        b.Entity<Vehicle>().HasIndex(x => x.Plate).IsUnique();
        b.Entity<Courier>().HasIndex(x => x.VehicleId).IsUnique().HasFilter("\"VehicleId\" IS NOT NULL");
        b.Entity<VehicleLog>().HasIndex(x => new { x.VehicleId, x.OccurredAt });
        b.Entity<Evidence>().HasIndex(x => new { x.OrderId, x.Sha256 }).IsUnique();
        b.Entity<CustodyReceipt>().HasIndex(x => new { x.OrderId, x.Stage }).IsUnique();
        b.Entity<CustodyReceipt>().HasIndex(x => x.ChallengeId).IsUnique();
        foreach (var type in b.Model.GetEntityTypes().Where(x => typeof(Entity).IsAssignableFrom(x.ClrType)))
        {
            b.Entity(type.ClrType).Property(nameof(Entity.Version)).IsConcurrencyToken();
            foreach (var property in type.GetProperties())
            {
                if (property.ClrType == typeof(decimal) || property.ClrType == typeof(decimal?)) property.SetPrecision(14);
                if (property.ClrType == typeof(decimal) || property.ClrType == typeof(decimal?)) property.SetScale(2);
                if (property.ClrType == typeof(string)) property.SetMaxLength(property.Name.EndsWith("Json") || property.Name == "ConditionsSnapshot" ? 50000 : 2000);
            }
        }
        b.Entity<LegalDocument>().Property(x => x.Body).HasMaxLength(12000);
        b.Entity<DeliveryOrder>().Property(x => x.Pickup).HasColumnType("geometry(Point,4326)");
        b.Entity<DeliveryOrder>().Property(x => x.Destination).HasColumnType("geometry(Point,4326)");
        b.Entity<CoverageZone>().Property(x => x.Boundary).HasColumnType("geometry(Polygon,4326)");
        b.Entity<DeliveryOrder>().HasIndex(x => x.Reference).IsUnique();
        b.Entity<DeliveryOrder>().HasIndex(x => new { x.CourierId, x.Status, x.ServiceAt });
        b.Entity<DeliveryOrder>().HasIndex(x => x.CreatedAt);
        b.Entity<IdempotencyRecord>().Property(x => x.Key).HasMaxLength(128);
        b.Entity<IdempotencyRecord>().HasIndex(x => new { x.Actor, x.Key }).IsUnique();
        b.Entity<CapacitySlot>().HasIndex(x => new { x.CourierId, x.Start, x.End });
        b.Entity<OrderEvent>().HasIndex(x => new { x.OrderId, x.CreatedAt });
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(x => x.GetForeignKeys())) fk.DeleteBehavior = DeleteBehavior.Restrict;
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var actor = accessor.HttpContext?.User.Identity?.Name ?? "system";
        var entries = ChangeTracker.Entries<Entity>().Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        foreach (var entry in entries)
        {
            // PostgreSQL conserva microsegundos. La respuesta y el registro persistido deben coincidir.
            foreach (var property in entry.Properties)
                if (property.CurrentValue is DateTimeOffset instant)
                    property.CurrentValue = new DateTimeOffset(instant.UtcTicks - instant.UtcTicks % 10, TimeSpan.Zero);
            if (entry.State == EntityState.Deleted) throw new RuleViolation("No se permite eliminar registros operativos.");
            if (entry.Entity is AuditEntry or IdempotencyRecord) continue;
            if (entry.State == EntityState.Modified && entry.Entity is TariffVersion or TariffPublication or Quote or OrderEvent or LedgerEntry or PriorityDelivery.Api.Domain.Evidence or CustodyReceipt or VehicleLog or CaseEvent or PriorityDelivery.Api.Domain.CaseEvidence or OrderMeasurement or LegalDocument or LegalDossier or LegalAcceptance or TelemetryEvent or OrderRoute or TrackingNotice or NoticeAcknowledgement)
                throw new RuleViolation("El registro es inmutable; agregue una nueva versión o movimiento.");
            if (entry.State == EntityState.Modified) entry.Entity.Version++;
            var fields = entry.Properties.Where(p => entry.State == EntityState.Added || p.IsModified)
                .ToDictionary(p => p.Metadata.Name, p => new { Before = entry.State == EntityState.Added ? null : AuditValue(p.OriginalValue), After = AuditValue(p.CurrentValue) });
            Audit.Add(new AuditEntry { Actor = actor, EntityId = entry.Entity.Id, EntityType = entry.Metadata.ClrType.Name, Action = entry.State.ToString(), ChangesJson = Json.Write(fields) });
        }
        return base.SaveChangesAsync(cancellationToken);
    }
    private static object? AuditValue(object? value) => value switch
    {
        Geometry geometry => geometry.AsText(),
        string text when text.Length > 8000 => new { Length = text.Length, Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))), OriginalRetainedInRecord = true },
        _ => value
    };
}
