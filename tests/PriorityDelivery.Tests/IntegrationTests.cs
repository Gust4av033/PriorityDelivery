using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Modules;
using PriorityDelivery.Api.Persistence;
using Xunit;

namespace PriorityDelivery.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute() { if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PRIORITY_TEST_DATABASE"))) Skip = "Requiere PostgreSQL + PostGIS real en PRIORITY_TEST_DATABASE."; }
}
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string? connection = Environment.GetEnvironmentVariable("PRIORITY_TEST_DATABASE");
    private readonly Dictionary<string, CookieContainer> sessions = new();
    public readonly string Password = "Testing-Only!" + Guid.NewGuid().ToString("N");
    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Testing").UseSetting("ConnectionStrings:Database", connection);
    public async Task InitializeAsync()
    {
        if (connection is null) return;
        var cs = new NpgsqlConnectionStringBuilder(connection);
        if (cs.Database != "priority_delivery_test") throw new InvalidOperationException("Solo se permite recrear priority_delivery_test.");
        using var scope = Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync(); await db.Database.MigrateAsync();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { "Admin", "Dispatcher", "Reader" }) Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        foreach (var role in new[] { "Admin", "Reader" })
        { var user = new IdentityUser { UserName = $"{role}@test.invalid", Email = $"{role}@test.invalid" }; Assert.True((await users.CreateAsync(user, Password)).Succeeded); Assert.True((await users.AddToRoleAsync(user, role)).Succeeded); }
        var initial = new TariffVersion { Name = "Test initial", CreatedBy = "system:test", Reason = "Fixture inicial de pruebas" };
        db.TariffVersions.Add(initial);
        db.TariffPublications.Add(new TariffPublication { TariffVersion = initial, PublishedBy = "system:test", EffectiveFrom = DateTimeOffset.UtcNow.AddMinutes(-1), Reason = "Publicación inicial de prueba" });
        await db.SaveChangesAsync();
    }
    async Task IAsyncLifetime.DisposeAsync() => await DisposeAsync();
    public async Task<HttpClient> Login(string role = "Admin")
    {
        var isNewSession = !sessions.TryGetValue(role, out var cookies);
        cookies ??= new CookieContainer();
        var client = CreateDefaultClient(new SessionCookies(cookies));
        await Csrf(client);
        if (isNewSession)
        {
            var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest($"{role}@test.invalid", Password), Json.Options);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            sessions.Add(role, cookies);
            await Csrf(client);
        }
        return client;
    }
    public static async Task Csrf(HttpClient client)
    { var token = await client.GetFromJsonAsync<JsonObject>("/api/auth/csrf"); client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!["token"]!.GetValue<string>()); }
    private sealed class SessionCookies(CookieContainer cookies) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            var header = cookies.GetCookieHeader(uri);
            if (header.Length > 0) request.Headers.TryAddWithoutValidation("Cookie", header);
            var response = await base.SendAsync(request, cancellationToken);
            if (response.Headers.TryGetValues("Set-Cookie", out var values))
                foreach (var value in values) cookies.SetCookies(uri, value);
            return response;
        }
    }
}
[CollectionDefinition("postgres", DisableParallelization = true)]
public class DatabaseCollection : ICollectionFixture<ApiFactory>;

