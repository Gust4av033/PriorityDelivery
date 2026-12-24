using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Modules;
using PriorityDelivery.Api.Persistence;
using Xunit;

namespace PriorityDelivery.Tests;

public partial class IntegrationTests
{
    [PostgresFact]
    public async Task Customer_contacts_addresses_and_order_history_are_versioned_and_retained()
    {
        using var c = await Factory.Login(); var customerId = await Customer(c); var otherId = await Customer(c);
        var contact = await Send(c, $"/customers/{customerId}/contacts", new ContactRequest(0, ContactRole.Recipient, "Contacto de prueba", "+503 7123", "contacto@test.invalid", "Solo pruebas", true)); Ok(contact);
        var address = await Send(c, $"/customers/{customerId}/addresses", new AddressRequest(0, "Oficina de prueba", "Dirección ficticia de desarrollo", 13.70, -89.20, "Indicaciones E2E", true)); Ok(address);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(c, $"/customers/{otherId}/contacts/{Id(contact.Body)}", new ContactRequest(1, ContactRole.Other, "No autorizado", "70000000", null, "", true), method: HttpMethod.Put)).Status);
        var order = await Order(c, customerId); var history = await c.GetFromJsonAsync<JsonObject>($"/api/orders?customerId={customerId}&page=1");
        Assert.Contains(history!["items"]!.AsArray(), x => x!["id"]!.GetValue<Guid>() == Id(order));
        var details = await c.GetFromJsonAsync<JsonObject>($"/api/customers/{customerId}/details"); Assert.Equal(1, details!["totalOrders"]!.GetValue<int>());
        Assert.Single(details["contacts"]!.AsArray()); Assert.Single(details["addresses"]!.AsArray());
        var delivery = await Send(c, $"/customers/{customerId}/addresses",
            new AddressRequest(0, "Destino de prueba", "Dirección de entrega de prueba", 13.71, -89.21, "", true));
        Ok(delivery);
        var defaults = new DefaultAddressesRequest(Version(details), Id(address.Body), Id(delivery.Body));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/customers/{otherId}/default-addresses",
            defaults, method: HttpMethod.Put)).Status);
        Ok(await Send(c, $"/customers/{customerId}/default-addresses", defaults, method: HttpMethod.Put));
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, $"/customers/{customerId}/default-addresses",
            defaults, method: HttpMethod.Put)).Status);
        var withDefaults = await c.GetFromJsonAsync<JsonObject>($"/api/customers/{customerId}/details");
        Assert.Equal(Id(address.Body), withDefaults!["defaultPickupAddressId"]!.GetValue<Guid>());
        Assert.Equal(Id(delivery.Body), withDefaults["defaultDeliveryAddressId"]!.GetValue<Guid>());
        var updated = await Send(c, $"/customers/{customerId}/contacts/{Id(contact.Body)}", new ContactRequest(Version(contact.Body), ContactRole.Recipient, "Contacto actualizado", "+503 7123", null, "Cese de prueba", false), method: HttpMethod.Put); Ok(updated);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, $"/customers/{customerId}/contacts/{Id(contact.Body)}", new ContactRequest(Version(contact.Body), ContactRole.Other, "Versión obsoleta", "70000000", null, "", true), method: HttpMethod.Put)).Status);
        var updatedAddress = await Send(c, $"/customers/{customerId}/addresses/{Id(address.Body)}", new AddressRequest(Version(address.Body), "Oficina archivada", "Dirección de prueba", 13.71, -89.21, "", false), method: HttpMethod.Put); Ok(updatedAddress);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/customers/{customerId}/addresses/{Id(address.Body)}", new AddressRequest(Version(updatedAddress.Body), "Inválida", "", 200, 300, "", true), method: HttpMethod.Put)).Status);
        var retained = await c.GetFromJsonAsync<JsonObject>($"/api/customers/{customerId}/details");
        Assert.False(retained!["contacts"]![0]!["active"]!.GetValue<bool>());
        Assert.Contains(retained["addresses"]!.AsArray(), entry =>
            entry!["id"]!.GetValue<Guid>() == Id(address.Body) && !entry["active"]!.GetValue<bool>());
        Assert.Null(retained["defaultPickupAddressId"]);
        Assert.Equal(Id(delivery.Body), retained["defaultDeliveryAddressId"]!.GetValue<Guid>());
    }
    [PostgresFact]
    public async Task Recurring_schedules_respect_local_time_and_active_orders_cannot_lose_capacity()
    {
        using var c = await Factory.Login(); var order = await ActiveOrder(c); var courierId = order["courierId"]!.GetValue<Guid>();
        var serviceAt = order["serviceAt"]!.GetValue<DateTimeOffset>(); var end = order["reservationEnd"]!.GetValue<DateTimeOffset>();
        var slots = await c.GetFromJsonAsync<JsonArray>($"/api/availability?courierId={courierId}"); var slot = slots!.First(x => x!["blocked"]!.GetValue<bool>() is false)!.AsObject();
        var breakSlot = await Send(c, $"/availability/{Id(slot)}", new SlotUpdateRequest(Version(slot), slot["start"]!.GetValue<DateTimeOffset>(), serviceAt.AddMinutes(30), false, "Acortar con pedido activo", true, "Prueba de rechazo"), method: HttpMethod.Put);
        Assert.Equal(HttpStatusCode.BadRequest, breakSlot.Status);
        var localDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow.AddDays(3), Pricing.Zone).DateTime);
        var dayOfWeek = localDay.DayOfWeek;
        var recurring = new RecurringSlotRequest(courierId, localDay, localDay, [dayOfWeek], new TimeOnly(22, 0), new TimeOnly(2, 0), false, "Turno nocturno de prueba");
        var created = await Send(c, "/availability/recurring", recurring); Ok(created); Assert.Equal(1, created.Body["count"]!.GetValue<int>());
        var repeated = await Send(c, "/availability/recurring", recurring); Assert.Equal(HttpStatusCode.BadRequest, repeated.Status);
        var newSlots = await c.GetFromJsonAsync<JsonArray>($"/api/availability?courierId={courierId}"); var occurrence = newSlots!.First(x => x!["recurrenceId"]?.GetValue<Guid>() == created.Body["recurrenceId"]!.GetValue<Guid>())!;
        var startUtc = occurrence["start"]!.GetValue<DateTimeOffset>(); var endUtc = occurrence["end"]!.GetValue<DateTimeOffset>();
        Assert.Equal(localDay, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(startUtc, Pricing.Zone).DateTime));
        Assert.Equal(localDay.AddDays(1), DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(endUtc, Pricing.Zone).DateTime));
        Assert.True(endUtc > startUtc);
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Audit.AnyAsync(a => a.EntityType == nameof(CapacitySlot)));
        Assert.NotEqual(DateTimeOffset.MinValue, end);
    }
    [PostgresFact]
    public async Task Reassignment_rechecks_capacity_and_refuses_transfer_after_custody()
    {
        using var c = await Factory.Login(); var order = await ActiveOrder(c); var oldCourier = order["courierId"]!.GetValue<Guid>();
        var start = order["serviceAt"]!.GetValue<DateTimeOffset>(); var newCourier = await Courier(c, start);
        var request = new ReservationRequest(Version(order), newCourier, order["reservationEnd"]!.GetValue<DateTimeOffset>(), "Reasignación de prueba", true);
        var path = $"/orders/{Id(order)}/reservation";
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, path, request with { RouteReviewed = false })).Status);
        var saved = await Send(c, path, request); Ok(saved); Assert.Equal(newCourier, saved.Body["courierId"]!.GetValue<Guid>()); Assert.NotEqual(oldCourier, newCourier);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, path, request with { Version = Version(order) + 2 })).Status);
        var current = saved.Body;
        foreach (var next in new[] { OrderStatus.ToPickup, OrderStatus.AtPickup }) { var result = await Send(c, $"/orders/{Id(current)}/transition", new TransitionRequest(Version(current), next, "Etapa de prueba")); Ok(result); current = result.Body; }
        await ReceiptBeforeTransition(c, current, OrderStatus.Collected);
        var collected = await Send(c, $"/orders/{Id(current)}/transition", new TransitionRequest(Version(current), OrderStatus.Collected, "Custodia de prueba")); Ok(collected); current = collected.Body;
        var otherCourier = await Courier(c, start);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, path, new ReservationRequest(Version(current), otherCourier, current["reservationEnd"]!.GetValue<DateTimeOffset>(), "No transferimos custodia", true))).Status);
    }
}
