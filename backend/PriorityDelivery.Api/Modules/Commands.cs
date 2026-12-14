using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Persistence;

namespace PriorityDelivery.Api.Modules;

public sealed class OperationsHub : Hub;

public sealed class Commands(AppDbContext db, IHttpContextAccessor accessor, IHubContext<OperationsHub> hub, ILogger<Commands> logger)
{
    public async Task<IResult> Run<T>(T request, Func<Task<object>> action)
    {
        ValidateRequest(request);
        var context = accessor.HttpContext!;
        var key = context.Request.Headers["Idempotency-Key"].ToString();
        TariffRules.Require(Guid.TryParse(key, out _), "Incluya un Idempotency-Key UUID por operación.");
        var actor = context.User.Identity!.Name!;
        var canonical = context.Request.Method + context.Request.Path + Json.Write(request);
        var sensitive = request is UserRequest or ISensitiveRequest;
        // Nunca guardar un SHA rápido que permitiría probar contraseñas fuera de línea.
        var passwordHasher = new PasswordHasher<string>();
        var hash = sensitive ? "sensitive:" + passwordHasher.HashPassword(actor, canonical)
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        await using var transaction = await db.Database.BeginTransactionAsync(context.RequestAborted);
        // Serializa decisiones operativas entre todas las instancias, no solo este proceso.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(71204701)", context.RequestAborted);
        var previous = await db.Idempotency.SingleOrDefaultAsync(x => x.Actor == actor && x.Key == key, context.RequestAborted);
        if (previous is not null)
        {
            var matches = sensitive
                ? previous.RequestHash.StartsWith("sensitive:", StringComparison.Ordinal) && passwordHasher.VerifyHashedPassword(actor, previous.RequestHash[10..], canonical) != PasswordVerificationResult.Failed
                : previous.RequestHash == hash;
            if (!matches) throw new Conflict("La clave de idempotencia ya se utilizó con otra solicitud.");
            return Results.Content(previous.ResponseJson, "application/json", statusCode: previous.StatusCode);
        }
        var result = await action();
        object? replayBody = null;
        if (result is EphemeralResult ephemeral) { result = ephemeral.Response; replayBody = ephemeral.ReplayBody; }
        var statusCode = result is Outcome outcome ? outcome.Status : 200;
        if (result is Outcome wrapped) result = wrapped.Body;
        await db.SaveChangesAsync(context.RequestAborted);
        var json = Json.Write(result);
        var replayJson = replayBody is null ? json : Json.Write(replayBody);
        // Las respuestas pueden contener Version; serializar después de SaveChanges (las vistas se construyen más abajo con ResultFactory).
        if (result is ResultFactory factory) { json = Json.Write(factory.Create()); replayJson = json; }
        db.Idempotency.Add(new IdempotencyRecord { Actor = actor, Key = key, RequestHash = hash, ResponseJson = replayJson, StatusCode = statusCode });
        await db.SaveChangesAsync(context.RequestAborted);
        await transaction.CommitAsync(context.RequestAborted);
        try { await hub.Clients.All.SendAsync("operations.changed", new { at = DateTimeOffset.UtcNow }, context.RequestAborted); }
        catch (Exception ex) { logger.LogWarning(ex, "No se pudo emitir la invalidación en tiempo real. Los clientes recargan al reconectar."); }
        return Results.Content(json, "application/json", statusCode: statusCode);
    }
    public sealed record Outcome(int Status, object Body);
    public static Outcome Reject(string message) => new(400, new { title = message, status = 400 });
    public static EphemeralResult Ephemeral(object response, object replayBody) => new(response, replayBody);
    public sealed record EphemeralResult(object Response, object ReplayBody);
    public static ResultFactory View(Func<object> create) => new(create);
    public sealed record ResultFactory([property: System.Text.Json.Serialization.JsonIgnore] Func<object> Create);
    public static void Version(Entity entity, long version) { if (entity.Version != version) throw new Conflict("Este registro cambió. Recargue antes de continuar."); }
    public static void Text(string? value, string field, int max = 1000) => TariffRules.Require(!string.IsNullOrWhiteSpace(value) && value.Length <= max, $"{field} es obligatorio (máximo {max} caracteres).");
    private static void ValidateRequest(object? value)
    {
        if (value is null) throw new RuleViolation("El cuerpo de la solicitud es obligatorio.");
        if (value is byte[] bytes) { TariffRules.Require(bytes.Length is > 0 and <= 2097152, "El archivo debe pesar entre 1 byte y 2 MiB."); return; }
        if (value is string text) { TariffRules.Require(text.Length <= 50000, "El texto excede el límite permitido."); return; }
        if (value is System.Collections.IDictionary dictionary)
        { foreach (var item in dictionary.Values) ValidateRequest(item); return; }
        if (value is System.Collections.IEnumerable items)
        { var count = 0; foreach (var item in items) { TariffRules.Require(++count <= 1000, "Demasiados elementos."); ValidateRequest(item); } return; }
        if (value.GetType().Namespace is not ("PriorityDelivery.Api.Domain" or "PriorityDelivery.Api.Modules")) return;
        var nullability = new System.Reflection.NullabilityInfoContext();
        foreach (var property in value.GetType().GetProperties())
        {
            var item = property.GetValue(value);
            if (item is null) TariffRules.Require(nullability.Create(property).ReadState != System.Reflection.NullabilityState.NotNull, $"Falta el campo {property.Name}.");
            else ValidateRequest(item);
        }
    }
}