[Collection("postgres")]
public partial class IntegrationTests(ApiFactory factory)
{
    private ApiFactory Factory => factory;
    private static readonly Cargo Cargo = new("Documentos de prueba", PackageSize.Small, 1, 20, 15, 2, 20, "Íntegro", null);
    private static async Task<(HttpStatusCode Status, JsonObject Body)> Send(HttpClient c, string path, object body, string? key = null, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, "/api" + path) { Content = JsonContent.Create(body, options: Json.Options) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        var response = await c.SendAsync(request); var text = await response.Content.ReadAsStringAsync(); return (response.StatusCode, string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text)!.AsObject());
    }
    private static Guid Id(JsonObject o) => o["id"]!.GetValue<Guid>();
    private static long Version(JsonObject o) => o["version"]!.GetValue<long>();
    private static void Ok((HttpStatusCode Status, JsonObject Body) r) => Assert.True(r.Status == HttpStatusCode.OK, $"{r.Status}: {r.Body}");
    private static string Totp(string secret)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var buffer = 0; var bits = 0; var key = new List<byte>();
        foreach (var character in secret)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(character); bits += 5;
            if (bits >= 8) { key.Add((byte)((buffer >> (bits - 8)) & 255)); bits -= 8; }
        }
        var counter = new byte[8]; BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var digest = HMACSHA1.HashData(key.ToArray(), counter); var offset = digest[^1] & 15;
        var value = BinaryPrimitives.ReadUInt32BigEndian(digest.AsSpan(offset, 4)) & 0x7fffffff;
        return (value % 1_000_000).ToString().PadLeft(6, '0');
    }
    private static async Task<Guid> Customer(HttpClient c)
    { var r = await Send(c, "/customers", new CustomerRequest("Cliente " + Guid.NewGuid(), "+503 70000000", null, "Dirección de prueba", false, true, 0)); Ok(r); return Id(r.Body); }
    private static async Task<JsonObject> Order(HttpClient c, Guid customer, ServiceMode mode = ServiceMode.Standard, Cargo? cargo = null)
    { var r = await Send(c, "/orders", new OrderRequest(customer, "Receptor", "+503 71111111", "Origen", "Destino", 13.70, -89.20, 13.71, -89.21, mode, cargo ?? Cargo, 0)); Ok(r); return r.Body; }
    private static async Task<(JsonObject Order, JsonObject Quote)> Quote(HttpClient c, JsonObject o, DateTimeOffset start)
    {
        var tariffs = await c.GetFromJsonAsync<JsonArray>("/api/tariffs");
        var active = tariffs!.Single(x => x!["isActive"]!.GetValue<bool>());
        var r = await Send(c, $"/orders/{Id(o)}/quotes", new QuoteRequest(Version(o), active!["id"]!.GetValue<Guid>(), new PriceInput(3, 2, 10, 0, false, false, start, 30))); Ok(r);
        return (r.Body["order"]!.AsObject(), r.Body["quote"]!.AsObject());
    }
    private static async Task<Guid> Courier(HttpClient c, DateTimeOffset start, int maxOrders = 1)
    {
        var r = await Send(c, "/couriers", new CourierRequest("Repartidor " + Guid.NewGuid(), "70000000", CourierStatus.Available, 5, maxOrders, "", 0)); Ok(r); var id = Id(r.Body);
        var vehicle = await NewVehicle(c);
        Ok(await Send(c, $"/couriers/{id}/vehicle", new VehicleAssignmentRequest(Version(r.Body), Id(vehicle))));
        Ok(await Send(c, "/availability", new SlotRequest(id, start.AddHours(-1), start.AddHours(12), false, "Turno de prueba"))); return id;
    }
    private static async Task Coverage(HttpClient c, CoverageLevel level = CoverageLevel.A)
    { Ok(await Send(c, "/coverage", new ZoneRequest("Zona de pruebas " + Guid.NewGuid(), level, [[-89.3, 13.6], [-89.1, 13.6], [-89.1, 13.8], [-89.3, 13.8], [-89.3, 13.6]], Enum.GetValues<ServiceMode>(), 0, 24, "", true, 0))); }
    private static async Task<JsonObject> Pending(HttpClient c, JsonObject o)
    { var r = await Send(c, $"/orders/{Id(o)}/transition", new TransitionRequest(Version(o), OrderStatus.PendingConfirmation, "Solicitud de confirmación")); Ok(r); return r.Body; }

    [PostgresFact]
    public async Task Authentication_roles_and_csrf_are_enforced()
    {
        using var anonymous = factory.CreateClient(new() { AllowAutoRedirect = false }); Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/orders")).StatusCode);
        using var c = await factory.Login("Reader"); Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(c, "/customers", new CustomerRequest("No", "123", null, "No", false, true, 0))).Status);
        using var admin = await factory.Login(); admin.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, "/customers", new CustomerRequest("No", "123", null, "No", false, true, 0))).Status);
    }
    [PostgresFact]
    public async Task Idempotency_and_stale_versions_are_rejected_without_duplicates()
    {
        using var c = await factory.Login(); var key = Guid.NewGuid().ToString(); var body = new CustomerRequest("Idempotent", "70000000", null, "Address", false, true, 0);
        var first = await Send(c, "/customers", body, key); var replay = await Send(c, "/customers", body, key); Ok(first); Ok(replay); Assert.Equal(first.Body.ToJsonString(), replay.Body.ToJsonString());
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, "/customers", body with { Name = "Other" }, key)).Status);
        var update = await Send(c, $"/customers/{Id(first.Body)}", body with { Name = "Updated", Version = 1 }, method: HttpMethod.Put); Ok(update); Assert.Equal(2, Version(update.Body));
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, $"/customers/{Id(first.Body)}", body with { Version = 1 }, method: HttpMethod.Put)).Status);
    }
    [PostgresFact]
    public async Task Real_PostGIS_rejects_outside_coverage()
    {
        using var c = await factory.Login(); var customer = await Customer(c); var r = await Send(c, "/orders", new OrderRequest(customer, "Recipient", "1234", "Origen", "Fuera", 13.70, -89.20, 40, -75, ServiceMode.Standard, Cargo, 0)); Ok(r);
        var tariffs = await c.GetFromJsonAsync<JsonArray>("/api/tariffs"); var active = tariffs!.Single(x => x!["isActive"]!.GetValue<bool>()); var quote = await Send(c, $"/orders/{Id(r.Body)}/quotes", new QuoteRequest(1, active!["id"]!.GetValue<Guid>(), new(3, 2, 0, 0, false, false, DateTimeOffset.UtcNow.AddMinutes(10), 20)));
        Assert.Equal(HttpStatusCode.BadRequest, quote.Status);
    }
    [PostgresFact]
    public async Task Full_order_flow_preserves_price_windows_history_and_money()
    {
        using var c = await factory.Login(); await Coverage(c); var start = DateTimeOffset.UtcNow.AddMinutes(10); var courier = await Courier(c, start);
        var created = await Order(c, await Customer(c)); var (quoted, quote) = await Quote(c, created, start); var pending = await Pending(c, quoted);
        var confirmed = await Send(c, $"/orders/{Id(pending)}/confirm", new ConfirmRequest(Version(pending), Id(quote), courier, start.AddHours(6), false, false, true, "Aceptante de prueba")); Ok(confirmed);
        Assert.Equal(3.50m, confirmed.Body["acceptedTotal"]!.GetValue<decimal>()); var originalEta = confirmed.Body["originalEta"]!.ToJsonString(); var window = confirmed.Body["deliveryWindowEnd"]!.ToJsonString();
        Ok(await Send(c, "/tariffs", new TariffRequest("Revised " + Guid.NewGuid(), new TariffRules { HolidayFee = 9 }, "Borrador de prueba sin publicar")));
        var eta = await Send(c, $"/orders/{Id(pending)}/eta", new EtaRequest(Version(confirmed.Body), start.AddHours(4), "Revaloración manual")); Ok(eta);
        Assert.Equal(originalEta, eta.Body["originalEta"]!.ToJsonString()); Assert.Equal(window, eta.Body["deliveryWindowEnd"]!.ToJsonString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(pending)}/transition", new TransitionRequest(Version(eta.Body), OrderStatus.Delivered, "No puede saltar estados"))).Status);
        var current = eta.Body;
        foreach (var state in new[] { OrderStatus.ToPickup, OrderStatus.AtPickup, OrderStatus.Collected, OrderStatus.InTransit, OrderStatus.AtDelivery, OrderStatus.Delivered })
        { await ReceiptBeforeTransition(c, current, state); var step = await Send(c, $"/orders/{Id(current)}/transition", new TransitionRequest(Version(current), state, "Constancia de prueba")); Ok(step); current = step.Body; }
        Ok(await Send(c, "/ledger", new LedgerRequest(Id(current), "Income", 3.50m, "Cobro de prueba", DateTimeOffset.UtcNow.AddMinutes(-1))));
        Ok(await Send(c, "/ledger", new LedgerRequest(Id(current), "Cost", 1.00m, "Combustible de prueba", DateTimeOffset.UtcNow.AddMinutes(-1))));
        var detail = await c.GetFromJsonAsync<JsonObject>($"/api/orders/{Id(current)}"); Assert.True(detail!["history"]!.AsArray().Count >= 10); Assert.Equal(3.50m, detail["order"]!["acceptedTotal"]!.GetValue<decimal>());
        var dashboard = await c.GetFromJsonAsync<JsonObject>("/api/dashboard"); Assert.True(dashboard!["income"]!.GetValue<decimal>() >= 3.50m);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/reports/orders.csv")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/openapi/v1.json")).StatusCode);
    }
    [PostgresFact]
    public async Task Concurrent_confirmations_cannot_double_book_courier()
    {
        using var c = await factory.Login(); await Coverage(c); var start = DateTimeOffset.UtcNow.AddMinutes(10); var courier = await Courier(c, start); var customer = await Customer(c);
        var (o1, q1) = await Quote(c, await Order(c, customer, ServiceMode.Urgent), start); o1 = await Pending(c, o1);
        var (o2, q2) = await Quote(c, await Order(c, customer, ServiceMode.Emergency), start); o2 = await Pending(c, o2);
        var results = await Task.WhenAll(Send(c, $"/orders/{Id(o1)}/confirm", new ConfirmRequest(Version(o1), Id(q1), courier, start.AddHours(2), true, true, true, "A")), Send(c, $"/orders/{Id(o2)}/confirm", new ConfirmRequest(Version(o2), Id(q2), courier, start.AddHours(2), true, true, true, "B")));
        Assert.Single(results, r => r.Status == HttpStatusCode.OK); Assert.Single(results, r => r.Status == HttpStatusCode.BadRequest);
    }
    [PostgresFact]
    public async Task Emergency_and_time_blocks_require_explicit_checks()
    {
        using var c = await factory.Login(); await Coverage(c); var start = DateTimeOffset.UtcNow.AddMinutes(10); var courier = await Courier(c, start);
        var (o, q) = await Quote(c, await Order(c, await Customer(c), ServiceMode.Emergency), start); o = await Pending(c, o);
        var request = new ConfirmRequest(Version(o), Id(q), courier, start.AddHours(2), false, true, true, "A");
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(o)}/confirm", request)).Status);
        Ok(await Send(c, "/availability", new SlotRequest(courier, start, start.AddMinutes(30), true, "Descanso")));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(o)}/confirm", request with { AvailabilityConfirmed = true })).Status);
    }
    [PostgresFact]
    public async Task Audit_and_contract_records_are_append_only()
    {
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE \"TariffVersions\" SET \"Name\" = 'tamper'"));
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE \"TariffPublications\" SET \"Reason\" = 'tamper'"));
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM \"Audit\""));
    }
    [PostgresFact]
    public async Task Shared_routes_enforce_accumulated_value_and_exclusivity()
    {
        using var c = await factory.Login(); await Coverage(c); var start = DateTimeOffset.UtcNow.AddMinutes(10); var courier = await Courier(c, start, 2); var customer = await Customer(c);
        var (o1, q1) = await Quote(c, await Order(c, customer, cargo: Cargo with { DeclaredValue = 80 }), start); o1 = await Pending(c, o1);
        Ok(await Send(c, $"/orders/{Id(o1)}/confirm", new ConfirmRequest(Version(o1), Id(q1), courier, start.AddHours(6), true, true, true, "A")));
        var (o2, q2) = await Quote(c, await Order(c, customer, cargo: Cargo with { DeclaredValue = 80 }), start); o2 = await Pending(c, o2);
        var overValue = await Send(c, $"/orders/{Id(o2)}/confirm", new ConfirmRequest(Version(o2), Id(q2), courier, start.AddHours(6), true, true, true, "B"));
        Assert.Equal(HttpStatusCode.BadRequest, overValue.Status); Assert.Contains("acumulada", overValue.Body["title"]!.GetValue<string>());
        var (o3, q3) = await Quote(c, await Order(c, customer, ServiceMode.Urgent), start); o3 = await Pending(c, o3);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(o3)}/confirm", new ConfirmRequest(Version(o3), Id(q3), courier, start.AddHours(2), true, true, true, "C"))).Status);
    }
    [PostgresFact]
    public async Task Custody_incidents_cannot_bypass_return_and_terminal_states()
    {
        using var c = await factory.Login(); await Coverage(c); var start = DateTimeOffset.UtcNow.AddMinutes(10); var courier = await Courier(c, start);
        var (o, q) = await Quote(c, await Order(c, await Customer(c), ServiceMode.Urgent), start); o = await Pending(c, o);
        var result = await Send(c, $"/orders/{Id(o)}/confirm", new ConfirmRequest(Version(o), Id(q), courier, start.AddHours(2), true, true, true, "A")); Ok(result); o = result.Body;
        foreach (var status in new[] { OrderStatus.ToPickup, OrderStatus.AtPickup, OrderStatus.Collected, OrderStatus.Incident })
        { await ReceiptBeforeTransition(c, o, status); result = await Send(c, $"/orders/{Id(o)}/transition", new TransitionRequest(Version(o), status, "Prueba de custodia")); Ok(result); o = result.Body; }
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(o)}/transition", new TransitionRequest(Version(o), OrderStatus.Cancelled, "No puede cancelar con custodia"))).Status);
        foreach (var status in new[] { OrderStatus.Returning, OrderStatus.Returned })
        { await ReceiptBeforeTransition(c, o, status); result = await Send(c, $"/orders/{Id(o)}/transition", new TransitionRequest(Version(o), status, "Constancia de devolución")); Ok(result); o = result.Body; }
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/orders/{Id(o)}/transition", new TransitionRequest(Version(o), OrderStatus.InTransit, "No puede reabrir"))).Status);
    }
    [PostgresFact]
    public async Task Null_required_fields_fail_validation_without_server_error()
    {
        using var c = await factory.Login();
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, "/customers", new { name = (string?)null, phone = "123", address = "test", active = true, business = false, version = 0 })).Status);
    }
    [PostgresFact]
    public async Task User_creation_is_idempotent_without_storing_a_fast_password_verifier()
    {
        using var c = await factory.Login(); var key = Guid.NewGuid().ToString();
        var body = new UserRequest($"operator-{Guid.NewGuid():N}@test.invalid", "Development-Only!9a", "Dispatcher");
        var first = await Send(c, "/users", body, key); Ok(first);
        var replay = await Send(c, "/users", body, key); Ok(replay); Assert.Equal(first.Body.ToJsonString(), replay.Body.ToJsonString());
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, "/users", body with { Password = "Different-Password!9a" }, key)).Status);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var record = await db.Idempotency.SingleAsync(x => x.Key == key);
        Assert.StartsWith("sensitive:", record.RequestHash); Assert.DoesNotContain(body.Password, record.ResponseJson);
    }
    [PostgresFact]
    public async Task User_access_can_be_revoked_reactivated_and_cannot_remove_last_admin()
    {
        using var admin = await factory.Login();
        var email = $"access-{Guid.NewGuid():N}@test.invalid";
        var password = "Development-Only!9a";
        var created = await Send(admin, "/users", new UserRequest(email, password, "Dispatcher")); Ok(created);
        var id = created.Body["id"]!.GetValue<string>();
        var page = await admin.GetFromJsonAsync<JsonObject>($"/api/users?q={Uri.EscapeDataString(email)}");
        var listed = page!["items"]!.AsArray().Single()!.AsObject();
        Assert.Equal("Dispatcher", listed["role"]!.GetValue<string>());
        Assert.True(listed["active"]!.GetValue<bool>());
        using var existingSession = factory.CreateClient(); await ApiFactory.Csrf(existingSession);
        Assert.Equal(HttpStatusCode.OK, (await existingSession.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), Json.Options)).StatusCode);
        await ApiFactory.Csrf(existingSession);

        var self = await admin.GetFromJsonAsync<JsonObject>("/api/auth/me");
        var ownPage = await admin.GetFromJsonAsync<JsonObject>($"/api/users?q={Uri.EscapeDataString("Admin@test.invalid")}");
        var own = ownPage!["items"]!.AsArray().Single()!.AsObject();
        var selfChange = await Send(admin, $"/users/{self!["id"]!.GetValue<string>()}/access", new UserAccessRequest(own["concurrencyStamp"]!.GetValue<string>(), "Reader", true), method: HttpMethod.Put);
        Assert.Equal(HttpStatusCode.BadRequest, selfChange.Status);

        var deactivated = await Send(admin, $"/users/{id}/access", new UserAccessRequest(listed["concurrencyStamp"]!.GetValue<string>(), "Reader", false), method: HttpMethod.Put); Ok(deactivated);
        Assert.False(deactivated.Body["active"]!.GetValue<bool>());
        using var login = factory.CreateClient(); await ApiFactory.Csrf(login);
        var denied = await login.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), Json.Options);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await existingSession.GetAsync("/api/auth/me")).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, $"/users/{id}/access", new UserAccessRequest(listed["concurrencyStamp"]!.GetValue<string>(), "Reader", true), method: HttpMethod.Put)).Status);
        var reactivated = await Send(admin, $"/users/{id}/access", new UserAccessRequest(deactivated.Body["concurrencyStamp"]!.GetValue<string>(), "Reader", true), method: HttpMethod.Put); Ok(reactivated);
        using var userSession = factory.CreateClient(); await ApiFactory.Csrf(userSession);
        var accepted = await userSession.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), Json.Options);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await ApiFactory.Csrf(userSession);
        Assert.Equal(HttpStatusCode.Forbidden, (await userSession.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await userSession.PostAsJsonAsync("/api/customers", new { }, Json.Options)).StatusCode);

        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Audit.AnyAsync(x => x.EntityType == "User" && x.EntityId == Guid.Parse(id) && x.Action == "AccessChanged"));
    }
    [PostgresFact]
    public async Task Authenticated_password_change_rejects_the_old_secret_and_uses_a_slow_verifier()
    {
        using var admin = await factory.Login();
        var email = $"password-{Guid.NewGuid():N}@test.invalid";
        const string original = "Development-Only!9a";
        const string replacement = "Changed-Only!8b";
        Ok(await Send(admin, "/users", new UserRequest(email, original, "Reader")));
        using var account = factory.CreateClient(); await ApiFactory.Csrf(account);
        Assert.Equal(HttpStatusCode.OK, (await account.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, original), Json.Options)).StatusCode);
        await ApiFactory.Csrf(account);
        var key = Guid.NewGuid().ToString();
        Ok(await Send(account, "/auth/password", new PasswordChangeRequest(original, replacement), key));
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var record = await db.Idempotency.SingleAsync(x => x.Key == key);
        Assert.StartsWith("sensitive:", record.RequestHash);
        Assert.DoesNotContain(original, record.ResponseJson);
        Assert.DoesNotContain(replacement, record.ResponseJson);

        using var oldLogin = factory.CreateClient(); await ApiFactory.Csrf(oldLogin);
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldLogin.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, original), Json.Options)).StatusCode);
        using var newLogin = factory.CreateClient(); await ApiFactory.Csrf(newLogin);
        Assert.Equal(HttpStatusCode.OK, (await newLogin.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, replacement), Json.Options)).StatusCode);
    }
    [PostgresFact]
    public async Task Customer_and_courier_catalogs_offer_searchable_pages_and_keep_legacy_lists()
    {
        using var c = await factory.Login();
        var prefix = $"Catalog-{Guid.NewGuid():N}";
        for (var i = 0; i < 51; i++)
        {
            Ok(await Send(c, "/customers", new CustomerRequest($"{prefix}-{i:D2}", "70000000", null, "Dirección de prueba", false, true, 0)));
            Ok(await Send(c, "/couriers", new CourierRequest($"{prefix}-R{i:D2}", "70000001", CourierStatus.OffDuty, 5, 1, "Prueba", 0)));
        }
        var customerOne = await c.GetFromJsonAsync<JsonObject>($"/api/customers?page=1&q={Uri.EscapeDataString(prefix)}");
        var customerTwo = await c.GetFromJsonAsync<JsonObject>($"/api/customers?page=2&q={Uri.EscapeDataString(prefix)}");
        Assert.Equal(51, customerOne!["total"]!.GetValue<int>());
        Assert.Equal(50, customerOne["items"]!.AsArray().Count);
        Assert.Single(customerTwo!["items"]!.AsArray());
        Assert.Equal(51, (await c.GetFromJsonAsync<JsonArray>($"/api/customers?q={Uri.EscapeDataString(prefix)}"))!.Count);

        var courierOne = await c.GetFromJsonAsync<JsonObject>($"/api/couriers?page=1&q={Uri.EscapeDataString(prefix)}");
        var courierTwo = await c.GetFromJsonAsync<JsonObject>($"/api/couriers?page=2&q={Uri.EscapeDataString(prefix)}");
        Assert.Equal(51, courierOne!["total"]!.GetValue<int>());
        Assert.Equal(50, courierOne["items"]!.AsArray().Count);
        Assert.Single(courierTwo!["items"]!.AsArray());
        Assert.Equal(51, (await c.GetFromJsonAsync<JsonArray>($"/api/couriers?q={Uri.EscapeDataString(prefix)}"))!.Count);
    }
    [PostgresFact]
    public async Task Authenticator_setup_is_redacted_and_login_requires_a_valid_one_time_code()
    {
        using var admin = await factory.Login();
        var email = $"totp-{Guid.NewGuid():N}@test.invalid";
        const string password = "Development-Only!9a";
        var created = await Send(admin, "/users", new UserRequest(email, password, "Reader")); Ok(created);
        using var account = factory.CreateClient(); await ApiFactory.Csrf(account);
        Assert.Equal(HttpStatusCode.OK, (await account.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), Json.Options)).StatusCode);
        await ApiFactory.Csrf(account);

        var setupKey = Guid.NewGuid().ToString();
        var setup = await Send(account, "/auth/2fa/setup", new AuthenticatorSetupRequest(), setupKey); Ok(setup);
        var sharedKey = setup.Body["sharedKey"]!.GetValue<string>();
        Assert.Contains("otpauth://totp/", setup.Body["authenticatorUri"]!.GetValue<string>());
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = await users.FindByEmailAsync(email); Assert.NotNull(user);
        var code = Totp(sharedKey);
        Ok(await Send(account, "/auth/2fa/enable", new AuthenticatorEnableRequest(code)));
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var savedSetup = await db.Idempotency.SingleAsync(x => x.Key == setupKey);
        Assert.DoesNotContain(sharedKey, savedSetup.ResponseJson);
        Assert.Contains("setupKeyIssued", savedSetup.ResponseJson);

        using var challenge = factory.CreateClient(); await ApiFactory.Csrf(challenge);
        var firstFactor = await challenge.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), Json.Options);
        Assert.Equal(HttpStatusCode.OK, firstFactor.StatusCode);
        Assert.True((await firstFactor.Content.ReadFromJsonAsync<JsonObject>(Json.Options))!["twoFactorRequired"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Unauthorized, (await challenge.GetAsync("/api/auth/me")).StatusCode);
        await ApiFactory.Csrf(challenge);
        user = await users.FindByEmailAsync(email); Assert.NotNull(user);
        code = Totp(sharedKey);
        Assert.Equal(HttpStatusCode.OK, (await challenge.PostAsJsonAsync("/api/auth/login/twofactor", new TwoFactorLoginRequest(code), Json.Options)).StatusCode);
        await ApiFactory.Csrf(challenge);
        var identity = await challenge.GetFromJsonAsync<JsonObject>("/api/auth/me");
        Assert.True(identity!["twoFactorEnabled"]!.GetValue<bool>());

        user = await users.FindByEmailAsync(email); Assert.NotNull(user);
        code = Totp(sharedKey);
        Ok(await Send(challenge, "/auth/2fa/disable", new AuthenticatorDisableRequest(password, code)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await challenge.GetAsync("/api/auth/me")).StatusCode);
        using var normalLogin = factory.CreateClient(); await ApiFactory.Csrf(normalLogin);
        Assert.Equal(HttpStatusCode.OK, (await normalLogin.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), Json.Options)).StatusCode);
        await ApiFactory.Csrf(normalLogin);
        var disabled = await normalLogin.GetFromJsonAsync<JsonObject>("/api/auth/me");
        Assert.False(disabled!["twoFactorEnabled"]!.GetValue<bool>());
    }
    [PostgresFact]
    public async Task Tariff_versions_are_published_explicitly_and_history_remains_fixed()
    {
        using var c = await Factory.Login();
        using var reader = await Factory.Login("Reader");
        await Coverage(c);
        var start = DateTimeOffset.UtcNow.AddMinutes(10);
        var customer = await Customer(c);
        var courier = await Courier(c, start);

        var initial = (await c.GetFromJsonAsync<JsonArray>("/api/tariffs"))!
            .Single(t => t!["isActive"]!.GetValue<bool>())!.AsObject();
        Assert.Equal("Active", initial["status"]!.GetValue<string>());
        Assert.Equal("system:test", initial["createdBy"]!.GetValue<string>());
        Assert.NotNull(initial["publication"]);
        var initialId = Id(initial);

        var draftResponse = await Send(c, "/tariffs", new TariffRequest(
            "Tarifa con impuesto de prueba " + Guid.NewGuid(),
            new TariffRules { IncludedKm = 5, TaxRate = .13m },
            "Propuesta de prueba pendiente de publicación"));
        Ok(draftResponse);
        var draft = draftResponse.Body;
        var draftId = Id(draft);
        Assert.Equal("Draft", draft["status"]!.GetValue<string>());
        Assert.False(draft["isActive"]!.GetValue<bool>());
        Assert.Equal("Admin@test.invalid", draft["createdBy"]!.GetValue<string>());
        Assert.Equal("Propuesta de prueba pendiente de publicación", draft["reason"]!.GetValue<string>());
        Assert.Null(draft["publication"]);

        var afterDraft = await c.GetFromJsonAsync<JsonArray>("/api/tariffs");
        Assert.Equal(initialId, afterDraft!.Single(t => t!["isActive"]!.GetValue<bool>())!["id"]!.GetValue<Guid>());
        Assert.Equal("Draft", afterDraft!.Single(t => t!["id"]!.GetValue<Guid>() == draftId)!["status"]!.GetValue<string>());

        var order = await Order(c, customer);
        var draftQuote = await Send(c, $"/orders/{Id(order)}/quotes", new QuoteRequest(
            Version(order), draftId, new PriceInput(3, 2, 10, 0, false, false, start, 30)));
        Assert.Equal(HttpStatusCode.BadRequest, draftQuote.Status);
        Assert.Contains("vigente", draftQuote.Body["title"]!.GetValue<string>());

        var (quotedOrder, oldQuote) = await Quote(c, order, start);
        Assert.Equal(3.50m, oldQuote["total"]!.GetValue<decimal>());
        var oldDelivery = oldQuote["price"]!["lines"]!.AsArray()
            .Single(x => x!["code"]!.GetValue<string>() == "delivery")!;
        Assert.NotNull(oldDelivery["concept"]);
        Assert.NotNull(oldDelivery["quantity"]);
        Assert.Equal("km", oldDelivery["unit"]!.GetValue<string>());
        Assert.NotNull(oldDelivery["rate"]);
        Assert.NotNull(oldDelivery["calculation"]);
        Assert.Equal(3.50m, oldQuote["price"]!["subtotal"]!.GetValue<decimal>());
        Assert.Equal("DRAFT", oldQuote["conditions"]!["legalStatus"]!.GetValue<string>());
        Assert.Equal("manual-operator", oldQuote["conditions"]!["navigationSource"]!.GetValue<string>());
        Assert.NotNull(oldQuote["conditions"]!["tariff"]);

        var pending = await Pending(c, quotedOrder);
        var confirmed = await Send(c, $"/orders/{Id(pending)}/confirm", new ConfirmRequest(
            Version(pending), Id(oldQuote), courier, start.AddHours(6), false, false, true, "Aceptante de prueba"));
        Ok(confirmed);
        Assert.Equal(3.50m, confirmed.Body["acceptedTotal"]!.GetValue<decimal>());

        var publishRequest = new TariffPublishRequest(
            DateTimeOffset.UtcNow.AddSeconds(-1), "Publicación aprobada para prueba", "REV-TEST", "APR-TEST");
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(reader, $"/tariffs/{draftId}/publish", publishRequest)).Status);
        var published = await Send(c, $"/tariffs/{draftId}/publish", publishRequest);
        Ok(published);
        Assert.Equal("Active", published.Body["status"]!.GetValue<string>());
        Assert.True(published.Body["isActive"]!.GetValue<bool>());
        Assert.Equal("Admin@test.invalid", published.Body["publication"]!["publishedBy"]!.GetValue<string>());
        Assert.Equal("Publicación aprobada para prueba", published.Body["publication"]!["reason"]!.GetValue<string>());
        Assert.Equal("REV-TEST", published.Body["publication"]!["reviewReference"]!.GetValue<string>());
        Assert.Equal("APR-TEST", published.Body["publication"]!["approvalReference"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/tariffs/{draftId}/publish", publishRequest with { Reason = "Repetida" })).Status);

        var latest = await c.GetFromJsonAsync<JsonArray>("/api/tariffs");
        Assert.Equal(draftId, latest!.Single(t => t!["isActive"]!.GetValue<bool>())!["id"]!.GetValue<Guid>());
        Assert.Equal("Superseded", latest!.Single(t => t!["id"]!.GetValue<Guid>() == initialId)!["status"]!.GetValue<string>());

        var newOrder = await Order(c, customer);
        var (_, newQuote) = await Quote(c, newOrder, start);
        Assert.Equal(3.96m, newQuote["total"]!.GetValue<decimal>());
        Assert.Equal(.46m, newQuote["price"]!["tax"]!.GetValue<decimal>());
        Assert.Equal(.13m, newQuote["price"]!["taxRate"]!.GetValue<decimal>());
        Assert.Equal(5m, newQuote["conditions"]!["rules"]!["includedKm"]!.GetValue<decimal>());
        Assert.Equal(.13m, newQuote["conditions"]!["rules"]!["taxRate"]!.GetValue<decimal>());

        var oldDetail = await c.GetFromJsonAsync<JsonObject>($"/api/orders/{Id(pending)}");
        Assert.Equal(3.50m, oldDetail!["order"]!["acceptedTotal"]!.GetValue<decimal>());
        var keptQuote = oldDetail["quotes"]!.AsArray().Single(q => q!["id"]!.GetValue<Guid>() == Id(oldQuote))!;
        Assert.Equal(3.50m, keptQuote["total"]!.GetValue<decimal>());
        Assert.Equal(3m, keptQuote["conditions"]!["rules"]!["includedKm"]!.GetValue<decimal>());
        var snapshot = JsonNode.Parse(oldDetail["order"]!["conditionsSnapshot"]!.GetValue<string>())!.AsObject();
        Assert.Equal(3m, snapshot["rules"]!["includedKm"]!.GetValue<decimal>());

        var future = await Send(c, "/tariffs", new TariffRequest(
            "Tarifa programada " + Guid.NewGuid(), new TariffRules { TaxRate = .10m }, "Vigencia futura de prueba"));
        Ok(future);
        var scheduled = await Send(c, $"/tariffs/{Id(future.Body)}/publish", new TariffPublishRequest(
            DateTimeOffset.UtcNow.AddDays(2), "Programada para prueba"));
        Ok(scheduled);
        Assert.Equal("Scheduled", scheduled.Body["status"]!.GetValue<string>());
        Assert.False(scheduled.Body["isActive"]!.GetValue<bool>());
        var stillActive = await c.GetFromJsonAsync<JsonArray>("/api/tariffs");
        Assert.Equal(draftId, stillActive!.Single(t => t!["isActive"]!.GetValue<bool>())!["id"]!.GetValue<Guid>());
    }
}
