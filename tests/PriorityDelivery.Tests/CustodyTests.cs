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
    private static async Task ReceiptBeforeTransition(HttpClient c, JsonObject order, OrderStatus next)
    {
        CustodyStage? stage = next switch { OrderStatus.Collected => CustodyStage.Pickup, OrderStatus.Delivered => CustodyStage.Delivery, OrderStatus.Returned => CustodyStage.Return, _ => null };
        if (!stage.HasValue) return;
        var challenge = await Send(c, $"/orders/{Id(order)}/custody/challenges", new ChallengeRequest(stage.Value, "12345678", DateTimeOffset.UtcNow.AddHours(2))); Ok(challenge);
        Ok(await Send(c, $"/orders/{Id(order)}/custody/receipts", new ReceiptRequest(Version(order), Id(challenge.Body), "12345678", "Persona de prueba", "Íntegro", "Constancia operativa de prueba", null)));
    }
    private async Task<JsonObject> ActiveOrder(HttpClient c)
    {
        await Coverage(c); var start = DateTimeOffset.UtcNow.AddMinutes(10); var courier = await Courier(c, start);
        var (o, q) = await Quote(c, await Order(c, await Customer(c), ServiceMode.Urgent), start); o = await Pending(c, o);
        var result = await Send(c, $"/orders/{Id(o)}/confirm", new ConfirmRequest(Version(o), Id(q), courier, start.AddHours(2), true, true, true, "Prueba")); Ok(result); return result.Body;
    }
    [PostgresFact]
    public async Task Private_evidence_has_integrity_and_cannot_be_read_from_another_order()
    {
        using var c = await Factory.Login(); var o = await Order(c, await Customer(c)); var other = await Order(c, await Customer(c));
        var bytes = "%PDF-1.7\nDevelopment fixture only\n%%EOF"u8.ToArray();
        var r = await Send(c, $"/orders/{Id(o)}/evidence", new EvidenceRequest("prueba.pdf", "application/pdf", bytes, "Constancia de prueba")); Ok(r);
        var duplicate = await Send(c, $"/orders/{Id(o)}/evidence", new EvidenceRequest("otra.pdf", "application/pdf", bytes, "Mismo archivo")); Ok(duplicate); Assert.Equal(Id(r.Body), Id(duplicate.Body));
        var path = $"/api/orders/{Id(o)}/evidence/{Id(r.Body)}/download";
        using var anonymous = Factory.CreateClient(); Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/orders/{Id(other)}/evidence/{Id(r.Body)}/download")).StatusCode);
        var download = await c.GetAsync(path); Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync()); Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(o)}/evidence", new EvidenceRequest("bad.png", "image/png", "<script>bad</script>"u8.ToArray(), "Inválido"))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(o)}/evidence", new EvidenceRequest("../bad.pdf", "application/pdf", bytes, "Ruta inválida"))).Status);
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Audit.AnyAsync(x => x.EntityId == Id(r.Body) && x.Action == "Downloaded"));
    }
    [PostgresFact]
    public async Task Custody_code_attempts_persist_and_lock_after_five_failures()
    {
        using var c = await Factory.Login(); var o = await ActiveOrder(c);
        foreach (var state in new[] { OrderStatus.ToPickup, OrderStatus.AtPickup })
        { var r = await Send(c, $"/orders/{Id(o)}/transition", new TransitionRequest(Version(o), state, "Prueba")); Ok(r); o = r.Body; }
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(o)}/transition", new TransitionRequest(Version(o), OrderStatus.Collected, "No hay constancia"))).Status);
        var challenge = await Send(c, $"/orders/{Id(o)}/custody/challenges", new ChallengeRequest(CustodyStage.Pickup, "12345678", DateTimeOffset.UtcNow.AddHours(1))); Ok(challenge);
        var request = new ReceiptRequest(Version(o), Id(challenge.Body), "87654321", "Persona", "Íntegro", "", null);
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(o)}/custody/receipts", request)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(o)}/custody/receipts", request with { Code = "12345678" })).Status);
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(5, (await db.CustodyChallenges.FindAsync(Id(challenge.Body)))!.Attempts);
        await ReceiptBeforeTransition(c, o, OrderStatus.Collected);
        var result = await Send(c, $"/orders/{Id(o)}/transition", new TransitionRequest(Version(o), OrderStatus.Collected, "Verificación completada")); Ok(result);
    }
}
