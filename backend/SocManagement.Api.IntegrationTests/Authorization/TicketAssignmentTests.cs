using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authorization;

// Toewijsregels voor tickets (#111) en de keuzelijst op het casescherm (#133).
public sealed class TicketAssignmentTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    [Fact]
    public async Task Ticket_CanBeAssignedToAnalystOfSameTierWithCustomerAccess()
    {
        var ticket = await AddTicketAsync(Alpha, 2);
        using var administrator = await SignInAsync(Erim);

        using var response = await AssignAsync(administrator, ticket, Boran);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Boran.Name, (await ApiClient.JsonAsync(response)).GetProperty("assignedUserName").GetString());
        Assert.Equal((await UserAsync(Boran)).Id, await OwnerAsync(ticket));
    }

    [Theory]
    [InlineData(1, HttpStatusCode.OK)]
    [InlineData(2, HttpStatusCode.BadRequest)]
    [InlineData(3, HttpStatusCode.BadRequest)]
    public async Task Tier1_CanOnlyBeAssignedTier1Tickets(int tier, HttpStatusCode expected)
    {
        await GrantAsync(UserRole.Tier1, Permissions.Tickets.Update);
        await SetAccessAsync(Yannick, Alpha, AccessLevel.FullAccess);
        var ticket = await AddTicketAsync(Alpha, tier);
        using var administrator = await SignInAsync(Erim);

        using var response = await AssignAsync(administrator, ticket, Yannick);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expected == HttpStatusCode.OK, await OwnerAsync(ticket) is not null);
    }

    [Fact]
    public async Task Ticket_CannotBeAssignedToSomeoneWhoCannotHandleIt()
    {
        // Yannick: wel het recht, maar alleen leestoegang. Stijn: geen ticket.update en verlopen toegang tot Beta.
        // Mesto: klantgebruiker van Beta. Boran: geen toegang tot Beta.
        await GrantAsync(UserRole.Tier1, Permissions.Tickets.Update);
        await SetAccessAsync(Yannick, Beta, AccessLevel.ReadOnly);
        var ticket = await AddTicketAsync(Beta, 1);
        using var administrator = await SignInAsync(Erim);

        foreach (var account in new[] { Boran, Yannick, Stijn, Mesto })
        {
            using var response = await AssignAsync(administrator, ticket, account);
            Assert.Equal((account.Key, HttpStatusCode.BadRequest), (account.Key, response.StatusCode));
        }

        Assert.Null(await OwnerAsync(ticket));
    }

    [Fact]
    public async Task InactiveAnalyst_CannotBeAssigned()
    {
        var ticket = await AddTicketAsync(Alpha, 1);
        await UpdateUserAsync(Boran, user => user.Status = UserStatus.Inactive);
        using var administrator = await SignInAsync(Erim);

        using var response = await AssignAsync(administrator, ticket, Boran);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Assignees_ListsOnlyColleaguesWhoCanHandleTheTicket()
    {
        await GrantAsync(UserRole.Tier1, Permissions.Tickets.Update);
        await SetAccessAsync(Yannick, Alpha, AccessLevel.FullAccess);
        using var administrator = await SignInAsync(Erim);

        Assert.Equal([Boran.Name, Erim.Name, Nazih.Name, Yannick.Name], await AssigneesAsync(administrator, await AddTicketAsync(Alpha, 1)));
        Assert.Equal([Boran.Name, Erim.Name, Nazih.Name], await AssigneesAsync(administrator, await AddTicketAsync(Alpha, 2)));
        Assert.Equal([Erim.Name, Nazih.Name], await AssigneesAsync(administrator, await AddTicketAsync(Alpha, 3)));
        Assert.Equal([Erim.Name, Nazih.Name], await AssigneesAsync(administrator, await AddTicketAsync(Beta, 1)));
    }

    [Fact]
    public async Task Assignees_RequiresPermissionCustomerAccessAndTier()
    {
        var own = await AddTicketAsync(Alpha, 2);
        var higher = await AddTicketAsync(Alpha, 3);
        var otherCustomer = await AddTicketAsync(Beta, 1);
        using var analyst = await SignInAsync(Boran);

        using var withoutPermission = await analyst.GetAsync($"/api/tickets/{own}/assignees");
        await GrantAsync(UserRole.Tier2, Permissions.Tickets.Assign);
        using var allowed = await analyst.GetAsync($"/api/tickets/{own}/assignees");
        using var higherTier = await analyst.GetAsync($"/api/tickets/{higher}/assignees");
        using var noAccess = await analyst.GetAsync($"/api/tickets/{otherCustomer}/assignees");

        Assert.Equal(HttpStatusCode.Forbidden, withoutPermission.StatusCode);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, higherTier.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, noAccess.StatusCode);
    }

    [Fact]
    public async Task History_ShowsOldAndNewOwner()
    {
        var ticket = await AddTicketAsync(Alpha, 1);
        using var administrator = await SignInAsync(Erim);

        using var first = await AssignAsync(administrator, ticket, Boran);
        using var second = await AssignAsync(administrator, ticket, Nazih);
        using var removed = await administrator.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/assign", new { assignedUserId = (Guid?)null });
        using var third = await AssignAsync(administrator, ticket, Boran);
        using var escalated = await administrator.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/escalate", new { reason = "Tier 2" });

        Assert.Equal(HttpStatusCode.OK, escalated.StatusCode);
        var history = await WithDatabaseAsync(context => context.TicketHistories.AsNoTracking()
            .Where(h => h.TicketId == ticket).OrderBy(h => h.Id).ToListAsync());
        Assert.Equal(
        [
            $"Assigned to {Boran.Name}",
            $"Assigned to {Nazih.Name} (previously {Boran.Name})",
            $"Assignment removed (previously {Nazih.Name})",
            $"Assigned to {Boran.Name}",
            $"Assignment removed (previously {Boran.Name})",
            "Escalated from tier 1 to tier 2"
        ], history.Select(h => h.Action));
        var actor = (await UserAsync(Erim)).Id;
        Assert.All(history, h => Assert.Equal(actor, h.UserId));
        Assert.Equal($"Assignment removed (previously {Nazih.Name})", Assert.Single(await AuditAsync(AuditActions.CaseAssignmentRemoved)).Details);
        Assert.Contains(await AuditAsync(AuditActions.CaseAssigned), audit => audit.Details == $"Assigned to {Nazih.Name} (previously {Boran.Name})");
    }

    private async Task<HttpResponseMessage> AssignAsync(ApiClient client, int ticket, TestAccount account) =>
        await client.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/assign", new { assignedUserId = (await UserAsync(account)).Id });

    private static async Task<string[]> AssigneesAsync(ApiClient client, int ticket)
    {
        using var response = await client.GetAsync($"/api/tickets/{ticket}/assignees");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).EnumerateArray().Select(user => user.GetProperty("name").GetString()!).ToArray();
    }

    private Task<Guid?> OwnerAsync(int ticket) => WithDatabaseAsync(context =>
        context.Tickets.Where(t => t.Id == ticket).Select(t => t.AssignedUserId).SingleAsync());

    private Task<int> AddTicketAsync(string customerName, int tier) => WithDatabaseAsync(async context =>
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

    private Task GrantAsync(UserRole roleKey, string permissionKey) => WithDatabaseAsync(async context =>
    {
        var role = await context.Roles.Include(r => r.Permissions).SingleAsync(r => r.Key == roleKey.ToString());
        role.Permissions.Add(await context.Permissions.SingleAsync(p => p.Key == permissionKey));
        return await context.SaveChangesAsync();
    });

    private Task SetAccessAsync(TestAccount account, string customerName, AccessLevel level) => WithDatabaseAsync(async context =>
    {
        var user = await context.Users.Include(u => u.TenantAccesses).SingleAsync(u => u.Email == account.Email);
        user.TenantAccesses.Add(new TenantAccess
        {
            Customer = await context.Customers.SingleAsync(customer => customer.Name == customerName),
            AccessLevel = level,
            GrantedAt = DateTime.UtcNow.AddDays(-1)
        });
        return await context.SaveChangesAsync();
    });
}
