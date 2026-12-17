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

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Scenario2_Tier1WithTicketPermissions_CannotChangeTicketOfHigherTier(int tier)
    {
        var ticket = await AddTicketAsync(Alpha, tier);
        await GrantToTier1Async(Permissions.Tickets.Update, Permissions.Tickets.Assign, Permissions.Evidence.Download);
        using var tier1 = await SignInTier1Async();
        var self = await UserAsync(Yannick);
        var changes = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Patch, "status", new { status = TicketStatuses.Open }),
            (HttpMethod.Patch, "assign", new { assignedUserId = self.Id }),
            (HttpMethod.Patch, "escalate", new { reason = "Te zwaar voor tier 1" }),
            (HttpMethod.Patch, "handover", new { toUserId = self.Id, explanation = "Overdracht" }),
            (HttpMethod.Post, "tasks", new { title = "Taak" }),
            (HttpMethod.Patch, "tasks/1", new { isDone = true }),
            (HttpMethod.Post, "observables", new { type = "IP", value = "192.0.2.1", verdict = "Unknown", context = "" }),
            (HttpMethod.Post, "evidence", new MultipartFormDataContent
            {
                { new ByteArrayContent([1]), "file", "bewijs.txt" },
                { new StringContent("30"), "retentionDays" }
            })
        };

        foreach (var (method, path, body) in changes)
        {
            using var response = await tier1.SendAsync(method, $"/api/tickets/{ticket}/{path}", body);
            Assert.Equal((path, HttpStatusCode.Forbidden), (path, response.StatusCode));
        }

        using var detail = await tier1.GetAsync($"/api/tickets/{ticket}");
        var dto = await ApiClient.JsonAsync(detail);
        var unchanged = await TicketAsync(ticket);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.False(dto.GetProperty("canModify").GetBoolean());
        Assert.True(dto.GetProperty("canDownloadEvidence").GetBoolean());
        Assert.Equal((TicketStatuses.New, tier, (Guid?)null), (unchanged.Status, unchanged.Tier, unchanged.AssignedUserId));
    }

    [Fact]
    public async Task Scenario2_Analyst_CanEscalateOwnTierButNotChangeItAfterwards()
    {
        var ticket = await AddTicketAsync(Alpha);
        await GrantToTier1Async(Permissions.Tickets.Update);
        using var tier1 = await SignInTier1Async();
        using var tier2 = await SignInAsync(Boran);

        using var toTier2 = await EscalateAsync(tier1, ticket);
        using var byTier1 = await SetStatusAsync(tier1, ticket);
        using var byTier2 = await SetStatusAsync(tier2, ticket);
        using var toTier3 = await EscalateAsync(tier2, ticket);
        using var byTier2Again = await SetStatusAsync(tier2, ticket, TicketStatuses.Resolved);

        Assert.Equal(HttpStatusCode.OK, toTier2.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byTier1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byTier2.StatusCode);
        Assert.Equal(HttpStatusCode.OK, toTier3.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byTier2Again.StatusCode);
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
            ("ticket escaleren", () => EscalateAsync(tier1, ticket)),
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

    private Task<int> AddTicketAsync(string customerName, int tier = 1) => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = "Testticket", Description = "Testticket", Status = TicketStatuses.New, Priority = "Low", Tier = tier,
            CreatedAt = DateTime.UtcNow, Customer = await context.Customers.SingleAsync(customer => customer.Name == customerName)
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });

    private Task GrantToTier1Async(params string[] keys) => WithDatabaseAsync(async context =>
    {
        var role = await context.Roles.Include(r => r.Permissions).SingleAsync(r => r.Key == nameof(UserRole.Tier1));
        foreach (var permission in await context.Permissions.Where(p => keys.Contains(p.Key)).ToListAsync())
        {
            role.Permissions.Add(permission);
        }

        return await context.SaveChangesAsync();
    });

    private static Task<HttpResponseMessage> EscalateAsync(ApiClient client, int ticket) =>
        client.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/escalate", new { reason = "Te zwaar voor deze tier" });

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
