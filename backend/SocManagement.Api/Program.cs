using Azure.Identity;
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using SocManagement.Api.Auth;
using SocManagement.Api.Models;
using SocManagement.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocManagement.Api.Data;

var builder = WebApplication.CreateBuilder(args);

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter());
    });

builder.Services.AddSwaggerGen();

var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("SocManagement")
    .PersistKeysToDbContext<SocDbContext>();

// De sleutels hierboven versleutelen o.a. de MFA-geheimen en staan in dezelfde database. Met een Key Vault-sleutel
// worden ze zelf ook versleuteld, zodat een gelekte database geen bruikbare sleutels bevat (vervolg op #79).
// Alleen als DataProtection:KeyVaultKeyId is ingesteld (in Azure); lokaal en in de tests blijft het zoals het was.
// De API logt in met zijn eigen managed identity, dus er staat nergens een wachtwoord voor de kluis.
var keyVaultKeyId = builder.Configuration["DataProtection:KeyVaultKeyId"];
if (!string.IsNullOrWhiteSpace(keyVaultKeyId))
{
    dataProtection.ProtectKeysWithAzureKeyVault(
        new Uri(keyVaultKeyId), new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned));
}
builder.Services.AddDbContext<SocDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("SocDb"),
        sqlOptions => sqlOptions.EnableRetryOnFailure()));
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ISessionService, SessionService>();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<ITenantService, TenantService>();
// Klantscheiding: welke klanten mag de ingelogde gebruiker zien.
builder.Services.AddScoped<ICustomerScope, CustomerScope>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IReportsService, ReportsService>();
builder.Services.AddScoped<IMfaService, MfaService>();
builder.Services.AddScoped<IInvitationService, InvitationService>();
// SLA: instellingen per klant en de timers van tickets.
builder.Services.AddScoped<ISlaService, SlaService>();
builder.Services.AddHttpClient<IEmailService, EmailService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IEmailQueue, EmailQueue>();
builder.Services.AddHostedService<EmailDispatchService>();
builder.Services.AddScoped<IPasswordResetService, PasswordResetService>();
builder.Services.AddScoped<IMfaResetService, MfaResetService>();
builder.Services.AddScoped<IRetentionService, RetentionService>();
builder.Services.AddScoped<IOcsfIngestionService, OcsfIngestionService>();
builder.Services.Configure<RetentionOptions>(builder.Configuration.GetSection(RetentionOptions.SectionName));
builder.Services.AddHostedService<RetentionBackgroundService>();

builder.Services.Configure<NetlifyProxyOptions>(builder.Configuration.GetSection(NetlifyProxyOptions.SectionName));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = builder.Configuration.GetValue<int?>("ForwardedHeaders:ForwardLimit") ?? 1;

    foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
    {
        if (IPAddress.TryParse(proxy.Trim(), out var address))
        {
            options.KnownProxies.Add(address);
        }
    }

    foreach (var network in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
    {
        if (System.Net.IPNetwork.TryParse(network.Trim(), out var parsed))
        {
            options.KnownIPNetworks.Add(parsed);
        }
    }
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsync(
            "{\"message\":\"Too many requests. Wait a moment and try again.\"}", cancellationToken);
    };

    options.AddPolicy(RateLimitPolicies.Authentication, context => RateLimitPartition.GetFixedWindowLimiter(
        ClientPartition(context),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

    options.AddPolicy(RateLimitPolicies.PasswordReset, context => RateLimitPartition.GetFixedWindowLimiter(
        ClientPartition(context),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(15), QueueLimit = 0 }));

    options.AddPolicy(RateLimitPolicies.SensitiveAction, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ClientPartition(context),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));

    options.AddPolicy(RateLimitPolicies.Ingestion, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ClientPartition(context),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});


var sessionRenewalKey = new object();

