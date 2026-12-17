using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Tickets;

// Een ticket escaleren naar een hoger tier, met een verplichte reden (#127).
// Dat een lager tier het ticket daarna niet meer mag wijzigen, staat in
// RolesAndPermissionsScenarioTests.Scenario2_Analyst_CanEscalateOwnTierButNotChangeItAfterwards.
public sealed class EscalateTicketTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";

    [Fact]
    public async Task EscalationWithReason_RaisesTierAndLogsReasonNameAndTime()
    {
        var ticket = await AddTicketAsync();
        using var client = await SignInAsync(Erim);
        var before = DateTime.UtcNow;

        using var response = await EscalateAsync(client, ticket, new { reason = "  Mogelijk ransomware, tier 2 nodig  " });
        using var historyResponse = await client.GetAsync($"/api/tickets/{ticket}/history");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await ApiClient.JsonAsync(response);
        Assert.Equal(2, dto.GetProperty("tier").GetInt32());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, dto.GetProperty("assignedUserId").ValueKind);

        // De reden staat in de geschiedenis, zonder de spaties eromheen, met naam en tijdstip.
        const string expected = "Escalated from tier 1 to tier 2: Mogelijk ransomware, tier 2 nodig";
        var entry = Assert.Single(await HistoryAsync(ticket));
        Assert.Equal(expected, entry.Action);
        Assert.Equal((await UserAsync(Erim)).Id, entry.UserId);
        Assert.InRange(entry.Timestamp, before.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));

        // De timeline van het scherm toont dezelfde regel met de naam erbij.
        var shown = Assert.Single((await ApiClient.JsonAsync(historyResponse)).EnumerateArray());
        Assert.Equal(expected, shown.GetProperty("action").GetString());
        Assert.Equal(Erim.Name, shown.GetProperty("userName").GetString());

        var audit = Assert.Single(await AuditAsync(AuditActions.CaseEscalated));
        Assert.Equal("Tier 1 -> tier 2: Mogelijk ransomware, tier 2 nodig", audit.Details);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EscalationWithoutReason_IsRejected(string? reason)
    {
        var ticket = await AddTicketAsync();
        using var client = await SignInAsync(Erim);

        using var response = await EscalateAsync(client, ticket, new { reason });

        await AssertRejectedAsync(response, ticket);
        Assert.Contains("Enter a reason for the escalation.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task EscalationWithoutReasonField_IsRejected()
    {
        var ticket = await AddTicketAsync();
        using var client = await SignInAsync(Erim);

        using var response = await EscalateAsync(client, ticket, new { });

        await AssertRejectedAsync(response, ticket);
        Assert.Contains("Enter a reason for the escalation.", await response.Content.ReadAsStringAsync());
    }

    // Zonder body (zoals de oude frontend) weigert ASP.NET het verzoek al: er is geen JSON om te lezen.
    [Fact]
    public async Task EscalationWithoutBody_IsRejected()
    {
        var ticket = await AddTicketAsync();
        using var client = await SignInAsync(Erim);

        using var response = await EscalateAsync(client, ticket, null);

        await AssertRejectedAsync(response, ticket, HttpStatusCode.UnsupportedMediaType);
    }

    [Theory]
    [InlineData(500, HttpStatusCode.OK)]
    [InlineData(501, HttpStatusCode.BadRequest)]
    public async Task Reason_MayContainAtMost500Characters(int length, HttpStatusCode expected)
    {
        var ticket = await AddTicketAsync();
        using var client = await SignInAsync(Erim);

        using var response = await EscalateAsync(client, ticket, new { reason = new string('x', length) });

        Assert.Equal(expected, response.StatusCode);
    }

    private async Task AssertRejectedAsync(HttpResponseMessage response, int ticket,
        HttpStatusCode expected = HttpStatusCode.BadRequest)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(1, await WithDatabaseAsync(context => context.Tickets.Where(t => t.Id == ticket).Select(t => t.Tier).SingleAsync()));
        Assert.Empty(await HistoryAsync(ticket));
        Assert.Empty(await AuditAsync(AuditActions.CaseEscalated));
    }

    private static Task<HttpResponseMessage> EscalateAsync(ApiClient client, int ticket, object? body) =>
        client.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/escalate", body);

    private Task<List<TicketHistory>> HistoryAsync(int ticket) =>
        WithDatabaseAsync(context => context.TicketHistories.AsNoTracking().Where(h => h.TicketId == ticket).ToListAsync());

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
}
