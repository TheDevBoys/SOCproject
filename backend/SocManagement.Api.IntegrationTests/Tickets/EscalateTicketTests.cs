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
    private const string Beta = "Test Care Beta";
    private const string Escalated = "Escalated from tier 1 to tier 2";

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

        // De reden staat apart in de geschiedenis (#162), zonder de spaties eromheen, met naam en tijdstip.
        const string expected = "Escalated from tier 1 to tier 2: Mogelijk ransomware, tier 2 nodig";
        var entry = Assert.Single(await HistoryAsync(ticket));
        Assert.Equal((Escalated, "Mogelijk ransomware, tier 2 nodig"), (entry.Action, entry.Reason));
        Assert.Equal((await UserAsync(Erim)).Id, entry.UserId);
        Assert.InRange(entry.Timestamp, before.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));

        // Een medewerker ziet in de timeline de regel met de reden en de naam erbij.
        var shown = Assert.Single((await ApiClient.JsonAsync(historyResponse)).EnumerateArray());
        Assert.Equal(expected, shown.GetProperty("action").GetString());
        Assert.Equal(Erim.Name, shown.GetProperty("userName").GetString());

        var audit = Assert.Single(await AuditAsync(AuditActions.CaseEscalated));
        Assert.Equal("Tier 1 -> tier 2: Mogelijk ransomware, tier 2 nodig", audit.Details);
    }

    // De reden is intern: een klantgebruiker ziet alleen dat er geëscaleerd is (#162).
    [Fact]
    public async Task CustomerUser_SeesEscalationWithoutReason()
    {
        var ticket = await AddTicketAsync(Beta);
        await AddEscalationAsync(ticket, "Klant reageert traag, tier 2 moet het overnemen");
        using var customer = await SignInAsync(Mesto);

        using var response = await customer.GetAsync($"/api/tickets/{ticket}/history");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var shown = Assert.Single((await ApiClient.JsonAsync(response)).EnumerateArray());
        Assert.Equal(Escalated, shown.GetProperty("action").GetString());
        Assert.DoesNotContain("traag", await response.Content.ReadAsStringAsync());
    }

    // De SOC-rapportage telt escalaties aan de hand van de regel zonder reden.
    [Fact]
    public async Task Escalation_IsCountedInTheReport()
    {
        var ticket = await AddTicketAsync();
        using var client = await SignInAsync(Erim);

        using var escalated = await EscalateAsync(client, ticket, new { reason = "Mogelijk ransomware" });
        using var report = await client.GetAsync("/api/reports?period=7");

        Assert.Equal(HttpStatusCode.OK, escalated.StatusCode);
        Assert.Equal(HttpStatusCode.OK, report.StatusCode);
        Assert.Equal(1, (await ApiClient.JsonAsync(report)).GetProperty("cases").GetProperty("escalationsToTier2").GetInt32());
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

    private Task<int> AddTicketAsync(string customer = Alpha) => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = "Testticket", Description = "Testticket", Status = TicketStatuses.New, Priority = "Low", Tier = 1,
            CreatedAt = DateTime.UtcNow, Customer = await context.Customers.SingleAsync(c => c.Name == customer)
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });

    private Task AddEscalationAsync(int ticket, string reason) => WithDatabaseAsync(async context =>
    {
        context.TicketHistories.Add(new TicketHistory
        {
            TicketId = ticket, Action = Escalated, Reason = reason, Timestamp = DateTime.UtcNow,
            UserId = (await context.Users.SingleAsync(u => u.Email == Erim.Email)).Id
        });
        await context.SaveChangesAsync();
        return true;
    });
}
