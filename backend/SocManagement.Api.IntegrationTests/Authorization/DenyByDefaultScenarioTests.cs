using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authorization;

// Rechtencheck per API-verzoek, deny by default (#117).
// Scenario "niet ingelogd" staat in AuthorizationTests.EveryProtectedEndpoint_RejectsAnonymousRequests.
public sealed class DenyByDefaultScenarioTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";

    // Endpoints waar inloggen genoeg is. Ze geven alleen gegevens van de gebruiker zelf,
    // of controleren het recht in de code. Een nieuw endpoint zonder recht laat deze test falen.
    private static readonly string[] SignInOnlyEndpoints =
    [
        // Het eigen account: profiel, wachtwoord, MFA en sessies.
        "GET api/auth/me", "POST api/auth/change-password", "GET api/auth/mfa/setup", "POST api/auth/mfa/verify",
        "GET api/auth/sessions", "DELETE api/auth/sessions/{id:guid}", "DELETE api/auth/sessions/others",
        // Eigen toegangsaanvragen; klantgebruikers krijgen een 403 in de controller.
        "GET api/access-requests/mine", "GET api/access-requests/my-customers", "GET api/access-requests/customers",
        "POST api/access-requests",
        // Zoeken filtert per recht en klant; een ander profiel vraagt user.read (gecontroleerd in de controller).
        "GET api/search", "GET api/users/{id:guid}",
    ];

    protected override void ConfigureServices(IServiceCollection services) =>
        services.AddControllers().AddApplicationPart(typeof(EndpointWithoutPermissionController).Assembly);

    [Fact]
    public async Task Scenario1_WithoutTicketUpdate_ChangingATicketIsForbidden()
    {
        var ticket = await AddTicketAsync();
        await SetTicketUpdateForTier1Async(granted: false);
        using var tier1 = await SignInTier1Async();

        using var response = await SetStatusAsync(tier1, ticket);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(TicketStatuses.New, await StatusAsync(ticket));
    }

    [Fact]
    public async Task Scenario2_WithTicketUpdate_TheChangeIsSaved()
    {
        var ticket = await AddTicketAsync();
        await SetTicketUpdateForTier1Async(granted: true);
        using var tier1 = await SignInTier1Async();

        using var response = await SetStatusAsync(tier1, ticket);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TicketStatuses.Open, await StatusAsync(ticket));
    }

    // Ook een superuser: zonder gekoppeld recht mag niemand erbij.
    [Fact]
    public async Task Scenario3_EndpointWithoutPermission_IsForbiddenForSignedInUsers()
    {
        foreach (var account in new[] { Erim, Boran, Mesto })
        {
            using var client = await SignInAsync(account);
            using var response = await client.GetAsync(EndpointWithoutPermissionController.Route);

            Assert.Equal((account.Key, HttpStatusCode.Forbidden), (account.Key, response.StatusCode));
            Assert.DoesNotContain(EndpointWithoutPermissionController.Secret, await response.Content.ReadAsStringAsync());
        }
    }

    // [Authorize] zonder recht is alleen "ingelogd": dat gat mag er niet stilletjes bij komen.
    [Fact]
    public void Scenario3_EveryEndpointHasAPermission_ExceptKnownSignInOnlyEndpoints()
    {
        var signInOnly = Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Where(endpoint => endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any())
            .Where(endpoint => !endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                .Any(data => data.Policy is not null || data.Roles is not null))
            .SelectMany(endpoint => endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods
                .Select(method => $"{method} {endpoint.RoutePattern.RawText}"));

        Assert.Equal(SignInOnlyEndpoints.Order(), signInOnly.Order());
    }

    private async Task<ApiClient> SignInTier1Async()
    {
        await WithDatabaseAsync(async context =>
        {
            var user = await context.Users.Include(u => u.TenantAccesses).SingleAsync(u => u.Email == Yannick.Email);
            user.MfaEnabled = false;
            user.TenantAccesses.Add(new TenantAccess
            {
                Customer = await context.Customers.SingleAsync(customer => customer.Name == Alpha),
                AccessLevel = AccessLevel.FullAccess,
                GrantedAt = DateTime.UtcNow.AddDays(-1)
            });
            return await context.SaveChangesAsync();
        });
        return await SignInAsync(Yannick with { MfaEnabled = false });
    }

    private Task SetTicketUpdateForTier1Async(bool granted) => WithDatabaseAsync(async context =>
    {
        var role = await context.Roles.Include(r => r.Permissions).SingleAsync(r => r.Key == nameof(UserRole.Tier1));
        var update = await context.Permissions.SingleAsync(p => p.Key == Permissions.Tickets.Update);
        if (granted) role.Permissions.Add(update);
        else role.Permissions.Remove(update);
        return await context.SaveChangesAsync();
    });

    private Task<int> AddTicketAsync() => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = "Testticket", Description = "Testticket", Status = TicketStatuses.New, Priority = "Low", Tier = 1,
            CreatedAt = DateTime.UtcNow, Customer = await context.Customers.SingleAsync(customer => customer.Name == Alpha)
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });

    private Task<string> StatusAsync(int ticket) =>
        WithDatabaseAsync(context => context.Tickets.Where(t => t.Id == ticket).Select(t => t.Status).SingleAsync());

    private static Task<HttpResponseMessage> SetStatusAsync(ApiClient client, int ticket) =>
        client.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/status", new { status = TicketStatuses.Open });
}

// Alleen voor de test hierboven: een endpoint waar iemand vergeten is een recht aan te koppelen.
[ApiController]
[Route(Route)]
public sealed class EndpointWithoutPermissionController : ControllerBase
{
    public const string Route = "api/test/endpoint-without-permission";
    public const string Secret = "niet-voor-jou";

    [HttpGet]
    public string Get() => Secret;
}
