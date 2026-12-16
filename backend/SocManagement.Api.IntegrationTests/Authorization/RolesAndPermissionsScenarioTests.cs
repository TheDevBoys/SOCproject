using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authorization;

// De vijf testscenario's voor rollen en rechten uit D2, paragraaf 2.3.
public sealed class RolesAndPermissionsScenarioTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    [Fact]
    public async Task Scenario1_Tier1_CanViewTicketOfAssignedCustomer()
    {
        var ticket = await AddTicketAsync(Alpha);
        using var tier1 = await SignInTier1Async();

        using var detail = await tier1.GetAsync($"/api/tickets/{ticket}");
        using var list = await tier1.GetAsync("/api/tickets");

        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Equal([ticket], await TicketIdsAsync(list));
    }

    [Fact]
    public async Task Scenario2_Tier1_CannotPerformActionReservedForTier2()
    {
        var ticket = await AddTicketAsync(Alpha);
        using var tier1 = await SignInTier1Async();
        using var tier2 = await SignInAsync(Boran);

        using var denied = await SetStatusAsync(tier1, ticket);
        var statusAfterDenied = (await TicketAsync(ticket)).Status;
        using var allowed = await SetStatusAsync(tier2, ticket);

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(TicketStatuses.New, statusAfterDenied);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task Scenario3_CustomerUser_CannotOpenTicketOfOtherCustomer()
    {
        var own = await AddTicketAsync(Beta);
        var other = await AddTicketAsync(Alpha);
        using var customer = await SignInAsync(Mesto);

        using var list = await customer.GetAsync("/api/tickets");
        using var ownDetail = await customer.GetAsync($"/api/tickets/{own}");
        Assert.Equal([own], await TicketIdsAsync(list));
        Assert.Equal(HttpStatusCode.OK, ownDetail.StatusCode);

        foreach (var path in new[] { "", "/history", "/tasks", "/observables", "/messages", "/evidence" })
        {
            using var response = await customer.GetAsync($"/api/tickets/{other}{path}");
            Assert.Equal((path, HttpStatusCode.NotFound), (path, response.StatusCode));
        }
    }

    [Fact]
    public async Task Scenario4_ChangedRole_AppliesToExistingSession()
    {
        var ticket = await AddTicketAsync(Alpha);
        using var administrator = await SignInAsync(Erim);
        using var user = await SignInTier1Async();
        using var asTier1 = await SetStatusAsync(user, ticket);

        using var promoted = await SetRoleAsync(administrator, "Tier2");
        using var asTier2 = await SetStatusAsync(user, ticket);
        using var demoted = await SetRoleAsync(administrator, "Tier1");
        using var asTier1Again = await SetStatusAsync(user, ticket, TicketStatuses.Resolved);

        Assert.Equal(HttpStatusCode.Forbidden, asTier1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, promoted.StatusCode);
        Assert.Equal(HttpStatusCode.OK, asTier2.StatusCode);
        Assert.Equal(HttpStatusCode.OK, demoted.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asTier1Again.StatusCode);
        Assert.Equal(2, (await AuditAsync(AuditActions.RoleAssigned)).Count);
    }

    [Fact]
    public async Task Scenario5_ManipulatedApiRequests_AreRejectedByBackend()
    {
        var ticket = await AddTicketAsync(Alpha);
        using var tier1 = await SignInTier1Async();
        var self = await UserAsync(Yannick);
        var alpha = (await TicketAsync(ticket)).CustomerId;

        var requests = new (string Name, Func<Task<HttpResponseMessage>> Send)[]
        {
            ("eigen rol naar Superuser", () => tier1.PutAsync($"/api/users/{self.Id}", new { email = self.Email, role = "Superuser" })),
            ("rechten van Tier1 uitbreiden", () => tier1.PutAsync("/api/roles/permissions", new { name = "Tier1", permissions = new[] { Permissions.Tickets.Update } })),
            ("ticket aanmaken", () => tier1.PostAsync("/api/tickets", new { title = "x", description = "x", severity = 1, customerId = alpha })),
            ("status wijzigen", () => SetStatusAsync(tier1, ticket)),
            ("ticket toewijzen", () => tier1.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/assign", new { assignedUserId = self.Id })),
            ("ticket escaleren", () => tier1.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/escalate")),
            ("status met extra velden", () => tier1.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/status", new { status = TicketStatuses.Open, role = "Superuser", permissions = new[] { Permissions.Tickets.Update } }))
        };

        foreach (var (name, send) in requests)
        {
            using var response = await send();
            Assert.Equal((name, HttpStatusCode.Forbidden), (name, response.StatusCode));
        }

        var unchanged = await TicketAsync(ticket);
        Assert.Equal((TicketStatuses.New, 1, (Guid?)null), (unchanged.Status, unchanged.Tier, unchanged.AssignedUserId));
        Assert.Equal(self.RoleId, (await UserAsync(Yannick)).RoleId);
    }

    // Yannick is de Tier 1-analist. Hij krijgt toegang tot Alpha en logt in zonder MFA,
    // want het instellen van MFA valt buiten deze scenario's.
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

    private Task<int> AddTicketAsync(string customerName) => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = "Testticket", Description = "Testticket", Status = TicketStatuses.New, Priority = "Low",
            CreatedAt = DateTime.UtcNow, Customer = await context.Customers.SingleAsync(customer => customer.Name == customerName)
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });

    private Task<Ticket> TicketAsync(int id) =>
        WithDatabaseAsync(context => context.Tickets.AsNoTracking().SingleAsync(ticket => ticket.Id == id));

    private async Task<HttpResponseMessage> SetRoleAsync(ApiClient administrator, string role)
    {
        var user = await UserAsync(Yannick);
        return await administrator.PutAsync($"/api/users/{user.Id}", new { email = user.Email, role });
    }

    private static Task<HttpResponseMessage> SetStatusAsync(ApiClient client, int ticket, string status = TicketStatuses.Open) =>
        client.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/status", new { status });

    private static async Task<int[]> TicketIdsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).EnumerateArray().Select(ticket => ticket.GetProperty("id").GetInt32()).ToArray();
    }
}
