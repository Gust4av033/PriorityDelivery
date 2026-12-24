using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public record LegalDocumentRequest(LegalDocumentKind Kind, string Title, string Body, string ReviewReference);
public record DossierRequest(long OrderVersion, Guid TermsId, Guid PrivacyId, string Reason);
public record DocumentedAcceptanceRequest(string PersonName, string Method, Guid EvidenceId, string Notes);
public record AcceptanceChallengeRequest(string Token, DateTimeOffset ExpiresAt) : ISensitiveRequest;
public record RevokeAcceptanceRequest(long Version, string Reason);
public record ElectronicAcceptanceRequest(string DossierSha256, string PersonName, bool TermsAccepted, bool PrivacyAcknowledged);

public static class LegalEndpoints
{
    public const string DraftNotice = "BORRADOR · Pendiente de validación profesional. No acredita cumplimiento jurídico ni firma electrónica certificada.";
    public static void MapLegal(this RouteGroupBuilder api, WebApplication app)
    {
        api.MapGet("/legal/documents", async (AppDbContext db) => (await db.LegalDocuments.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(500).ToListAsync()).Select(DocumentView));
        api.MapGet("/legal/documents/{id:guid}", async (Guid id, AppDbContext db) => DocumentView(await db.LegalDocuments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id) ?? throw new KeyNotFoundException()));
        api.MapPost("/legal/documents", (LegalDocumentRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            Commands.Text(r.Title, "Título", 180); Commands.Text(r.Body, "Texto del documento", 12000); TariffRules.Require(Enum.IsDefined(r.Kind) && r.ReviewReference.Length <= 1000, "Tipo o referencia inválidos.");
            var revision = (await db.LegalDocuments.Where(x => x.Kind == r.Kind).MaxAsync(x => (int?)x.Revision) ?? 0) + 1;
            var x = new LegalDocument { Kind = r.Kind, Revision = revision, Title = r.Title, Body = r.Body, ReviewReference = r.ReviewReference, Sha256 = Hash(r.Body), Actor = ctx.User.Identity!.Name! };
            db.LegalDocuments.Add(x); return DocumentView(x);
        })).RequireAuthorization("Admin");
        api.MapGet("/orders/{orderId:guid}/legal", async (Guid orderId, AppDbContext db) =>
        {
            if (!await db.Orders.AnyAsync(x => x.Id == orderId)) throw new KeyNotFoundException();
            var dossiers = await db.LegalDossiers.AsNoTracking().Where(x => x.OrderId == orderId).OrderByDescending(x => x.Revision).ToListAsync();
            var acceptances = await db.LegalAcceptances.AsNoTracking().Where(x => x.Dossier.OrderId == orderId).Select(x => new { x.Id, x.DossierId, x.DossierSha256, x.PersonName, x.Method, x.Actor, x.EvidenceId, x.CreatedAt, x.Notes }).ToListAsync();
            var challenges = await db.LegalAcceptanceChallenges.AsNoTracking().Where(x => x.Dossier.OrderId == orderId).OrderByDescending(x => x.CreatedAt).Select(x => new { x.Id, x.DossierId, x.ExpiresAt, x.UsedAt, x.RevokedAt, x.Version }).ToListAsync();
            return new { notice = DraftNotice, dossiers = dossiers.Select(DossierView), acceptances, challenges };
        });
        api.MapPost("/orders/{orderId:guid}/legal", (Guid orderId, DossierRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var order = await db.Orders.Include(x => x.Customer).Include(x => x.Courier).SingleOrDefaultAsync(x => x.Id == orderId) ?? throw new KeyNotFoundException();
            Commands.Version(order, r.OrderVersion); Commands.Text(r.Reason, "Motivo de emisión");
            TariffRules.Require(order.AcceptedQuoteId.HasValue, "El pedido debe conservar una cotización aceptada.");
            var terms = await db.LegalDocuments.FindAsync(r.TermsId) ?? throw new KeyNotFoundException(); var privacy = await db.LegalDocuments.FindAsync(r.PrivacyId) ?? throw new KeyNotFoundException();
            TariffRules.Require(terms.Kind == LegalDocumentKind.Terms && privacy.Kind == LegalDocumentKind.Privacy, "Seleccione condiciones y privacidad de sus tipos correspondientes.");
            var quote = await db.Quotes.SingleAsync(x => x.Id == order.AcceptedQuoteId);
            var receipts = await db.CustodyReceipts.AsNoTracking().Where(x => x.OrderId == orderId).OrderBy(x => x.CreatedAt).Select(x => new { x.Id, x.Stage, x.PersonName, x.ExteriorCondition, x.Notes, x.EvidenceId, x.Actor, x.CreatedAt }).ToListAsync();
            var snapshot = Json.Write(new { notice = DraftNotice, capturedAt = DateTimeOffset.UtcNow, order = Views.Order(order), sender = Views.Customer(order.Customer), quote = Views.Quote(quote), receipts, terms = new { terms.Id, terms.Revision, terms.Sha256 }, privacy = new { privacy.Id, privacy.Revision, privacy.Sha256 } });
            TariffRules.Require(snapshot.Length <= 40000, "El expediente excede el límite documental; revise el tamaño de observaciones y condiciones.");
            var x = new LegalDossier { OrderId = orderId, Revision = (await db.LegalDossiers.Where(x => x.OrderId == orderId).MaxAsync(x => (int?)x.Revision) ?? 0) + 1, TermsId = terms.Id, PrivacyId = privacy.Id, SnapshotJson = snapshot, Sha256 = Hash(snapshot), Reason = r.Reason, Actor = ctx.User.Identity!.Name! };
            db.LegalDossiers.Add(x); return DossierView(x);
        })).RequireAuthorization("Operate");
        api.MapGet("/orders/{orderId:guid}/legal/{id:guid}/waybill", async (Guid orderId, Guid id, AppDbContext db, HttpContext ctx) =>
        {
            var x = await db.LegalDossiers.AsNoTracking().Include(x => x.Terms).Include(x => x.Privacy).SingleOrDefaultAsync(x => x.Id == id && x.OrderId == orderId) ?? throw new KeyNotFoundException();
            TariffRules.Require(Hash(x.SnapshotJson) == x.Sha256 && Hash(x.Terms.Body) == x.Terms.Sha256 && Hash(x.Privacy.Body) == x.Privacy.Sha256, "Integridad documental no verificable.");
            db.Audit.Add(new AuditEntry { Actor = ctx.User.Identity!.Name!, EntityType = nameof(LegalDossier), EntityId = id, Action = "Exported", ChangesJson = Json.Write(new { x.OrderId, x.Sha256 }) }); await db.SaveChangesAsync();
            ctx.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; style-src 'unsafe-inline'";
            return Results.File(Encoding.UTF8.GetBytes(Waybill(x)), "text/html; charset=utf-8", $"carta-porte-borrador-{x.OrderId}-v{x.Revision}.html");
        });
        api.MapPost("/orders/{orderId:guid}/legal/{id:guid}/acceptance", (Guid orderId, Guid id, DocumentedAcceptanceRequest r, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
        {
            var dossier = await Dossier(db, orderId, id); await Unaccepted(db, id);
            Commands.Text(r.PersonName, "Nombre de la persona", 160); Commands.Text(r.Notes, "Referencia y alcance de la constancia", 1000);
            TariffRules.Require(r.Method is "SignedDocument" or "EmailRecord" or "RecordedConsent", "Método inválido.");
            TariffRules.Require(await db.Evidence.AnyAsync(x => x.Id == r.EvidenceId && x.OrderId == orderId), "La constancia debe ser una evidencia del mismo pedido.");
            var x = new LegalAcceptance { DossierId = id, DossierSha256 = dossier.Sha256, PersonName = r.PersonName, Method = r.Method, EvidenceId = r.EvidenceId, Notes = r.Notes, Actor = ctx.User.Identity!.Name! };
            db.LegalAcceptances.Add(x); return new { x.Id, x.DossierId, x.DossierSha256, x.Method, notice = DraftNotice };
        })).RequireAuthorization("Operate");
        api.MapPost("/orders/{orderId:guid}/legal/{id:guid}/challenges", (Guid orderId, Guid id, AcceptanceChallengeRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            _ = await Dossier(db, orderId, id); await Unaccepted(db, id);
            TariffRules.Require(ValidToken(r.Token), "Se requiere un token aleatorio de 32 bytes codificado en hexadecimal.");
            var now = DateTimeOffset.UtcNow; TariffRules.Require(r.ExpiresAt.Offset == TimeSpan.Zero && r.ExpiresAt > now && r.ExpiresAt <= now.AddDays(7), "El token debe vencer en los próximos siete días.");
            var hash = Hash(r.Token); TariffRules.Require(!await db.LegalAcceptanceChallenges.AnyAsync(x => x.TokenHash == hash), "Genere un token nuevo.");
            foreach (var previous in await db.LegalAcceptanceChallenges.Where(x => x.DossierId == id && x.UsedAt == null && x.RevokedAt == null).ToListAsync()) { previous.RevokedAt = now; previous.RevocationReason = "Sustituido por una nueva emisión"; }
            var x = new LegalAcceptanceChallenge { DossierId = id, TokenHash = hash, ExpiresAt = r.ExpiresAt }; db.LegalAcceptanceChallenges.Add(x);
            return new { x.Id, x.DossierId, x.ExpiresAt, x.Version };
        })).RequireAuthorization("Operate");
        api.MapPost("/legal/challenges/{id:guid}/revoke", (Guid id, RevokeAcceptanceRequest r, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
        {
            var x = await db.LegalAcceptanceChallenges.FindAsync(id) ?? throw new KeyNotFoundException(); Commands.Version(x, r.Version); Commands.Text(r.Reason, "Motivo");
            TariffRules.Require(x.UsedAt is null && x.RevokedAt is null, "El token ya fue utilizado o revocado."); x.RevokedAt = DateTimeOffset.UtcNow; x.RevocationReason = r.Reason;
            return Commands.View(() => new { x.Id, x.RevokedAt, x.Version });
        })).RequireAuthorization("Operate");

        // Autorización por capacidad de un único expediente, sin cookies internas ni rol de administrador.
        app.MapGet("/integrations/legal-acceptance/{id:guid}", async (Guid id, AppDbContext db, HttpContext ctx) =>
        {
            var challenge = await Authorized(db, id, ctx); if (challenge is null || !Active(challenge)) return Results.Unauthorized();
            var dossier = await db.LegalDossiers.Include(x => x.Terms).Include(x => x.Privacy).SingleAsync(x => x.Id == challenge.DossierId);
            return Results.Ok(new { dossier = DossierView(dossier), terms = DocumentView(dossier.Terms), privacy = DocumentView(dossier.Privacy), notice = DraftNotice });
        }).RequireRateLimiting("legal-capability");
        app.MapPost("/integrations/legal-acceptance/{id:guid}", async (Guid id, ElectronicAcceptanceRequest r, AppDbContext db, Commands cmd, HttpContext ctx) =>
        {
            var challenge = await Authorized(db, id, ctx); if (challenge is null) return Results.Unauthorized();
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, $"legal-capability:{id}")], "LegalCapability"));
            return await cmd.Run(r, async () =>
            {
                // Volver a leer después del bloqueo transaccional para solicitudes concurrentes.
                await db.Entry(challenge).ReloadAsync(); TariffRules.Require(Active(challenge), "Token vencido, revocado o utilizado.");
                var dossier = await db.LegalDossiers.FindAsync(challenge.DossierId) ?? throw new KeyNotFoundException(); await Unaccepted(db, dossier.Id);
                TariffRules.Require(r.DossierSha256 == dossier.Sha256 && r.TermsAccepted && r.PrivacyAcknowledged, "Debe aceptar esta versión exacta y reconocer el aviso de privacidad.");
                Commands.Text(r.PersonName, "Nombre de la persona", 160); challenge.UsedAt = DateTimeOffset.UtcNow;
                var acceptance = new LegalAcceptance { DossierId = dossier.Id, DossierSha256 = dossier.Sha256, PersonName = r.PersonName, Method = "TokenPossession", ChallengeId = id, Actor = ctx.User.Identity!.Name!, Notes = "Posesión de token de un uso. Identidad declarada; pendiente de validación jurídica." };
                db.LegalAcceptances.Add(acceptance); return new { acceptance.Id, acceptance.DossierId, acceptance.DossierSha256, notice = DraftNotice };
            });
        }).RequireRateLimiting("legal-capability");
    }
    private static bool Active(LegalAcceptanceChallenge x) => x.ExpiresAt > DateTimeOffset.UtcNow && x.UsedAt is null && x.RevokedAt is null;
    private static bool ValidToken(string? token) => token is { Length: 64 } && token.All(char.IsAsciiHexDigit);
    private static async Task<LegalAcceptanceChallenge?> Authorized(AppDbContext db, Guid id, HttpContext ctx)
    {
        var header = ctx.Request.Headers.Authorization.ToString(); if (!header.StartsWith("Bearer ", StringComparison.Ordinal)) return null;
        var token = header[7..]; if (!ValidToken(token)) return null;
        var x = await db.LegalAcceptanceChallenges.SingleOrDefaultAsync(x => x.Id == id);
        return x is not null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(x.TokenHash), Encoding.ASCII.GetBytes(Hash(token))) ? x : null;
    }
    private static async Task<LegalDossier> Dossier(AppDbContext db, Guid orderId, Guid id) => await db.LegalDossiers.SingleOrDefaultAsync(x => x.Id == id && x.OrderId == orderId) ?? throw new KeyNotFoundException();
    private static async Task Unaccepted(AppDbContext db, Guid id) => TariffRules.Require(!await db.LegalAcceptances.AnyAsync(x => x.DossierId == id), "Esta versión ya tiene una constancia de aceptación; emita otra versión para modificarla.");
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static object DocumentView(LegalDocument x) => new { x.Id, x.Kind, x.Revision, x.Title, x.Body, x.Sha256, x.ReviewReference, x.Actor, x.CreatedAt, draft = true };
    private static object DossierView(LegalDossier x) => new { x.Id, x.OrderId, x.Revision, x.TermsId, x.PrivacyId, snapshot = Json.Read<object>(x.SnapshotJson), x.Sha256, x.Reason, x.Actor, x.CreatedAt, draft = true };
    private static string Waybill(LegalDossier x)
    {
        var snapshot = JsonNode.Parse(x.SnapshotJson)!; var order = snapshot["order"]!; var sender = snapshot["sender"]!; var cargo = order["cargo"]!;
        string E(object? value) => WebUtility.HtmlEncode(value?.ToString() ?? "—");
        string Row(string label, object? value) => $"<tr><th>{E(label)}</th><td>{E(value)}</td></tr>";
        var rows = Row("Pedido", order["reference"]) + Row("Versión del expediente", x.Revision) + Row("Remitente", sender["name"]) + Row("Contacto remitente", sender["phone"]) + Row("Destinatario", order["recipientName"]) + Row("Contacto destinatario", order["recipientPhone"]) + Row("Origen", order["pickupAddress"]) + Row("Destino", order["deliveryAddress"]) + Row("Modalidad", order["mode"]) + Row("Contenido declarado", cargo["description"]) + Row("Peso kg", cargo["weightKg"]) + Row("Dimensiones cm (L × A × H)", $"{cargo["lengthCm"]} × {cargo["widthCm"]} × {cargo["heightCm"]}") + Row("Valor declarado USD", cargo["declaredValue"]) + Row("Total aceptado USD", order["acceptedTotal"]) + Row("Recolección desde UTC", order["pickupWindowStart"]) + Row("Recolección hasta UTC", order["pickupWindowEnd"]) + Row("Entrega desde UTC", order["deliveryWindowStart"]) + Row("Entrega hasta UTC", order["deliveryWindowEnd"]) + Row("ETA original UTC", order["originalEta"]) + Row("SHA-256 del expediente", x.Sha256);
        return $"<!doctype html><html lang=\"es\"><meta charset=\"utf-8\"><title>Carta de porte · borrador</title><style>body{{font:14px system-ui;max-width:900px;margin:32px auto;color:#111}}th,td{{padding:8px;text-align:left;vertical-align:top;border-bottom:1px solid #ccc}}pre{{white-space:pre-wrap;overflow-wrap:anywhere}}.notice{{border:2px solid;padding:16px}}@media print{{body{{margin:12mm}}h2{{break-after:avoid}}}}</style><body><h1>Carta de porte · Priority Delivery</h1><p class=\"notice\">{E(DraftNotice)}</p><table>{rows}</table><h2>Condiciones particulares y desglose</h2><pre>{E(snapshot["quote"]?.ToJsonString(Json.Options))}</pre><h2>Constancias de custodia a la emisión</h2><pre>{E(snapshot["receipts"]?.ToJsonString(Json.Options))}</pre><h2>{E(x.Terms.Title)} · v{x.Terms.Revision}</h2><pre>{E(x.Terms.Body)}</pre><h2>{E(x.Privacy.Title)} · v{x.Privacy.Revision}</h2><pre>{E(x.Privacy.Body)}</pre><p>Emitido {E(x.CreatedAt.ToString("O"))} · {E(x.Reason)}</p></body></html>";
    }
}
