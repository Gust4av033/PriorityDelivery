using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Modules;
using PriorityDelivery.Api.Persistence;
using Xunit;

namespace PriorityDelivery.Tests;

public class TrackingRuleTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    [Fact]
    public void Stationary_detection_uses_continuous_quality_samples_and_recovers_once()
    {
        var state = new TrackingState { MonitoringSince = Start }; var rules = new TariffRules(); var events = new List<TrackingDetection>();
        for (var minute = 0; minute <= 8; minute++) events.AddRange(TrackingDetectionRules.Apply(state, new(Start.AddMinutes(minute), 13.7, -89.2, 8, 0), OrderStatus.InTransit, rules, 1000, null, null));
        Assert.Single(events, x => x.Kind == "Stopped"); Assert.Single(events, x => x.Kind == "ProlongedStop");
        Assert.Contains(TrackingDetectionRules.Apply(state, new(Start.AddMinutes(9), 13.71, -89.21, 8, 5), OrderStatus.InTransit, rules, 1000, null, null), x => x.Kind == "MovementRestored");
        Assert.DoesNotContain(TrackingDetectionRules.Apply(state, new(Start.AddMinutes(10), 13.72, -89.22, 8, 5), OrderStatus.InTransit, rules, 1000, null, null), x => x.Kind == "MovementRestored");
    }
    [Fact]
    public void Inaccurate_gapped_and_pickup_samples_do_not_claim_stationary_travel()
    {
        var state = new TrackingState { MonitoringSince = Start }; var rules = new TariffRules();
        Assert.Empty(TrackingDetectionRules.Apply(state, new(Start, 13.7, -89.2, 200, 0), OrderStatus.InTransit, rules, 1000, null, null)); Assert.Null(state.LastValidAt);
        for (var minute = 0; minute <= 9; minute += 3) Assert.Empty(TrackingDetectionRules.Apply(state, new(Start.AddMinutes(minute), 13.7, -89.2, 8, 0), OrderStatus.InTransit, rules, 1000, null, null));
        for (var minute = 10; minute <= 20; minute++) Assert.Empty(TrackingDetectionRules.Apply(state, new(Start.AddMinutes(minute), 13.7, -89.2, 8, 0), OrderStatus.AtPickup, rules, 1000, null, null));
        Assert.False(state.StopRaised);
        Assert.Empty(TrackingDetectionRules.Apply(state, new(Start.AddMinutes(1), 13.7, -89.2, 8, 0), OrderStatus.InTransit, rules, 1000, null, null));
        Assert.Empty(TrackingDetectionRules.Apply(state, new(Start.AddMinutes(21), 13.7, -89.2, 8, 0), OrderStatus.Collected, rules, 1000, null, null));
        Assert.False(state.StopRaised);
    }
    [Fact]
    public void Sustained_deviation_approach_loss_and_recovery_are_deduplicated()
    {
        var state = new TrackingState { MonitoringSince = Start }; var rules = new TariffRules(); var route = Guid.NewGuid();
        Assert.Empty(TrackingDetectionRules.Apply(state, new(Start, 13.7, -89.2, 8, 5), OrderStatus.InTransit, rules, 500, 250, route));
        var deviation = TrackingDetectionRules.Apply(state, new(Start.AddMinutes(1), 13.71, -89.21, 8, 5), OrderStatus.InTransit, rules, 290, 250, route);
        Assert.Contains(deviation, x => x.Kind == "RouteDeviation"); Assert.Contains(deviation, x => x.Kind == "ApproachingDelivery");
        Assert.Empty(TrackingDetectionRules.Apply(state, new(Start.AddMinutes(2), 13.72, -89.22, 8, 5), OrderStatus.InTransit, rules, 280, 250, route));
        Assert.Contains(TrackingDetectionRules.Apply(state, new(Start.AddMinutes(3), 13.73, -89.23, 8, 5), OrderStatus.InTransit, rules, 280, 50, route), x => x.Kind == "RouteRestored");
        Assert.Equal("LocationLost", TrackingDetectionRules.Loss(state, Start.AddMinutes(5), rules)!.Kind);
        Assert.Null(TrackingDetectionRules.Loss(state, Start.AddMinutes(6), rules));
        Assert.Contains(TrackingDetectionRules.Apply(state, new(Start.AddMinutes(7), 13.73, -89.23, 8, 0), OrderStatus.InTransit, rules, 280, 50, route), x => x.Kind == "LocationRestored");
        Assert.False(state.StopRaised);
    }
}

