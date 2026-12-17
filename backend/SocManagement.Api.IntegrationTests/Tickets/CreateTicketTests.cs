using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Tickets;

// Een case aanmaken vanaf het cases-scherm (#107).
public sealed class CreateTicketTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    [Fact]
    public async Task Analyst_CreatesTicketForOwnCustomerAndSeesItInTheList()
    {
        await GrantAsync(Permissions.Tickets.Create);
        using var analyst = await SignInAsync(Boran);

        using var created = await analyst.PostAsync("/api/tickets", new
        {
            title = "Phishingmail gemeld", description = "Telefonische melding", severity = "High", priority = "", customerId = await CustomerIdAsync(Alpha)
        });
        using var list = await analyst.GetAsync("/api/tickets");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var ticket = Assert.Single((await ApiClient.JsonAsync(list)).EnumerateArray());
        Assert.Equal("Phishingmail gemeld", ticket.GetProperty("title").GetString());
        Assert.Equal(TicketStatuses.New, ticket.GetProperty("status").GetString());
        Assert.Equal("High", ticket.GetProperty("priority").GetString());
        Assert.True(ticket.GetProperty("sla").GetProperty("response").GetProperty("isRunning").GetBoolean());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task TicketWithoutTitle_IsRejected(string title)
    {
        using var client = await SignInAsync(Erim);

        using var response = await client.PostAsync("/api/tickets", new { title, severity = "Low", customerId = await CustomerIdAsync(Alpha) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await WithDatabaseAsync(context => context.Tickets.CountAsync()));
    }

    [Fact]
    public async Task CustomersForNewTicket_AreOnlyCustomersWithFullAccess()
    {
        await GrantAsync(Permissions.Tickets.Create);
        await WithDatabaseAsync(async context =>
        {
            context.TenantAccesses.Add(new TenantAccess
            {
                User = await context.Users.SingleAsync(u => u.Email == Boran.Email),
                Customer = await context.Customers.SingleAsync(c => c.Name == Beta),
                AccessLevel = AccessLevel.ReadOnly,
                GrantedAt = DateTime.UtcNow
            });
            return await context.SaveChangesAsync();
        });
        using var analyst = await SignInAsync(Boran);
        using var administrator = await SignInAsync(Erim);

        Assert.Equal([Alpha], await CustomerNamesAsync(analyst));
        Assert.Equal([Alpha, Beta, "Test Energy Gamma"], await CustomerNamesAsync(administrator));
    }

    [Fact]
    public async Task CustomersForNewTicket_RequiresPermissionToCreate()
    {
        using var analyst = await SignInAsync(Boran);

        using var response = await analyst.GetAsync("/api/tickets/customers");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task<string[]> CustomerNamesAsync(ApiClient client)
    {
        using var response = await client.GetAsync("/api/tickets/customers");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).EnumerateArray().Select(customer => customer.GetProperty("name").GetString()!).ToArray();
    }

    private Task<int> CustomerIdAsync(string name) =>
        WithDatabaseAsync(context => context.Customers.Where(c => c.Name == name).Select(c => c.Id).SingleAsync());

    private Task GrantAsync(string permissionKey) => WithDatabaseAsync(async context =>
    {
        var role = await context.Roles.Include(r => r.Permissions).SingleAsync(r => r.Key == nameof(UserRole.Tier2));
        role.Permissions.Add(await context.Permissions.SingleAsync(p => p.Key == permissionKey));
        return await context.SaveChangesAsync();
    });
}
