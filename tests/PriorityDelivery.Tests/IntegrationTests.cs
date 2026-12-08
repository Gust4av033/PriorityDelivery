using System.Net;
using System.Net.Http.Json;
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
        db.TariffVersions.Add(new TariffVersion { Name = "Test initial" }); await db.SaveChangesAsync();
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
    private static async Task<Guid> Customer(HttpClient c)
    { var r = await Send(c, "/customers", new CustomerRequest("Cliente " + Guid.NewGuid(), "+503 70000000", null, "Dirección de prueba", false, true, 0)); Ok(r); return Id(r.Body); }
    private static async Task<JsonObject> Order(HttpClient c, Guid customer, ServiceMode mode = ServiceMode.Standard, Cargo? cargo = null)
    { var r = await Send(c, "/orders", new OrderRequest(customer, "Receptor", "+503 71111111", "Origen", "Destino", 13.70, -89.20, 13.71, -89.21, mode, cargo ?? Cargo, 0)); Ok(r); return r.Body; }
    private static async Task<(JsonObject Order, JsonObject Quote)> Quote(HttpClient c, JsonObject o, DateTimeOffset start)
    {
        var tariffs = await c.GetFromJsonAsync<JsonArray>("/api/tariffs");
        var r = await Send(c, $"/orders/{Id(o)}/quotes", new QuoteRequest(Version(o), tariffs![0]!["id"]!.GetValue<Guid>(), new PriceInput(3, 2, 10, 0, false, false, start, 30))); Ok(r);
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
        var tariffs = await c.GetFromJsonAsync<JsonArray>("/api/tariffs"); var quote = await Send(c, $"/orders/{Id(r.Body)}/quotes", new QuoteRequest(1, tariffs![0]!["id"]!.GetValue<Guid>(), new(3, 2, 0, 0, false, false, DateTimeOffset.UtcNow.AddMinutes(10), 20)));
        Assert.Equal(HttpStatusCode.BadRequest, quote.Status);
    }
    [PostgresFact]
    public async Task Full_order_flow_preserves_price_windows_history_and_money()
    {
        using var c = await factory.Login(); await Coverage(c); var start = DateTimeOffset.UtcNow.AddMinutes(10); var courier = await Courier(c, start);
        var created = await Order(c, await Customer(c)); var (quoted, quote) = await Quote(c, created, start); var pending = await Pending(c, quoted);
        var confirmed = await Send(c, $"/orders/{Id(pending)}/confirm", new ConfirmRequest(Version(pending), Id(quote), courier, start.AddHours(6), false, false, true, "Aceptante de prueba")); Ok(confirmed);
        Assert.Equal(3.50m, confirmed.Body["acceptedTotal"]!.GetValue<decimal>()); var originalEta = confirmed.Body["originalEta"]!.ToJsonString(); var window = confirmed.Body["deliveryWindowEnd"]!.ToJsonString();
        Ok(await Send(c, "/tariffs", new TariffRequest("Revised " + Guid.NewGuid(), new TariffRules { HolidayFee = 9 })));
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
}