public partial class IntegrationTests
{
    private static async Task<(HttpStatusCode Status, JsonObject Body)> Telemetry(HttpClient c, Guid id, string token, TelemetryRequest body, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/integrations/telemetry/{id}") { Content = JsonContent.Create(body, options: Json.Options) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token); request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        var response = await c.SendAsync(request); var text = await response.Content.ReadAsStringAsync(); return (response.StatusCode, text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!.AsObject());
    }
    private async Task<(JsonObject Order, JsonObject Device, string Token)> TrackingFixture(HttpClient c)
    {
        var o = await ActiveOrder(c); var result = await Send(c, $"/orders/{Id(o)}/transition", new TransitionRequest(Version(o), OrderStatus.ToPickup, "Inicio de prueba")); Ok(result); o = result.Body;
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)); var device = await Send(c, "/tracking/devices", new DeviceRequest(o["courierId"]!.GetValue<Guid>(), "Dispositivo prueba", token)); Ok(device);
        return (o, device.Body, token);
    }
    private static TelemetryRequest Sample(JsonObject order, JsonObject device) => new(Guid.NewGuid(), Id(device), order["courierId"]!.GetValue<Guid>(), Id(order), 1, DateTimeOffset.UtcNow.AddSeconds(-1), 13.70, -89.20, 8, 1, null);
    [PostgresFact]
    public async Task Telemetry_authentication_assignment_duplicates_and_late_samples_are_enforced()
    {
        using var c = await Factory.Login(); using var external = Factory.CreateClient(); var (order, device, token) = await TrackingFixture(c); var sample = Sample(order, device);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Telemetry(external, Id(device), new string('F', 64), sample)).Status);
        var other = await Order(c, await Customer(c)); Assert.Equal(HttpStatusCode.BadRequest, (await Telemetry(external, Id(device), token, sample with { OrderId = Id(other) })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Telemetry(external, Id(device), token, sample with { CapturedAt = DateTimeOffset.UtcNow.AddHours(1) })).Status);
        var key = Guid.NewGuid().ToString(); var accepted = await Telemetry(external, Id(device), token, sample, key); Ok(accepted);
        var retry = await Telemetry(external, Id(device), token, sample, key); Ok(retry); Assert.Equal(accepted.Body.ToJsonString(), retry.Body.ToJsonString());
        var duplicate = await Telemetry(external, Id(device), token, sample); Ok(duplicate); Assert.True(duplicate.Body["duplicate"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Conflict, (await Telemetry(external, Id(device), token, sample with { Latitude = 13.5 })).Status);
        var late = await Telemetry(external, Id(device), token, sample with { EventId = Guid.NewGuid(), Sequence = 0, CapturedAt = sample.CapturedAt.AddMinutes(-1) }); Ok(late); Assert.True(late.Body["late"]!.GetValue<bool>());
        var devices = await c.GetFromJsonAsync<JsonArray>("/api/tracking/devices"); var current = devices!.Single(d => d!["id"]!.GetValue<Guid>() == Id(device))!.AsObject();
        Ok(await Send(c, $"/tracking/devices/{Id(device)}/revoke", new DeviceRevokeRequest(Version(current), "Fin de prueba")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Telemetry(external, Id(device), token, sample)).Status);
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>(); Assert.Equal(2, await db.TelemetryEvents.CountAsync(x => x.DeviceId == Id(device)));
    }
    [PostgresFact]
    public async Task Tracking_notices_survive_contexts_loss_is_unique_and_acknowledgement_is_per_actor()
    {
        using var c = await Factory.Login(); using var external = Factory.CreateClient(); var (order, device, token) = await TrackingFixture(c); var sample = Sample(order, device);
        Ok(await Telemetry(external, Id(device), token, sample));
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>(); var processor = scope.ServiceProvider.GetRequiredService<TrackingProcessor>();
            await using var tx = await db.Database.BeginTransactionAsync(); await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(71204701)");
            await processor.Sweep(DateTimeOffset.UtcNow.AddMinutes(3)); await db.SaveChangesAsync(); await tx.CommitAsync();
        }
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>(); await scope.ServiceProvider.GetRequiredService<TrackingProcessor>().Sweep(DateTimeOffset.UtcNow.AddMinutes(4)); await db.SaveChangesAsync();
            Assert.Equal(1, await db.TrackingNotices.CountAsync(x => x.OrderId == Id(order) && x.Kind == "LocationLost"));
        }
        var detail = await c.GetFromJsonAsync<JsonObject>($"/api/orders/{Id(order)}/tracking"); var notice = detail!["notices"]!.AsArray().First(x => x!["kind"]!.GetValue<string>() == "LocationLost")!.AsObject();
        using var reader = await Factory.Login("Reader"); Ok(await Send(reader, $"/notifications/{Id(notice)}/acknowledge", new AcknowledgeNoticeRequest("Leído")));
        var unread = await reader.GetFromJsonAsync<JsonObject>("/api/notifications?unread=true"); Assert.DoesNotContain(unread!["items"]!.AsArray(), x => x!["id"]!.GetValue<Guid>() == Id(notice));
        var adminUnread = await c.GetFromJsonAsync<JsonObject>("/api/notifications?unread=true"); Assert.Contains(adminUnread!["items"]!.AsArray(), x => x!["id"]!.GetValue<Guid>() == Id(notice));
        Ok(await Telemetry(external, Id(device), token, sample with { EventId = Guid.NewGuid(), Sequence = 2, CapturedAt = DateTimeOffset.UtcNow, Latitude = 13.701 }));
        detail = await c.GetFromJsonAsync<JsonObject>($"/api/orders/{Id(order)}/tracking"); Assert.Contains(detail!["notices"]!.AsArray(), x => x!["kind"]!.GetValue<string>() == "LocationRestored");
    }
    [PostgresFact]
    public async Task Planned_routes_require_location_review_feasible_windows_and_preserve_contract()
    {
        using var c = await Factory.Login(); var order = await ActiveOrder(c);
        var request = new RouteRequest(Version(order), RouteTarget.Pickup, [[-89.201, 13.701], [-89.20, 13.70]], 5, 1, 2, "Navegación manual de prueba", "Revisión de seguridad de prueba", "Ruta inicial", false, false, false);
        var path = $"/orders/{Id(order)}/routes";
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, path, request)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, path, request with { LocationConfirmed = true, NavigationMinutes = 500 })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, path, request with { LocationConfirmed = true, EstimatedCost = 100 })).Status);
        var saved = await Send(c, path, request with { LocationConfirmed = true }); Ok(saved);
        Assert.Equal(order["originalEta"]!.ToJsonString(), saved.Body["order"]!["originalEta"]!.ToJsonString());
        Assert.Equal(order["acceptedTotal"]!.ToJsonString(), saved.Body["order"]!["acceptedTotal"]!.ToJsonString());
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, path, request with { LocationConfirmed = true })).Status);
        var routeId = saved.Body["route"]!["id"]!.GetValue<Guid>();
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"OrderRoutes\" WHERE \"Id\" = {routeId}"));
    }
}
