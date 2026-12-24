using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using PriorityDelivery.Api.Domain;
using PriorityDelivery.Api.Modules;
using PriorityDelivery.Api.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 3 * 1024 * 1024);
builder.Services.AddHttpContextAccessor();
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Database") ?? throw new InvalidOperationException("Configure ConnectionStrings__Database."), pg => pg.UseNetTopologySuite()));
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 12; options.User.RequireUniqueEmail = true;
    options.Lockout.MaxFailedAccessAttempts = 5; options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
}).AddEntityFrameworkStores<AppDbContext>().AddDefaultTokenProviders();
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "priority.session"; options.Cookie.HttpOnly = true; options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing") ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(8); options.SlidingExpiration = false;
    options.Events = new CookieAuthenticationEvents
    {
        OnValidatePrincipal = SecurityStampValidator.ValidatePrincipalAsync,
        OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; },
        OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; }
    };
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Read", p => p.RequireRole("Admin", "Dispatcher", "Reader"));
    options.AddPolicy("Operate", p => p.RequireRole("Admin", "Dispatcher"));
    options.AddPolicy("Admin", p => p.RequireRole("Admin"));
});
builder.Services.AddAntiforgery(o => { o.HeaderName = "X-CSRF-TOKEN"; o.Cookie.Name = "priority.csrf"; o.Cookie.SameSite = SameSiteMode.Strict; o.Cookie.HttpOnly = true; });
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("telemetry", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 300, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("legal-capability", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    var loginLimit = builder.Environment.IsEnvironment("Testing") ? 100 : 10;
    o.AddPolicy("login", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = loginLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddSignalR(); builder.Services.AddScoped<Commands>(); builder.Services.AddOpenApi(); builder.Services.AddProblemDetails();
builder.Services.AddScoped<IPrivateEvidenceStore, DatabaseEvidenceStore>();
builder.Services.AddScoped<TrackingProcessor>();
if (!builder.Environment.IsEnvironment("Testing")) builder.Services.AddHostedService<TrackingWatchdog>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath)).SetApplicationName("PriorityDelivery");
var app = builder.Build();

if (args.Contains("--migrate") || args.Contains("--bootstrap"))
{
    using var scope = app.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (args.Contains("--migrate")) await db.Database.MigrateAsync();
    if (args.Contains("--bootstrap"))
    {
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { "Admin", "Dispatcher", "Reader" }) if (!await roles.RoleExistsAsync(role)) Ensure(await roles.CreateAsync(new IdentityRole(role)));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var email = builder.Configuration["Bootstrap:Email"] ?? throw new InvalidOperationException("Configure Bootstrap__Email.");
        var password = builder.Configuration["Bootstrap:Password"] ?? throw new InvalidOperationException("Configure Bootstrap__Password.");
        if (await users.FindByEmailAsync(email) is null)
        {
            var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true }; Ensure(await users.CreateAsync(user, password)); Ensure(await users.AddToRoleAsync(user, "Admin"));
        }
        if (!await db.TariffVersions.AnyAsync())
        {
            var initial = new TariffVersion
            {
                Name = "Tarifa inicial · límites provisionales",
                CreatedBy = "system:bootstrap",
                Reason = "Versión inicial provisional; precios y condiciones pendientes de validación comercial y tributaria."
            };
            db.TariffVersions.Add(initial);
            db.TariffPublications.Add(new TariffPublication
            {
                TariffVersion = initial,
                PublishedBy = "system:bootstrap",
                EffectiveFrom = DateTimeOffset.UtcNow,
                Reason = "Publicación técnica inicial de arranque; no representa aprobación comercial ni legal."
            });
            await db.SaveChangesAsync();
        }
    }
    return;
}

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "same-origin";
    context.Response.Headers["Cache-Control"] = "no-store";
    try { await next(); }
    catch (Exception ex) when (ex is RuleViolation or Conflict or KeyNotFoundException or DbUpdateConcurrencyException or AntiforgeryValidationException or BadHttpRequestException)
    {
        var status = ex switch { Conflict or DbUpdateConcurrencyException => 409, KeyNotFoundException => 404, AntiforgeryValidationException => 400, _ => 400 };
        await Results.Problem(statusCode: status, title: status == 404 ? "Registro no encontrado." : ex is AntiforgeryValidationException ? "La sesión de seguridad cambió. Recargue la página." : ex.Message).ExecuteAsync(context);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Error de operación {TraceId}", context.TraceIdentifier);
        await Results.Problem(statusCode: 500, title: "No se pudo completar la operación.", extensions: new Dictionary<string, object?> { ["traceId"] = context.TraceIdentifier }).ExecuteAsync(context);
    }
});
app.UseRateLimiter(); app.UseAuthentication(); app.UseAuthorization();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api") && context.Request.Method is not ("GET" or "HEAD" or "OPTIONS"))
        await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context);
    await next();
});
app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
app.MapGet("/health/ready", async (AppDbContext db) => await db.Database.CanConnectAsync() ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503));
app.MapGet("/api/auth/csrf", (HttpContext ctx, IAntiforgery csrf) => new { token = csrf.GetAndStoreTokens(ctx).RequestToken });
app.MapPost("/api/auth/login", async (LoginRequest r, SignInManager<IdentityUser> signIn) =>
{
    if (string.IsNullOrWhiteSpace(r.Email) || r.Email.Length > 254 || string.IsNullOrEmpty(r.Password) || r.Password.Length > 1024) return Results.Unauthorized();
    var result = await signIn.PasswordSignInAsync(r.Email.Trim(), r.Password, false, true);
    if (result.RequiresTwoFactor) return Results.Ok(new { twoFactorRequired = true });
    return result.Succeeded ? Results.Ok(new { signedIn = true }) : Results.Unauthorized();
}).RequireRateLimiting("login");
app.MapPost("/api/auth/login/twofactor", async (TwoFactorLoginRequest r, SignInManager<IdentityUser> signIn) =>
{
    if (r.Code.Length != 6 || !r.Code.All(char.IsAsciiDigit)) return Results.Unauthorized();
    var result = await signIn.TwoFactorAuthenticatorSignInAsync(r.Code, false, false);
    return result.Succeeded ? Results.Ok(new { signedIn = true }) : Results.Unauthorized();
}).RequireRateLimiting("login");
app.MapPost("/api/auth/logout", async (SignInManager<IdentityUser> signIn) => { await signIn.SignOutAsync(); return Results.NoContent(); }).RequireAuthorization();
app.MapGet("/api/auth/me", async (HttpContext ctx, UserManager<IdentityUser> users) =>
{
    var user = await users.GetUserAsync(ctx.User) ?? throw new KeyNotFoundException();
    return new { id = user.Id, email = ctx.User.Identity!.Name, roles = ctx.User.FindAll(System.Security.Claims.ClaimTypes.Role).Select(x => x.Value), twoFactorEnabled = user.TwoFactorEnabled };
}).RequireAuthorization("Read");
app.MapPost("/api/auth/password", (PasswordChangeRequest r, HttpContext ctx, UserManager<IdentityUser> users, Commands cmd) => cmd.Run(r, async () =>
{
    TariffRules.Require(r.CurrentPassword.Length <= 1024 && r.NewPassword.Length is >= 12 and <= 1024, "La contraseña debe tener entre 12 y 1024 caracteres.");
    var user = await users.GetUserAsync(ctx.User) ?? throw new KeyNotFoundException();
    Ensure(await users.ChangePasswordAsync(user, r.CurrentPassword, r.NewPassword));
    return new { changed = true, reauthenticate = true };
})).RequireAuthorization("Read");
var api = app.MapGroup("/api").RequireAuthorization("Read");
api.MapCatalog(); api.MapOrders(); api.MapReporting(); api.MapCustody(); api.MapVehicles(); api.MapIncidents(); api.MapProfitability();
api.MapLegal(app);
api.MapTracking(app);
api.MapRoutes();
api.MapCustomerDirectory(); api.MapSchedules();
api.MapPost("/auth/2fa/setup", (AuthenticatorSetupRequest r, HttpContext ctx, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
{
    var user = await users.GetUserAsync(ctx.User) ?? throw new KeyNotFoundException();
    TariffRules.Require(!user.TwoFactorEnabled, "Desactiva el autenticador actual antes de configurar otro.");
    Ensure(await users.ResetAuthenticatorKeyAsync(user));
    await signIn.RefreshSignInAsync(user);
    var key = await users.GetAuthenticatorKeyAsync(user) ?? throw new InvalidOperationException("No se pudo crear la clave de autenticación.");
    const string issuer = "Priority Delivery";
    var escapedIssuer = Uri.EscapeDataString(issuer);
    var escapedAccount = Uri.EscapeDataString(user.Email ?? user.UserName ?? user.Id);
    var authenticatorUri = $"otpauth://totp/{escapedIssuer}:{escapedAccount}?secret={key}&issuer={escapedIssuer}&digits=6&period=30";
    db.Audit.Add(new AuditEntry { Actor = ctx.User.Identity!.Name!, EntityType = "User", EntityId = Guid.Parse(user.Id), Action = "TwoFactorSetupStarted", ChangesJson = Json.Write(new { Enabled = false }) });
    return Commands.Ephemeral(new { sharedKey = key, authenticatorUri }, new { setupKeyIssued = true });
})).RequireAuthorization("Read");
api.MapPost("/auth/2fa/enable", (AuthenticatorEnableRequest r, HttpContext ctx, UserManager<IdentityUser> users, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
{
    var user = await users.GetUserAsync(ctx.User) ?? throw new KeyNotFoundException();
    TariffRules.Require(!user.TwoFactorEnabled, "El autenticador ya está activado.");
    var code = AuthenticatorCode(r.Code);
    TariffRules.Require(await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code), "El código no es válido o ya venció.");
    Ensure(await users.SetTwoFactorEnabledAsync(user, true));
    Ensure(await users.UpdateSecurityStampAsync(user));
    db.Audit.Add(new AuditEntry { Actor = ctx.User.Identity!.Name!, EntityType = "User", EntityId = Guid.Parse(user.Id), Action = "TwoFactorEnabled", ChangesJson = Json.Write(new { Enabled = true }) });
    return new { twoFactorEnabled = true, reauthenticate = true };
})).RequireAuthorization("Read");
api.MapPost("/auth/2fa/disable", (AuthenticatorDisableRequest r, HttpContext ctx, UserManager<IdentityUser> users, AppDbContext db, Commands cmd) => cmd.Run(r, async () =>
{
    TariffRules.Require(r.CurrentPassword.Length <= 1024, "Contraseña inválida.");
    var user = await users.GetUserAsync(ctx.User) ?? throw new KeyNotFoundException();
    TariffRules.Require(user.TwoFactorEnabled && await users.CheckPasswordAsync(user, r.CurrentPassword), "Contraseña incorrecta o autenticador no activo.");
    TariffRules.Require(await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, AuthenticatorCode(r.Code)), "El código no es válido o ya venció.");
    Ensure(await users.SetTwoFactorEnabledAsync(user, false));
    Ensure(await users.UpdateSecurityStampAsync(user));
    db.Audit.Add(new AuditEntry { Actor = ctx.User.Identity!.Name!, EntityType = "User", EntityId = Guid.Parse(user.Id), Action = "TwoFactorDisabled", ChangesJson = Json.Write(new { Enabled = false }) });
    return new { twoFactorEnabled = false, reauthenticate = true };
})).RequireAuthorization("Read");
api.MapGet("/users", async (int? page, string? q, UserManager<IdentityUser> users) =>
{
    var number = page ?? 1; TariffRules.Require(number is > 0 and <= 100000, "Página inválida.");
    var query = users.Users.AsNoTracking();
    if (!string.IsNullOrWhiteSpace(q)) query = query.Where(x => x.Email!.Contains(q));
    var total = await query.CountAsync();
    var rows = await query.OrderBy(x => x.Email).Skip((number - 1) * 50).Take(50).ToListAsync();
    var items = new List<object>(rows.Count);
    foreach (var user in rows)
    {
        var roles = await users.GetRolesAsync(user);
        var disabled = user.LockoutEnd == DateTimeOffset.MaxValue;
        DateTimeOffset? lockedUntil = !disabled && user.LockoutEnd > DateTimeOffset.UtcNow ? user.LockoutEnd : null;
        items.Add(new { user.Id, user.Email, Role = roles.SingleOrDefault(), Active = !disabled, TemporarilyLockedUntil = lockedUntil, user.ConcurrencyStamp });
    }
    return new { total, page = number, items };
}).RequireAuthorization("Admin");
api.MapPost("/users", (UserRequest r, UserManager<IdentityUser> users, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
{
    TariffRules.Require(r.Role is "Admin" or "Dispatcher" or "Reader" && System.Net.Mail.MailAddress.TryCreate(r.Email, out _) && r.Email.Length <= 254, "Rol o correo inválido.");
    TariffRules.Require(r.Password.Length <= 1024, "Contraseña demasiado larga.");
    var user = new IdentityUser { UserName = r.Email.Trim(), Email = r.Email.Trim(), EmailConfirmed = true, LockoutEnabled = true }; Ensure(await users.CreateAsync(user, r.Password)); Ensure(await users.AddToRoleAsync(user, r.Role));
    db.Audit.Add(new AuditEntry { Actor = ctx.User.Identity!.Name!, EntityType = "User", EntityId = Guid.Parse(user.Id), Action = "Created", ChangesJson = Json.Write(new { user.Email, r.Role }) });
    return new { user.Id, user.Email, r.Role };
})).RequireAuthorization("Admin");
api.MapPut("/users/{id}/access", (string id, UserAccessRequest r, UserManager<IdentityUser> users, AppDbContext db, Commands cmd, HttpContext ctx) => cmd.Run(r, async () =>
{
    TariffRules.Require(r.Role is "Admin" or "Dispatcher" or "Reader", "Rol inválido.");
    var user = await users.FindByIdAsync(id) ?? throw new KeyNotFoundException();
    var actor = await users.GetUserAsync(ctx.User) ?? throw new KeyNotFoundException();
    TariffRules.Require(user.Id != actor.Id, "No se puede cambiar el acceso de la sesión actual.");
    if (user.ConcurrencyStamp != r.ConcurrencyStamp) throw new Conflict("Este acceso cambió. Recargue antes de continuar.");
    var currentRoles = await users.GetRolesAsync(user);
    var wasActive = user.LockoutEnd != DateTimeOffset.MaxValue;
    var existingAdmins = await users.GetUsersInRoleAsync("Admin");
    var remaining = existingAdmins.Count(x => x.Id != user.Id && x.LockoutEnd != DateTimeOffset.MaxValue) + (r.Active && r.Role == "Admin" ? 1 : 0);
    TariffRules.Require(remaining > 0, "Debe conservarse al menos un acceso administrador activo.");
    if (currentRoles.Count > 0) Ensure(await users.RemoveFromRolesAsync(user, currentRoles));
    Ensure(await users.AddToRoleAsync(user, r.Role));
    user.LockoutEnabled = true;
    user.LockoutEnd = r.Active ? null : DateTimeOffset.MaxValue;
    user.AccessFailedCount = 0;
    Ensure(await users.UpdateAsync(user));
    Ensure(await users.UpdateSecurityStampAsync(user));
    db.Audit.Add(new AuditEntry { Actor = ctx.User.Identity!.Name!, EntityType = "User", EntityId = Guid.Parse(user.Id), Action = "AccessChanged", ChangesJson = Json.Write(new { Before = new { Role = currentRoles.SingleOrDefault(), Active = wasActive }, After = new { Role = r.Role, Active = r.Active } }) });
    return Commands.View(() => new { user.Id, user.Email, Role = r.Role, Active = r.Active, user.ConcurrencyStamp });
})).RequireAuthorization("Admin");
app.MapOpenApi().RequireAuthorization("Admin");
app.MapHub<OperationsHub>("/hubs/operations").RequireAuthorization("Read");
await app.RunAsync();

static void Ensure(IdentityResult result) { if (!result.Succeeded) throw new RuleViolation(string.Join(" ", result.Errors.Select(e => e.Description))); }
static string AuthenticatorCode(string code)
{
    TariffRules.Require(code.Length == 6 && code.All(char.IsAsciiDigit), "Usa el código de seis dígitos del autenticador.");
    return code;
}
public partial class Program;
