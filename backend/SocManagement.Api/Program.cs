using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using SocManagement.Api.Auth;
using SocManagement.Api.Models;
using SocManagement.Api.Services;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter());
    });

builder.Services.AddSwaggerGen();

builder.Services.AddDataProtection()
    .SetApplicationName("SocManagement")
    .PersistKeysToDbContext<SocDbContext>();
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

            if (user is null ||
                !await sessionService.ValidateAsync(sessionId, user.Id, renewedExpiresAt, context.HttpContext.RequestAborted))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(AuthSchemes.Session);
                return;
            }

            var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new Claim(AuthSchemes.SessionIdClaim, sessionId.ToString())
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
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAssertion(_ => false)
        .Build();

    foreach (var permission in Permissions.All)
    {
        if (permission == Permissions.Roles.Manage) continue;

        options.AddPolicy(permission, policy => policy
            .AddAuthenticationSchemes(AuthSchemes.Session)
            .RequireAuthenticatedUser()
            .RequireClaim(Permissions.ClaimType, permission));
    }

    options.AddPolicy(Permissions.Roles.Manage, policy => policy
        .AddAuthenticationSchemes(AuthSchemes.Session)
        .RequireAuthenticatedUser()
        .RequireClaim(Permissions.RoleClaimType, Permissions.SuperuserRole));
});
var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .Select(origin => Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var uri)
        ? uri.GetLeftPart(UriPartial.Authority)
        : null)
    .OfType<string>()
    .Append("http://localhost:3000")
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

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    // Mock data voor de frontend; alleen in Development.
    await DevDataSeeder.SeedAsync(app.Services);
}

app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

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
