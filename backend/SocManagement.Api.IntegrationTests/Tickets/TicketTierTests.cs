using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Tickets;

// De prioriteit bepaalt op welke tier een nieuw ticket begint (standaard-SLA, "Prioriteitsniveaus").
public sealed class TicketTierTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";

    [Theory]
    [InlineData("Low", 1)]
    [InlineData("Medium", 1)]
    [InlineData("High", 2)]
    [InlineData("Critical", 3)]
    public async Task NewTicket_StartsOnTheTierOfItsPriority(string level, int tier)
    {
        using var administrator = await SignInAsync(Erim);
        var alert = await AddAlertAsync(Enum.Parse<Severity>(level));

        // De prioriteit telt, niet de ernst.
        using var created = await CreateAsync(administrator, priority: level, severity: "Low");
        using var promoted = await administrator.PostAsync($"/api/alerts/{alert}/promote");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, promoted.StatusCode);
        Assert.Equal([tier, tier], await WithDatabaseAsync(context => context.Tickets.Select(ticket => ticket.Tier).ToListAsync()));
    }

    [Theory]
    [InlineData(Severity.High)]
    [InlineData(Severity.Critical)]
    public async Task Tier1_CanViewButNotHandleHighAndCriticalTickets(Severity severity)
    {
        var alert = await AddAlertAsync(severity);
        using var analyst = await SignInTier1Async();
        using var promoted = await analyst.PostAsync($"/api/alerts/{alert}/promote");
        var ticket = (await ApiClient.JsonAsync(promoted)).GetProperty("ticketId").GetInt32();

        using var view = await analyst.GetAsync($"/api/tickets/{ticket}");
        using var change = await analyst.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/status", new { status = TicketStatuses.Open });

        Assert.Equal(HttpStatusCode.OK, view.StatusCode);
        Assert.False((await ApiClient.JsonAsync(view)).GetProperty("canModify").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, change.StatusCode);
    }

    [Theory]
    [InlineData("High", HttpStatusCode.Created)]
    [InlineData("Critical", HttpStatusCode.BadRequest)]
    public async Task NewTicket_CanOnlyBeAssignedToSomeoneOfItsTier(string priority, HttpStatusCode expected)
    {
        using var administrator = await SignInAsync(Erim);

        // Boran is Tier 2.
        using var response = await CreateAsync(administrator, priority, "Low", (await UserAsync(Boran)).Id);

        Assert.Equal(expected, response.StatusCode);
    }

    private async Task<HttpResponseMessage> CreateAsync(ApiClient client, string priority, string severity, Guid? assignedUserId = null)
    {
        var customerId = await WithDatabaseAsync(context => context.Customers.Where(c => c.Name == Alpha).Select(c => c.Id).SingleAsync());
        return await client.PostAsync("/api/tickets", new { title = "Testticket", severity, priority, customerId, assignedUserId });
    }

    private Task<int> AddAlertAsync(Severity severity) => WithDatabaseAsync(async context =>
    {
        var alert = new Alert
        {
            Title = "Testalert", Source = "SIEM", Severity = severity, Status = "New", Timestamp = DateTime.UtcNow,
            Customer = await context.Customers.SingleAsync(c => c.Name == Alpha)
        };
        context.Alerts.Add(alert);
        await context.SaveChangesAsync();
        return alert.Id;
    });

    // Yannick is Tier 1, met volledige toegang tot Alpha en het recht om alerts en tickets te behandelen.
    private async Task<ApiClient> SignInTier1Async()
    {
        string[] keys = [Permissions.Tickets.Read, Permissions.Tickets.Update, Permissions.Alerts.Triage];
        await WithDatabaseAsync(async context =>
        {
            var user = await context.Users.Include(u => u.TenantAccesses).Include(u => u.DirectPermissions).SingleAsync(u => u.Email == Yannick.Email);
            user.MfaEnabled = false;
            user.DirectPermissions = await context.Permissions.Where(p => keys.Contains(p.Key)).ToListAsync();
            user.TenantAccesses.Add(new TenantAccess
            {
                Customer = await context.Customers.SingleAsync(c => c.Name == Alpha), AccessLevel = AccessLevel.FullAccess, GrantedAt = DateTime.UtcNow
            });
            return await context.SaveChangesAsync();
        });
        return await SignInAsync(Yannick with { MfaEnabled = false });
    }
}
