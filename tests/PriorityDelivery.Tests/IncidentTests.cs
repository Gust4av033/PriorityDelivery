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
    public async Task Case_resolution_requires_cause_and_compensation_is_atomic_and_unique()
    {
        using var c = await Factory.Login(); var order = await ActiveOrder(c);
        var opened = await Send(c, "/cases", new CaseRequest(Id(order), Version(order), IncidentKind.Damage, "Daño de prueba", true)); Ok(opened); var x = opened.Body;
        var orderDetail = await c.GetFromJsonAsync<JsonObject>($"/api/orders/{Id(order)}");
        Assert.Equal("Incident", orderDetail!["order"]!["status"]!.GetValue<string>());
        Assert.Equal(order["acceptedTotal"]!.ToJsonString(), orderDetail["order"]!["acceptedTotal"]!.ToJsonString());
        var update = new CaseUpdateRequest(Version(x), CaseStatus.Resolved, "", "Operador prueba", "Pago acordado", "Investigación de prueba");
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/cases/{Id(x)}", update, method: HttpMethod.Put)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/cases/{Id(x)}/compensation", new CompensationRequest(Version(x), 2, "Prueba prematura"))).Status);
        var closed = await Send(c, $"/cases/{Id(x)}", update with { Cause = "Daño acreditado en pruebas" }, method: HttpMethod.Put); Ok(closed); x = closed.Body;
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, $"/cases/{Id(x)}", update, method: HttpMethod.Put)).Status);
        var key = Guid.NewGuid().ToString(); var pay = new CompensationRequest(Version(x), 2.50m, "Referencia comprobante de prueba");
        var paid = await Send(c, $"/cases/{Id(x)}/compensation", pay, key); Ok(paid);
        var replay = await Send(c, $"/cases/{Id(x)}/compensation", pay, key); Ok(replay); Assert.Equal(paid.Body.ToJsonString(), replay.Body.ToJsonString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/cases/{Id(x)}/compensation", pay with { Version = Version(paid.Body) })).Status);
        using var reader = await Factory.Login("Reader"); Assert.Equal(HttpStatusCode.Forbidden, (await Send(reader, $"/cases/{Id(x)}/compensation", pay)).Status);
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>(); var orderId = Id(order);
        Assert.Single(await db.Ledger.Where(e => e.OrderId == orderId && e.Kind == "Refund").ToListAsync());
        Assert.Equal(3, await db.CaseEvents.CountAsync(e => e.CaseId == Id(x)));
    }

    [PostgresFact]
    public async Task Case_evidence_cannot_cross_orders_or_change_after_resolution()
    {
        using var c = await Factory.Login(); var order = await Order(c, await Customer(c)); var other = await Order(c, await Customer(c));
        var evidence = await Send(c, $"/orders/{Id(order)}/evidence", new EvidenceRequest("case.pdf", "application/pdf", "%PDF-1.7\nCase fixture\n%%EOF"u8.ToArray(), "Evidencia caso de prueba")); Ok(evidence);
        var a = await Send(c, "/cases", new CaseRequest(Id(order), Version(order), IncidentKind.Claim, "Reclamación prueba", false)); Ok(a);
        var b = await Send(c, "/cases", new CaseRequest(Id(other), Version(other), IncidentKind.Claim, "Otro expediente prueba", false)); Ok(b);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/cases/{Id(b.Body)}/evidence", new CaseEvidenceRequest(Version(b.Body), Id(evidence.Body)))).Status);
        var linked = await Send(c, $"/cases/{Id(a.Body)}/evidence", new CaseEvidenceRequest(Version(a.Body), Id(evidence.Body))); Ok(linked);
        var closed = await Send(c, $"/cases/{Id(a.Body)}", new CaseUpdateRequest(Version(linked.Body), CaseStatus.Resolved, "Investigada", "Operador", "Sin pago", "Cierre de prueba"), method: HttpMethod.Put); Ok(closed);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/cases/{Id(a.Body)}/evidence", new CaseEvidenceRequest(Version(closed.Body), Id(evidence.Body)))).Status);
        var detail = await c.GetFromJsonAsync<JsonObject>($"/api/cases/{Id(a.Body)}"); Assert.Single(detail!["evidence"]!.AsArray());
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"CaseEvidence\" WHERE \"CaseId\" = {Id(a.Body)}"));
    }

    [PostgresFact]
    public async Task Reversals_and_measurement_corrections_preserve_history_and_profitability()
    {
        using var c = await Factory.Login(); var order = await Order(c, await Customer(c)); var id = Id(order);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{id}/measurements", new MeasurementRequest(null, 10, 30, "Prueba"))).Status);
        Ok(await Send(c, $"/orders/{id}/transition", new TransitionRequest(Version(order), OrderStatus.Cancelled, "Cancelación de prueba")));
        var income = await Send(c, "/ledger", new LedgerRequest(id, "Income", 20, "Cobro de prueba", DateTimeOffset.UtcNow)); Ok(income);
        var cost = await Send(c, "/ledger", new LedgerRequest(id, "Cost", 6, "Gasto de prueba", DateTimeOffset.UtcNow)); Ok(cost);
        var key = Guid.NewGuid().ToString(); var reverse = await Send(c, $"/ledger/{Id(cost.Body)}/reverse", new ReversalRequest("Duplicado de prueba"), key); Ok(reverse);
        var replay = await Send(c, $"/ledger/{Id(cost.Body)}/reverse", new ReversalRequest("Duplicado de prueba"), key); Ok(replay); Assert.Equal(reverse.Body.ToJsonString(), replay.Body.ToJsonString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/ledger/{Id(cost.Body)}/reverse", new ReversalRequest("Duplicado"))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/ledger/{Id(reverse.Body)}/reverse", new ReversalRequest("Reversión de reversión"))).Status);
        Ok(await Send(c, "/ledger", new LedgerRequest(id, "Cost", 4, "Costo correcto de prueba", DateTimeOffset.UtcNow)));
        var noMeasure = (await c.GetFromJsonAsync<JsonArray>("/api/reports/profitability"))!.Single(x => x!["id"]!.GetValue<Guid>() == id)!;
        Assert.Null(noMeasure["marginPerKm"]);
        var first = await Send(c, $"/orders/{id}/measurements", new MeasurementRequest(null, 20, 60, "Bitácora de prueba")); Ok(first);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, $"/orders/{id}/measurements", new MeasurementRequest(null, 10, 30, "Corrección obsoleta"))).Status);
        Ok(await Send(c, $"/orders/{id}/measurements", new MeasurementRequest(Id(first.Body), 10, 30, "Corrección según bitácora")));
        var row = (await c.GetFromJsonAsync<JsonArray>("/api/reports/profitability"))!.Single(x => x!["id"]!.GetValue<Guid>() == id)!;
        Assert.Equal(16, row["margin"]!.GetValue<decimal>()); Assert.Equal(1.6m, row["marginPerKm"]!.GetValue<decimal>()); Assert.Equal(32, row["marginPerHour"]!.GetValue<decimal>());
        var versions = await c.GetFromJsonAsync<JsonArray>($"/api/orders/{id}/measurements"); Assert.Equal(2, versions!.Count);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/reports/profitability.csv")).StatusCode);
    }
}