builder.Services
    .AddAuthentication(AuthSchemes.Session)
    .AddCookie(AuthSchemes.Session, options =>
    {
        options.Cookie.Name = "soc.session";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        ConfigureApiCookie(options);
        options.Events.OnCheckSlidingExpiration = context =>
        {
            if (context.ShouldRenew)
            {
                context.HttpContext.Items[sessionRenewalKey] = true;
            }

            return Task.CompletedTask;
        };
        options.Events.OnValidatePrincipal = async context =>
        {
            var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            var hasSession = Guid.TryParse(context.Principal?.FindFirstValue(AuthSchemes.SessionIdClaim), out var sessionId);
            var services = context.HttpContext.RequestServices;
            var authService = services.GetRequiredService<IAuthService>();
            var sessionService = services.GetRequiredService<ISessionService>();
            var user = hasSession && Guid.TryParse(userId, out var id)
                ? await authService.GetUserAsync(id)
                : null;
            DateTime? renewedExpiresAt = context.HttpContext.Items.ContainsKey(sessionRenewalKey)
                ? (context.Options.TimeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime.Add(context.Options.ExpireTimeSpan)
                : null;

            var stamp = context.Principal?.FindFirstValue(AuthSchemes.SecurityStampClaim);

            if (user is null ||
                !string.Equals(stamp, user.SecurityStamp, StringComparison.Ordinal) ||
                !await sessionService.ValidateAsync(sessionId, user.Id, renewedExpiresAt, context.HttpContext.RequestAborted))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(AuthSchemes.Session);
                return;
            }

            var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new Claim(AuthSchemes.SessionIdClaim, sessionId.ToString()),
                    new Claim(AuthSchemes.SecurityStampClaim, user.SecurityStamp)
                ],
                AuthSchemes.Session);
            identity.AddClaim(new Claim(Permissions.RoleClaimType, user.AccessRole.Key));
            identity.AddClaims(Permissions.ForUser(user)
                .Select(permission => new Claim(Permissions.ClaimType, permission)));
            context.ReplacePrincipal(new ClaimsPrincipal(identity));
        };
    })
    .AddCookie(AuthSchemes.MfaPending, options =>
    {
        options.Cookie.Name = "soc.mfa";
        options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
        options.SlidingExpiration = false;
        ConfigureApiCookie(options);
        options.Events.OnValidatePrincipal = async context =>
        {
            var authService = context.HttpContext.RequestServices.GetRequiredService<IAuthService>();
            var stamp = context.Principal?.FindFirstValue(AuthSchemes.SecurityStampClaim);
            var currentStamp = Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
                ? await authService.GetSecurityStampAsync(userId, context.HttpContext.RequestAborted)
                : null;

            if (currentStamp is null || !string.Equals(stamp, currentStamp, StringComparison.Ordinal))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(AuthSchemes.MfaPending);
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAssertion(_ => false)
        .Build();

    foreach (var permission in Permissions.All)
    {
        if (Permissions.SuperuserOnly.Contains(permission)) continue;

        options.AddPolicy(permission, policy => policy
            .AddAuthenticationSchemes(AuthSchemes.Session)
            .RequireAuthenticatedUser()
            .RequireAssertion(context => Permissions.IsSuperuser(context.User) || context.User.HasClaim(Permissions.ClaimType, permission)));
    }

    foreach (var permission in Permissions.SuperuserOnly)
    {
        options.AddPolicy(permission, policy => policy
            .AddAuthenticationSchemes(AuthSchemes.Session)
            .RequireAuthenticatedUser()
            .RequireClaim(Permissions.RoleClaimType, Permissions.SuperuserRole));
    }
});
var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .Select(origin => Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var uri)
        ? uri.GetLeftPart(UriPartial.Authority)
        : null)
    .OfType<string>()
    // De lokale frontend alleen in Development: in productie mag localhost geen cookies meesturen (OWASP A02).
    .Concat(builder.Environment.IsDevelopment() ? ["http://localhost:3000"] : [])
    .Distinct()
    .ToArray();

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

var app = builder.Build();

app.UseMiddleware<NetlifyProxyMiddleware>();

// Productie werkt de database zelf bij voordat de API verzoeken aanneemt (#164); de deploy zet alleen code neer.
// Staat alleen aan in appsettings.Production.json: lokaal en in de tests migreer je zelf, zodat een
// migratie van een feature-branch niet per ongeluk in een gedeelde database belandt.
// EF zet tijdens het migreren een lock, dus twee instances tegelijk is geen probleem.
// Mislukt de migratie, dan start de API niet: liever dat zichtbaar dan draaien op een verkeerde database.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<SocDbContext>().Database.MigrateAsync();
}

await DataProtectionKeys.EnsureProtectedKeyAsync(app.Services);

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    // Mock data voor de frontend; alleen in Development.
    await DevDataSeeder.SeedAsync(app.Services);
}

if (string.IsNullOrEmpty(app.Services.GetRequiredService<IOptions<NetlifyProxyOptions>>().Value.SigningSecret))
{
    app.UseForwardedHeaders();
}
app.UseCors("Frontend");
app.Use(async (context, next) =>
{
    if (!IsTrustedStateChange(context.Request, allowedOrigins))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { message = "Cross-site request rejected." });
        return;
    }

    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers.XFrameOptions = "DENY";
    await next();
});
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();

app.Run();

static string ClientPartition(HttpContext context) =>
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

static bool IsTrustedStateChange(HttpRequest request, string[] allowedOrigins)
{
    if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method))
    {
        return true;
    }

    if (!request.Cookies.ContainsKey("soc.session") && !request.Cookies.ContainsKey("soc.mfa"))
    {
        return true;
    }

    var origin = request.Headers.Origin.ToString();
    var originAllowed = !string.IsNullOrEmpty(origin) &&
        allowedOrigins.Contains(origin.TrimEnd('/'), StringComparer.OrdinalIgnoreCase);
    var fetchSite = request.Headers["Sec-Fetch-Site"].ToString();

    if (fetchSite is "same-origin" or "none")
    {
        return true;
    }

    if (fetchSite is "same-site" or "cross-site")
    {
        return originAllowed;
    }

    return string.IsNullOrEmpty(origin) || originAllowed;
}

static void ConfigureApiCookie(CookieAuthenticationOptions options)
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;

    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
}
