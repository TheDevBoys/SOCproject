using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;
using UglyToad.PdfPig;

namespace SocManagement.Api.IntegrationTests.Tickets;

public sealed class IncidentReportTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    [Fact]
    public async Task Create_ForClosedCase_SavesReportHistoryAndAudit()
    {
        var ticket = await AddTicketAsync(Alpha, TicketStatuses.Closed);
        using var client = await SignInAsync(Boran);

        using var response = await CreateAsync(client, ticket, "  Phishing mail was blocked.  ", "  Train the finance team.  ");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var report = Assert.Single(await ReportsAsync());
        Assert.Equal((ticket, "Phishing mail was blocked.", "Train the finance team."), (report.TicketId, report.Summary, report.Recommendations));
        Assert.Equal((await UserAsync(Boran)).Id, report.CreatedById);

        var history = Assert.Single(await WithDatabaseAsync(context => context.TicketHistories.Where(h => h.TicketId == ticket).ToListAsync()));
        Assert.Equal("Incident report created", history.Action);

        var audit = Assert.Single(await AuditAsync(AuditActions.CaseReportCreated));
        Assert.Equal($"CASE-{ticket:D4}", audit.TargetName);

        using var detail = await client.GetAsync($"/api/tickets/{ticket}");
        Assert.True((await ApiClient.JsonAsync(detail)).GetProperty("hasReport").GetBoolean());
    }

    [Theory]
    [InlineData(TicketStatuses.New)]
    [InlineData(TicketStatuses.Open)]
    [InlineData(TicketStatuses.Resolved)]
    public async Task Create_ForCaseThatIsNotClosed_Returns409(string status)
    {
        var ticket = await AddTicketAsync(Alpha, status);
        using var client = await SignInAsync(Boran);

        using var response = await CreateAsync(client, ticket, "Summary");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(await ReportsAsync());
    }

    [Fact]
    public async Task Create_SecondReport_Returns409()
    {
        var ticket = await AddTicketAsync(Alpha, TicketStatuses.Closed);
        using var client = await SignInAsync(Boran);

        using var first = await CreateAsync(client, ticket, "First summary");
        using var second = await CreateAsync(client, ticket, "Second summary");

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("First summary", Assert.Single(await ReportsAsync()).Summary);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_WithoutSummary_Returns400(string summary)
    {
        var ticket = await AddTicketAsync(Alpha, TicketStatuses.Closed);
        using var client = await SignInAsync(Boran);

        using var response = await CreateAsync(client, ticket, summary);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await ReportsAsync());
    }

    [Fact]
    public async Task Create_ByCustomerUser_Returns403()
    {
        var ticket = await AddTicketAsync(Beta, TicketStatuses.Closed);
        using var client = await SignInAsync(Mesto);

        using var response = await CreateAsync(client, ticket, "Summary");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await ReportsAsync());
    }

    [Fact]
    public async Task Create_WithReadOnlyAccess_Returns403()
    {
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
        var ticket = await AddTicketAsync(Beta, TicketStatuses.Closed);
        using var client = await SignInAsync(Boran);

        using var response = await CreateAsync(client, ticket, "Summary");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await ReportsAsync());
    }

    [Fact]
    public async Task Create_ForCaseOfCustomerWithoutAccess_Returns404()
    {
        var ticket = await AddTicketAsync(Beta, TicketStatuses.Closed);
        using var client = await SignInAsync(Boran);

        using var response = await CreateAsync(client, ticket, "Summary");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await ReportsAsync());
    }

    [Fact]
    public async Task Download_ContainsSummaryRecommendationsAndTimeline()
    {
        var ticket = await AddTicketAsync(Alpha, TicketStatuses.Closed);
        using var client = await SignInAsync(Boran);
        using var created = await CreateAsync(client, ticket, "Phishing mail was blocked.", "Train the finance team.");

        using var response = await client.GetAsync($"/api/tickets/{ticket}/report");
        var text = await PdfTextAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"CASE-{ticket:D4}-report.pdf", response.Content.Headers.ContentDisposition?.FileName);
        Assert.Contains("Incident report", text);
        Assert.Contains("Report case", text);
        Assert.Contains("Phishing mail was blocked.", text);
        Assert.Contains("Train the finance team.", text);
        Assert.Contains("Incident report created", text);
        Assert.Single(await AuditAsync(AuditActions.CaseReportDownloaded));
    }

    [Fact]
    public async Task Download_ForCustomerUser_ShowsOwnReportWithoutInternalMessages()
    {
        var ticket = await AddTicketAsync(Beta, TicketStatuses.Closed);
        await AddHistoryAsync(ticket, "Internal message posted");
        await AddReportAsync(ticket, "Malware was removed.");
        using var client = await SignInAsync(Mesto);

        using var response = await client.GetAsync($"/api/tickets/{ticket}/report");
        var text = await PdfTextAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Malware was removed.", text);
        Assert.DoesNotContain("Internal message posted", text);
    }

    // De reden van een escalatie is intern (#162): wel in het rapport voor medewerkers, niet voor de klant.
    [Fact]
    public async Task Download_ShowsEscalationReasonOnlyToStaff()
    {
        var ticket = await AddTicketAsync(Beta, TicketStatuses.Closed);
        await AddHistoryAsync(ticket, "Escalated from tier 1 to tier 2", "Klant reageert traag");
        await AddReportAsync(ticket, "Malware was removed.");
        using var customer = await SignInAsync(Mesto);
        using var staff = await SignInAsync(Erim);

        var customerText = await PdfTextAsync(await customer.GetAsync($"/api/tickets/{ticket}/report"));
        var staffText = await PdfTextAsync(await staff.GetAsync($"/api/tickets/{ticket}/report"));

        Assert.Contains("Escalated from tier 1 to tier 2", customerText);
        Assert.DoesNotContain("traag", customerText);
        Assert.Contains("Klant reageert traag", staffText);
    }

    [Fact]
    public async Task Download_ForCaseOfOtherCustomer_Returns404()
    {
        var ticket = await AddTicketAsync(Alpha, TicketStatuses.Closed);
        await AddReportAsync(ticket, "Summary");
        using var client = await SignInAsync(Mesto);

        using var response = await client.GetAsync($"/api/tickets/{ticket}/report");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await AuditAsync(AuditActions.CaseReportDownloaded));
    }

    [Fact]
    public async Task Download_WithoutReport_Returns404()
    {
        var ticket = await AddTicketAsync(Alpha, TicketStatuses.Closed);
        using var client = await SignInAsync(Boran);

        using var response = await client.GetAsync($"/api/tickets/{ticket}/report");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static Task<HttpResponseMessage> CreateAsync(ApiClient client, int ticket, string summary, string? recommendations = null) =>
        client.PostAsync($"/api/tickets/{ticket}/report", new { summary, recommendations });

    private static async Task<string> PdfTextAsync(HttpResponseMessage response)
    {
        using var pdf = PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
        return string.Join(" ", pdf.GetPages().Select(page => page.Text));
    }

    private Task<List<IncidentReport>> ReportsAsync() =>
        WithDatabaseAsync(context => context.IncidentReports.AsNoTracking().ToListAsync());

    private Task<int> AddTicketAsync(string customer, string status) => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = "Report case", Description = "Report case", Status = status, Priority = "Low", Tier = 1,
            CreatedAt = DateTime.UtcNow.AddHours(-2),
            ClosedAt = status == TicketStatuses.Closed ? DateTime.UtcNow : null,
            Customer = await context.Customers.SingleAsync(c => c.Name == customer)
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });

    private Task<int> AddHistoryAsync(int ticket, string action, string? reason = null) => WithDatabaseAsync(async context =>
    {
        var history = new TicketHistory
        {
            TicketId = ticket, Action = action, Reason = reason, Timestamp = DateTime.UtcNow,
            UserId = (await context.Users.SingleAsync(u => u.Email == Erim.Email)).Id
        };
        context.TicketHistories.Add(history);
        await context.SaveChangesAsync();
        return history.Id;
    });

    private Task<int> AddReportAsync(int ticket, string summary) => WithDatabaseAsync(async context =>
    {
        var report = new IncidentReport
        {
            TicketId = ticket, Summary = summary, CreatedAt = DateTime.UtcNow,
            CreatedById = (await context.Users.SingleAsync(u => u.Email == Erim.Email)).Id
        };
        context.IncidentReports.Add(report);
        await context.SaveChangesAsync();
        return report.Id;
    });
}
