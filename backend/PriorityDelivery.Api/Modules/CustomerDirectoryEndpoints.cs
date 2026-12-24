using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;
public record ContactRequest(long Version, ContactRole Role, string Name, string Phone, string? Email, string Notes, bool Active);
public record AddressRequest(long Version, string Label, string Address, double Latitude, double Longitude, string Instructions, bool Active);
public record DefaultAddressesRequest(long Version, Guid? PickupAddressId, Guid? DeliveryAddressId);

public static class CustomerDirectoryEndpoints
{
    public static void MapCustomerDirectory(this RouteGroupBuilder api)
    {
        api.MapGet("/customers/{id:guid}/details", async (Guid id, AppDbContext db) =>
        {
            var customer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException();
            var contacts = await db.CustomerContacts.AsNoTracking().Where(x => x.CustomerId == id).OrderBy(x => x.Name).ToListAsync();
            var addresses = await db.CustomerAddresses.AsNoTracking().Where(x => x.CustomerId == id).OrderBy(x => x.Label).ToListAsync();
            return new
            {
                customer = Views.Customer(customer),
                customer.Version,
                defaultPickupAddressId = addresses.FirstOrDefault(x => x.Active && x.Id == customer.DefaultPickupAddressId)?.Id,
                defaultDeliveryAddressId = addresses.FirstOrDefault(x => x.Active && x.Id == customer.DefaultDeliveryAddressId)?.Id,
                contacts = contacts.Select(ContactView),
                addresses = addresses.Select(AddressView),
                totalOrders = await db.Orders.CountAsync(x => x.CustomerId == id)
            };
        });
        api.MapPut("/customers/{id:guid}/default-addresses", (Guid id, DefaultAddressesRequest r, AppDbContext db, Commands cmd) =>
            cmd.Run(r, async () =>
            {
                var customer = await db.Customers.FindAsync(id) ?? throw new KeyNotFoundException();
                Commands.Version(customer, r.Version);
                var selected = new[] { r.PickupAddressId, r.DeliveryAddressId }.OfType<Guid>().Distinct().ToArray();
                var count = await db.CustomerAddresses.CountAsync(x => x.CustomerId == id && x.Active && selected.Contains(x.Id));
                TariffRules.Require(count == selected.Length, "Selecciona direcciones activas de este cliente.");
                customer.DefaultPickupAddressId = r.PickupAddressId;
                customer.DefaultDeliveryAddressId = r.DeliveryAddressId;
                return Commands.View(() => new { customer.Version, customer.DefaultPickupAddressId, customer.DefaultDeliveryAddressId });
            })).RequireAuthorization("Operate");
        api.MapPost("/customers/{customerId:guid}/contacts", (Guid customerId, ContactRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            _ = await db.Customers.FindAsync(customerId) ?? throw new KeyNotFoundException(); var x = new CustomerContact { CustomerId = customerId }; Set(x, r); db.CustomerContacts.Add(x); return Commands.View(() => ContactView(x));
        })).RequireAuthorization("Operate");
        api.MapPut("/customers/{customerId:guid}/contacts/{id:guid}", (Guid customerId, Guid id, ContactRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var x = await db.CustomerContacts.SingleOrDefaultAsync(x => x.Id == id && x.CustomerId == customerId) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version); Set(x, r); return Commands.View(() => ContactView(x));
        })).RequireAuthorization("Operate");
        api.MapPost("/customers/{customerId:guid}/addresses", (Guid customerId, AddressRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            _ = await db.Customers.FindAsync(customerId) ?? throw new KeyNotFoundException(); var x = new CustomerAddress { CustomerId = customerId }; Set(x, r); db.CustomerAddresses.Add(x); return Commands.View(() => AddressView(x));
        })).RequireAuthorization("Operate");
        api.MapPut("/customers/{customerId:guid}/addresses/{id:guid}", (Guid customerId, Guid id, AddressRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var x = await db.CustomerAddresses.SingleOrDefaultAsync(x => x.Id == id && x.CustomerId == customerId) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version); Set(x, r); return Commands.View(() => AddressView(x));
        })).RequireAuthorization("Operate");
        api.MapGet("/couriers/{id:guid}/orders", async (Guid id, int? page, AppDbContext db) =>
        {
            if (!await db.Couriers.AnyAsync(x => x.Id == id)) throw new KeyNotFoundException(); var number = page ?? 1; TariffRules.Require(number is > 0 and <= 100000, "Página inválida.");
            var query = db.Orders.AsNoTracking().Include(x => x.Customer).Where(x => x.CourierId == id);
            var items = await query.OrderByDescending(x => x.CreatedAt).Skip((number - 1) * 50).Take(50).ToListAsync(); return new { total = await query.CountAsync(), items = items.Select(Views.Order) };
        });
    }
    private static void Set(CustomerContact x, ContactRequest r)
    {
        Commands.Text(r.Name, "Nombre", 160); Commands.Text(r.Phone, "Teléfono", 40);
        TariffRules.Require(Enum.IsDefined(r.Role) && r.Notes.Length <= 1000 && (r.Email is null || r.Email.Length <= 254 && System.Net.Mail.MailAddress.TryCreate(r.Email, out _)), "Rol, correo u observaciones inválidos.");
        x.Role = r.Role; x.Name = r.Name; x.Phone = r.Phone; x.Email = r.Email; x.Notes = r.Notes; x.Active = r.Active;
    }
    private static void Set(CustomerAddress x, AddressRequest r)
    {
        Commands.Text(r.Label, "Etiqueta", 160); Commands.Text(r.Address, "Dirección"); TariffRules.Require(r.Instructions.Length <= 1000, "Instrucciones demasiado largas.");
        x.Label = r.Label; x.Address = r.Address; x.Location = CatalogEndpoints.Point(r.Latitude, r.Longitude); x.Instructions = r.Instructions; x.Active = r.Active;
    }
    private static object ContactView(CustomerContact x) => new { x.Id, x.Version, x.Role, x.Name, x.Phone, x.Email, x.Notes, x.Active };
    private static object AddressView(CustomerAddress x) => new { x.Id, x.Version, x.Label, x.Address, latitude = x.Location.Y, longitude = x.Location.X, x.Instructions, x.Active };
}
