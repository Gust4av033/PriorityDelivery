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
    private static async Task<JsonObject> NewVehicle(HttpClient c)
    {
        var r = await Send(c, "/vehicles", new VehicleRequest(0, "T-" + Guid.NewGuid().ToString("N")[..12], "Motocicleta de prueba", VehicleStatus.Ready, 5, 38, 28, 26, 100, null, null, "Solo pruebas")); Ok(r); return r.Body;
    }
    [PostgresFact]
    public async Task Vehicle_logs_post_one_cost_and_reject_reversed_odometer()
    {
        using var c = await Factory.Login(); var v = await NewVehicle(c); var key = Guid.NewGuid().ToString();
        var body = new VehicleLogRequest(Version(v), VehicleLogKind.Fuel, 110, 3, 5, DateTimeOffset.UtcNow.AddMinutes(-1), "Combustible de prueba", null, null, null);
        var first = await Send(c, $"/vehicles/{Id(v)}/logs", body, key); Ok(first);
        var replay = await Send(c, $"/vehicles/{Id(v)}/logs", body, key); Ok(replay); Assert.Equal(first.Body.ToJsonString(), replay.Body.ToJsonString());
        var current = first.Body["vehicle"]!.AsObject(); Assert.Equal(110, current["odometerKm"]!.GetValue<decimal>());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/vehicles/{Id(v)}/logs", body with { Version = Version(current), OdometerKm = 109 })).Status);
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>(); var vehicleId = Id(v);
        Assert.Equal(1, await db.Ledger.CountAsync(x => x.VehicleId == vehicleId));
        Assert.Equal(5, await db.Ledger.Where(x => x.VehicleId == vehicleId).SumAsync(x => x.Amount));
    }
    [PostgresFact]
    public async Task Vehicle_maintenance_blocks_confirmation_and_breakdown_marks_active_orders()
    {
        using var c = await Factory.Login(); var o = await ActiveOrder(c); var vehicleId = o["vehicleId"]!.GetValue<Guid>();
        var detail = await c.GetFromJsonAsync<JsonObject>($"/api/vehicles/{vehicleId}"); var v = detail!["vehicle"]!.AsObject();
        var request = new VehicleRequest(Version(v), v["plate"]!.GetValue<string>(), "Moto", VehicleStatus.Maintenance, 5, 38, 28, 26, 100, 100, null, "Avería detectada");
        Ok(await Send(c, $"/vehicles/{vehicleId}", request, method: HttpMethod.Put));
        var updated = await c.GetFromJsonAsync<JsonObject>($"/api/orders/{Id(o)}"); Assert.Equal("Incident", updated!["order"]!["status"]!.GetValue<string>());
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var courier = await db.Couriers.FindAsync(o["courierId"]!.GetValue<Guid>());
        await Assert.ThrowsAsync<RuleViolation>(() => VehicleEndpoints.CheckVehicle(db, courier!, Cargo, DateTimeOffset.UtcNow.AddHours(1)));
    }
}
