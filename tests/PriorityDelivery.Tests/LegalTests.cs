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

public partial class IntegrationTests
{
    private async Task<(JsonObject Order, JsonObject Dossier)> LegalDossierFixture(HttpClient c)
    {
        var order = await ActiveOrder(c);
        var terms = await Send(c, "/legal/documents", new LegalDocumentRequest(LegalDocumentKind.Terms, "Condiciones de prueba", "Texto de prueba <script>alert(1)</script>. No utilizar comercialmente.", "Revisión pendiente de prueba")); Ok(terms);
        var privacy = await Send(c, "/legal/documents", new LegalDocumentRequest(LegalDocumentKind.Privacy, "Privacidad de prueba", "Texto de privacidad solo para pruebas.", "Pendiente")); Ok(privacy);
        var dossier = await Send(c, $"/orders/{Id(order)}/legal", new DossierRequest(Version(order), Id(terms.Body), Id(privacy.Body), "Emisión de prueba")); Ok(dossier);
        return (order, dossier.Body);
    }
    private static async Task<(HttpStatusCode Status, JsonObject Body)> Accept(HttpClient c, Guid id, string token, ElectronicAcceptanceRequest request, string? key = null)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, $"/integrations/legal-acceptance/{id}") { Content = JsonContent.Create(request, options: Json.Options) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token); message.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        var response = await c.SendAsync(message); var body = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, body.Length == 0 ? new JsonObject() : JsonNode.Parse(body)!.AsObject());
    }
    [PostgresFact]
    public async Task Legal_originals_are_immutable_and_waybill_escapes_supplied_text()
    {
        using var c = await Factory.Login(); var (order, dossier) = await LegalDossierFixture(c);
        Assert.True(dossier["draft"]!.GetValue<bool>());
        var html = await c.GetStringAsync($"/api/orders/{Id(order)}/legal/{Id(dossier)}/waybill");
        Assert.Contains("BORRADOR", html); Assert.Contains("&lt;script&gt;", html); Assert.DoesNotContain("<script>", html);
        Assert.Contains(order["reference"]!.GetValue<string>(), html);
        var other = await Order(c, await Customer(c)); Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/orders/{Id(other)}/legal/{Id(dossier)}/waybill")).StatusCode);
        Ok(await Send(c, $"/orders/{Id(order)}/eta", new EtaRequest(Version(order), DateTimeOffset.UtcNow.AddMinutes(50), "Revaloración de prueba")));
        var current = await c.GetFromJsonAsync<JsonObject>($"/api/orders/{Id(order)}/legal");
        Assert.Equal(dossier["snapshot"]!.ToJsonString(), current!["dossiers"]![0]!["snapshot"]!.ToJsonString());
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"LegalDossiers\" SET \"Reason\" = 'changed' WHERE \"Id\" = {Id(dossier)}"));
        var termsId = dossier["termsId"]!.GetValue<Guid>();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"LegalDocuments\" WHERE \"Id\" = {termsId}"));
    }
    [PostgresFact]
    public async Task Electronic_acceptance_is_bound_to_exact_version_and_token_and_is_idempotent()
    {
        using var c = await Factory.Login(); using var external = Factory.CreateClient();
        var (order, dossier) = await LegalDossierFixture(c); var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var challenge = await Send(c, $"/orders/{Id(order)}/legal/{Id(dossier)}/challenges", new AcceptanceChallengeRequest(token, DateTimeOffset.UtcNow.AddHours(1))); Ok(challenge);
        var request = new ElectronicAcceptanceRequest(dossier["sha256"]!.GetValue<string>(), "Persona de prueba", true, true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Accept(external, Id(challenge.Body), new string('A', 64), request)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Accept(external, Id(challenge.Body), token, request with { DossierSha256 = "different" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Accept(external, Id(challenge.Body), token, request with { PrivacyAcknowledged = false })).Status);
        var key = Guid.NewGuid().ToString(); var accepted = await Accept(external, Id(challenge.Body), token, request, key); Ok(accepted);
        var replay = await Accept(external, Id(challenge.Body), token, request, key); Ok(replay); Assert.Equal(accepted.Body.ToJsonString(), replay.Body.ToJsonString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Accept(external, Id(challenge.Body), token, request)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await external.GetAsync($"/api/orders/{Id(order)}")).StatusCode);
        using var scope = Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.LegalAcceptances.CountAsync(x => x.DossierId == Id(dossier)));
        Assert.False(await db.Audit.AnyAsync(x => x.ChangesJson.Contains(token)));
        Assert.False(await db.Idempotency.AnyAsync(x => x.RequestHash.Contains(token) || x.ResponseJson.Contains(token)));
    }
    [PostgresFact]
    public async Task Acceptance_tokens_are_revocable_and_resource_scoped()
    {
        using var c = await Factory.Login(); using var external = Factory.CreateClient(); var (order, dossier) = await LegalDossierFixture(c);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)); var path = $"/orders/{Id(order)}/legal/{Id(dossier)}/challenges";
        var challenge = await Send(c, path, new AcceptanceChallengeRequest(token, DateTimeOffset.UtcNow.AddMinutes(5))); Ok(challenge);
        external.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.OK, (await external.GetAsync($"/integrations/legal-acceptance/{Id(challenge.Body)}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await external.GetAsync($"/integrations/legal-acceptance/{Guid.NewGuid()}")).StatusCode);
        var revoked = await Send(c, $"/legal/challenges/{Id(challenge.Body)}/revoke", new RevokeAcceptanceRequest(Version(challenge.Body), "Revocación de prueba")); Ok(revoked);
        Assert.Equal(HttpStatusCode.Unauthorized, (await external.GetAsync($"/integrations/legal-acceptance/{Id(challenge.Body)}")).StatusCode);
        var request = new ElectronicAcceptanceRequest(dossier["sha256"]!.GetValue<string>(), "Prueba", true, true);
        Assert.Equal(HttpStatusCode.BadRequest, (await Accept(external, Id(challenge.Body), token, request)).Status);
        using var reader = await Factory.Login("Reader"); Assert.Equal(HttpStatusCode.Forbidden, (await Send(reader, path, new AcceptanceChallengeRequest(token, DateTimeOffset.UtcNow.AddHours(1)))).Status);
    }
    [PostgresFact]
    public async Task Documented_acceptance_requires_private_evidence_for_same_order()
    {
        using var c = await Factory.Login(); var (order, dossier) = await LegalDossierFixture(c); var other = await Order(c, await Customer(c));
        var file = new EvidenceRequest("acceptance.pdf", "application/pdf", "%PDF-1.7\nAcceptance fixture\n%%EOF"u8.ToArray(), "Aceptación de prueba");
        var otherEvidence = await Send(c, $"/orders/{Id(other)}/evidence", file); Ok(otherEvidence);
        var body = new DocumentedAcceptanceRequest("Persona", "SignedDocument", Id(otherEvidence.Body), "Prueba de recepción documental");
        var path = $"/orders/{Id(order)}/legal/{Id(dossier)}/acceptance";
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, path, body)).Status);
        var evidence = await Send(c, $"/orders/{Id(order)}/evidence", file); Ok(evidence);
        var accepted = await Send(c, path, body with { EvidenceId = Id(evidence.Body) }); Ok(accepted);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, path, body with { EvidenceId = Id(evidence.Body) })).Status);
    }
}
