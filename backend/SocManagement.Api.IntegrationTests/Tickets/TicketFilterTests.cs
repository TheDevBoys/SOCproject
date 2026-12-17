using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Tickets;

// Tickets ophalen met filters en "aan mij toegewezen" (#110).
public sealed class TicketFilterTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    private static readonly DateTime Day = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Tickets_AreSortedByPriorityWithCriticalFirst()
    {
        var low = await AddTicketAsync(priority: "Low", createdAt: Day.AddDays(-2));
        var critical = await AddTicketAsync(priority: "Critical", createdAt: Day);
        var medium = await AddTicketAsync(priority: "Medium", createdAt: Day.AddDays(-1));
        var high = await AddTicketAsync(priority: "High", createdAt: Day);
        using var client = await SignInAsync(Erim);

        Assert.Equal([critical, high, medium, low], await TicketIdsAsync(client, ""));
    }

    [Fact]
    public async Task CustomerFilter_ReturnsOnlyTicketsOfThatCustomer()
    {
        await AddTicketAsync(Alpha);
        var beta = await AddTicketAsync(Beta);
        using var client = await SignInAsync(Erim);

        Assert.Equal([beta], await TicketIdsAsync(client, $"?customerId={await CustomerIdAsync(Beta)}"));
    }

    [Fact]
    public async Task StatusFilter_ReturnsOnlyTicketsWithThatStatus()
    {
        await AddTicketAsync(status: TicketStatuses.Open);
        var waiting = await AddTicketAsync(status: TicketStatuses.WaitingOnCustomer);
        using var client = await SignInAsync(Erim);

        Assert.Equal([waiting], await TicketIdsAsync(client, "?status=Waiting%20on%20customer"));
    }

    [Fact]
    public async Task PriorityFilter_ReturnsOnlyTicketsWithThatPriority()
    {
        await AddTicketAsync(priority: "Low");
        var high = await AddTicketAsync(priority: "High");
        using var client = await SignInAsync(Erim);

        Assert.Equal([high], await TicketIdsAsync(client, "?priority=High"));
    }

    [Fact]
    public async Task DateFilter_ReturnsOnlyTicketsCreatedInThatPeriod()
    {
        var before = await AddTicketAsync(createdAt: Day.AddDays(-1));
        var inside = await AddTicketAsync(createdAt: Day);
        var after = await AddTicketAsync(createdAt: Day.AddDays(1));
        using var client = await SignInAsync(Erim);

        Assert.Equal([inside], await TicketIdsAsync(client, "?from=2026-12-10T00:00:00Z&to=2026-12-10T23:59:59Z"));
        Assert.Equal([inside, after], await TicketIdsAsync(client, "?from=2026-12-10T12:00:00Z"));
        Assert.Equal([before, inside], await TicketIdsAsync(client, "?to=2026-12-10T12:00:00Z"));
    }

    [Fact]
    public async Task AssignedToMe_ReturnsOnlyOwnTickets()
    {
        await AddTicketAsync();
        await AddTicketAsync(owner: Erim);
        var own = await AddTicketAsync(owner: Boran);
        using var analyst = await SignInAsync(Boran);

        Assert.Equal([own], await TicketIdsAsync(analyst, "?assignedToMe=true"));
        Assert.Equal(3, (await TicketIdsAsync(analyst, "?assignedToMe=false")).Length);
    }

    [Fact]
    public async Task Filters_CanBeCombined()
    {
        await AddTicketAsync(priority: "High");
        await AddTicketAsync(priority: "Low", owner: Boran);
        await AddTicketAsync(priority: "High", owner: Boran, status: TicketStatuses.Closed);
        var match = await AddTicketAsync(priority: "High", owner: Boran);
        using var analyst = await SignInAsync(Boran);

        Assert.Equal([match], await TicketIdsAsync(analyst, "?assignedToMe=true&priority=High&status=New"));
    }

    [Theory]
    [InlineData("status=Onbekend")]
    [InlineData("priority=Urgent")]
    [InlineData("customerId=abc")]
    [InlineData("from=gisteren")]
    [InlineData("from=2026-12-11T00:00:00Z&to=2026-12-10T00:00:00Z")]
    public async Task InvalidFilter_IsRejected(string query)
    {
        using var client = await SignInAsync(Erim);

        using var response = await client.GetAsync($"/api/tickets?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<int[]> TicketIdsAsync(ApiClient client, string query)
    {
        using var response = await client.GetAsync($"/api/tickets{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).EnumerateArray().Select(ticket => ticket.GetProperty("id").GetInt32()).ToArray();
    }

    private Task<int> CustomerIdAsync(string name) =>
        WithDatabaseAsync(context => context.Customers.Where(c => c.Name == name).Select(c => c.Id).SingleAsync());

    private Task<int> AddTicketAsync(string customer = Alpha, string status = TicketStatuses.New, string priority = "Low",
        DateTime? createdAt = null, TestAccount? owner = null) => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = "Testticket", Description = "Testticket", Status = status, Priority = priority, CreatedAt = createdAt ?? Day,
            Customer = await context.Customers.SingleAsync(c => c.Name == customer),
            AssignedUser = owner is null ? null : await context.Users.SingleAsync(u => u.Email == owner.Email)
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });
}
