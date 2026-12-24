using PriorityDelivery.Api.Domain;

namespace PriorityDelivery.Api.Modules;

public record LoginRequest(string Email, string Password);
public record TwoFactorLoginRequest(string Code);
public record AuthenticatorSetupRequest() : ISensitiveRequest;
public record AuthenticatorEnableRequest(string Code) : ISensitiveRequest;
public record AuthenticatorDisableRequest(string CurrentPassword, string Code) : ISensitiveRequest;
public record UserRequest(string Email, string Password, string Role);
public record UserAccessRequest(string ConcurrencyStamp, string Role, bool Active);
public record PasswordChangeRequest(string CurrentPassword, string NewPassword) : ISensitiveRequest;
public record CustomerRequest(string Name, string Phone, string? Email, string? Address, bool Business, bool Active, long Version);
public record CourierRequest(string Name, string Phone, CourierStatus Status, decimal CapacityKg, int MaxConcurrentOrders, string Restrictions, long Version);
public record SlotRequest(Guid CourierId, DateTimeOffset Start, DateTimeOffset End, bool Blocked, string Note);
public record ZoneRequest(string Name, CoverageLevel Level, double[][] Coordinates, ServiceMode[] Modes, int StartHour, int EndHour, string Restrictions, bool Active, long Version);
public record TariffRequest(string Name, TariffRules Rules, string Reason);
public record TariffPublishRequest(DateTimeOffset EffectiveFrom, string Reason, string? ReviewReference = null, string? ApprovalReference = null);
public record OrderRequest(Guid CustomerId, string RecipientName, string RecipientPhone, string PickupAddress, string DeliveryAddress, double PickupLat, double PickupLng, double DeliveryLat, double DeliveryLng, ServiceMode Mode, Cargo Cargo, long Version);
public record QuoteRequest(long Version, Guid TariffVersionId, PriceInput Inputs);
public record TransitionRequest(long Version, OrderStatus Status, string Note, bool LostRequest = false);
public record ConfirmRequest(long Version, Guid QuoteId, Guid CourierId, DateTimeOffset ReservationEnd, bool AvailabilityConfirmed, bool CoverageConfirmed, bool RouteCompatible, string AcceptedBy);
public record EtaRequest(long Version, DateTimeOffset Eta, string Reason);
public record LedgerRequest(Guid? OrderId, string Kind, decimal Amount, string Description, DateTimeOffset OccurredAt);

public static class Views
{
    public static object Customer(Customer x) => new { x.Id, x.Version, x.Name, x.Phone, x.Email, x.Address, x.Business, x.Active };
    public static object Courier(Courier x) => new { x.Id, x.Version, x.Name, x.Phone, x.Status, x.CapacityKg, x.MaxConcurrentOrders, x.Restrictions, x.VehicleId };
    public static object Zone(CoverageZone x) => new { x.Id, x.Version, x.Name, x.Level, Coordinates = x.Boundary.Coordinates.Select(c => new[] { c.X, c.Y }), Modes = Json.Read<ServiceMode[]>(x.ModesJson), x.StartHour, x.EndHour, x.Restrictions, x.Active };
    public static object Tariff(TariffVersion x, TariffPublication? publication, bool isActive, DateTimeOffset? at = null)
    {
        var now = at ?? DateTimeOffset.UtcNow;
        var status = publication is null ? "Draft" : publication.EffectiveFrom > now ? "Scheduled" : isActive ? "Active" : "Superseded";
        return new
        {
            x.Id,
            x.Version,
            x.Name,
            x.CreatedAt,
            x.CreatedBy,
            x.Reason,
            Status = status,
            IsActive = isActive,
            Rules = Json.Read<TariffRules>(x.RulesJson),
            Publication = publication is null ? (object?)null : new
            {
                publication.Id,
                publication.PublishedBy,
                publication.EffectiveFrom,
                publication.Reason,
                publication.ReviewReference,
                publication.ApprovalReference,
                publication.CreatedAt
            }
        };
    }
    public static object Quote(Quote x) => new { x.Id, x.OrderId, x.TariffVersionId, TariffName = x.TariffVersion?.Name, x.CreatedAt, x.ExpiresAt, x.Total, x.ManualCoverageRequired, Inputs = Json.Read<PriceInput>(x.InputsJson), Price = Json.Read<PriceResult>(x.PriceJson), Conditions = Json.Read<object>(x.ConditionsJson) };
    public static object Order(DeliveryOrder x) => new
    {
        x.VehicleId,
        x.Id,
        x.Reference,
        x.Version,
        x.CustomerId,
        CustomerName = x.Customer?.Name,
        x.RecipientName,
        x.RecipientPhone,
        x.PickupAddress,
        x.DeliveryAddress,
        PickupLat = x.Pickup.Y,
        PickupLng = x.Pickup.X,
        DeliveryLat = x.Destination.Y,
        DeliveryLng = x.Destination.X,
        x.Mode,
        x.Status,
        x.BeforeIncident,
        Cargo = Json.Read<Cargo>(x.CargoJson),
        x.CurrentQuoteId,
        x.AcceptedQuoteId,
        x.AcceptedTotal,
        x.CourierId,
        CourierName = x.Courier?.Name,
        x.CreatedAt,
        x.ServiceAt,
        x.ConfirmedAt,
        x.ReservationEnd,
        x.OriginalEta,
        x.UpdatedEta,
        x.PickupWindowStart,
        x.PickupWindowEnd,
        x.DeliveryWindowStart,
        x.DeliveryWindowEnd,
        x.CompletedAt,
        x.CancellationReason,
        x.LostRequest,
        x.AcceptedBy,
        x.AcceptanceActor,
        x.ConditionsSnapshot
    };
}
