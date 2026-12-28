using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authorization;

public sealed class ReadOnlyAccessTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    [Theory]
    [InlineData(AccessLevel.ReadOnly, false, HttpStatusCode.BadRequest)]
    [InlineData(AccessLevel.FullAccess, true, HttpStatusCode.BadRequest)]
    [InlineData(AccessLevel.FullAccess, false, HttpStatusCode.OK)]
    public async Task AlertsAndTasks_CanOnlyBeAssignedToColleaguesWithFullAccess(AccessLevel level, bool expired, HttpStatusCode expected)
    {
        await SetAccessAsync(Yannick, Alpha, level, expired ? DateTime.UtcNow.AddDays(-1) : null);
        var (ticket, alert) = await AddCaseAsync(Alpha);
        var assignee = (await UserAsync(Yannick)).Id;
        using var administrator = await SignInAsync(Erim);

        using var alertResponse = await administrator.SendAsync(HttpMethod.Patch, $"/api/alerts/{alert}/assign", new { assignedUserId = assignee });
        using var taskResponse = await administrator.PostAsync($"/api/tickets/{ticket}/tasks", new { title = "Check host", assignedUserId = assignee });

        Assert.Equal(expected, alertResponse.StatusCode);
        Assert.Equal(expected, taskResponse.StatusCode);
        Guid? owner = expected == HttpStatusCode.OK ? assignee : null;
        Assert.Equal(owner, await WithDatabaseAsync(context => context.Alerts.Where(a => a.Id == alert).Select(a => a.AssignedUserId).SingleAsync()));
        Assert.Equal(owner is null ? 0 : 1, await WithDatabaseAsync(context => context.CaseTasks.CountAsync(t => t.TicketId == ticket)));
    }

    [Fact]
    public async Task ReadOnly_CanReadButEveryChangeIsForbidden()
    {
        await GrantAsync(Boran, Permissions.Customers.Read, Permissions.Customers.Update, Permissions.Sla.Manage,
            Permissions.Retention.Read, Permissions.Retention.Manage);
        await SetAccessAsync(Boran, Alpha, AccessLevel.ReadOnly);
        var (ticket, alert) = await AddCaseAsync(Alpha);
        var customer = await CustomerIdAsync(Alpha);
        using var analyst = await SignInAsync(Boran);

        foreach (var path in new[] { $"/api/tickets/{ticket}", $"/api/alerts/{alert}", $"/api/customers/{customer}", $"/api/customers/{customer}/sla" })
        {
            using var response = await analyst.GetAsync(path);
            Assert.Equal((path, HttpStatusCode.OK), (path, response.StatusCode));
        }

        using var sla = await analyst.GetAsync($"/api/customers/{customer}/sla");
        var changes = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Patch, $"/api/tickets/{ticket}/status", new { status = TicketStatuses.Open }),
            (HttpMethod.Patch, $"/api/alerts/{alert}/false-positive", null),
            (HttpMethod.Put, $"/api/customers/{customer}", new { name = "Changed", contactEmail = "changed@example.test", status = "Active" }),
            (HttpMethod.Put, $"/api/customers/{customer}/sla", await ApiClient.JsonAsync(sla)),
            (HttpMethod.Post, "/api/retention/legal-holds", new { ticketId = ticket, reason = "Investigation" })
        };
        foreach (var (method, path, body) in changes)
        {
            using var response = await analyst.SendAsync(method, path, body);
            Assert.Equal((path, HttpStatusCode.Forbidden), (path, response.StatusCode));
        }

        var stored = await WithDatabaseAsync(context => context.Tickets.AsNoTracking().Include(t => t.Customer).SingleAsync(t => t.Id == ticket));
        Assert.Equal((TicketStatuses.New, null, Alpha), (stored.Status, stored.LegalHoldSince, stored.Customer.Name));
        Assert.Equal("New", await WithDatabaseAsync(context => context.Alerts.Where(a => a.Id == alert).Select(a => a.Status).SingleAsync()));
    }

    [Fact]
    public async Task CustomersAndLegalHolds_ShowWhichOnesCanBeChanged()
    {
        await GrantAsync(Boran, Permissions.Customers.Read, Permissions.Retention.Read);
        await SetAccessAsync(Boran, Beta, AccessLevel.ReadOnly);
        await AddCaseAsync(Alpha, legalHold: true);
        await AddCaseAsync(Beta, legalHold: true);
        using var analyst = await SignInAsync(Boran);

        Assert.Equal([(Alpha, true), (Beta, false)], await CapabilitiesAsync(analyst, "/api/customers", "name"));
        Assert.Equal([(Alpha, true), (Beta, false)], await CapabilitiesAsync(analyst, "/api/retention/legal-holds", "customerName"));
    }

    [Fact]
    public async Task GrantedAccess_RecordsWhoGrantedIt()
    {
        var analyst = (await UserAsync(Yannick)).Id;
        var customer = await CustomerIdAsync(Alpha);
        using var administrator = await SignInAsync(Erim);

        using var response = await administrator.PostAsync($"/api/users/{analyst}/customers", new { customerId = customer, accessLevel = "ReadOnly" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var access = await WithDatabaseAsync(context => context.TenantAccesses.AsNoTracking().SingleAsync(t => t.UserId == analyst && t.CustomerId == customer));
        Assert.Equal((AccessLevel.ReadOnly, (Guid?)(await UserAsync(Erim)).Id), (access.AccessLevel, access.GrantedById));
    }

    private static async Task<(string, bool)[]> CapabilitiesAsync(ApiClient client, string path, string name)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).EnumerateArray()
            .Select(item => (item.GetProperty(name).GetString()!, item.GetProperty("canModify").GetBoolean()))
            .Order().ToArray();
    }

    private Task<int> CustomerIdAsync(string name) => WithDatabaseAsync(context =>
        context.Customers.Where(c => c.Name == name).Select(c => c.Id).SingleAsync());

    private Task<(int Ticket, int Alert)> AddCaseAsync(string customerName, bool legalHold = false) => WithDatabaseAsync(async context =>
    {
        var customer = await context.Customers.SingleAsync(c => c.Name == customerName);
        var ticket = new Ticket
        {
            Title = "Testticket", Description = "Testticket", Status = TicketStatuses.New, Priority = "Low", Tier = 1,
            CreatedAt = DateTime.UtcNow, Customer = customer,
            LegalHoldSince = legalHold ? DateTime.UtcNow : null, LegalHoldReason = legalHold ? "Investigation" : null
        };
        var alert = new Alert { Title = "Testalert", Source = "EDR", Status = "New", Timestamp = DateTime.UtcNow, Customer = customer };
        context.AddRange(ticket, alert);
        await context.SaveChangesAsync();
        return (ticket.Id, alert.Id);
    });

    private Task GrantAsync(TestAccount account, params string[] keys) => WithDatabaseAsync(async context =>
    {
        var user = await context.Users.Include(u => u.DirectPermissions).SingleAsync(u => u.Email == account.Email);
        foreach (var permission in await context.Permissions.Where(p => keys.Contains(p.Key)).ToListAsync())
        {
            user.DirectPermissions.Add(permission);
        }

        return await context.SaveChangesAsync();
    });

    private Task SetAccessAsync(TestAccount account, string customerName, AccessLevel level, DateTime? expiresAt = null) => WithDatabaseAsync(async context =>
    {
        var user = await context.Users.Include(u => u.TenantAccesses).SingleAsync(u => u.Email == account.Email);
        var customer = await context.Customers.SingleAsync(c => c.Name == customerName);
        var access = user.TenantAccesses.SingleOrDefault(t => t.CustomerId == customer.Id);
        if (access is null)
        {
            access = new TenantAccess { Customer = customer, GrantedAt = DateTime.UtcNow.AddDays(-2) };
            user.TenantAccesses.Add(access);
        }
        access.AccessLevel = level;
        access.ExpiresAt = expiresAt;
        return await context.SaveChangesAsync();
    });
}
