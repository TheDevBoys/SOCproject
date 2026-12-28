using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.Models;
using UglyToad.PdfPig;

namespace SocManagement.Api.IntegrationTests.Tickets;

public sealed class TicketExportTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    [Fact]
    public async Task Csv_ContainsOnlyTicketsOfOwnCustomers()
    {
        var alpha = await AddTicketAsync(Alpha, "Phishing bij Alpha");
        var beta = await AddTicketAsync(Beta, "Malware bij Beta");
        using var client = await SignInAsync(Boran);

        using var response = await client.GetAsync("/api/tickets/export");
        var csv = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains($"CASE-{alpha:D4}", csv);
        Assert.Contains("Phishing bij Alpha", csv);
        Assert.DoesNotContain($"CASE-{beta:D4}", csv);
        Assert.DoesNotContain("Malware bij Beta", csv);

        var audit = Assert.Single(await AuditAsync(AuditActions.CasesExported));
        Assert.Equal("1 cases exported as CSV", audit.Details);
    }

    [Fact]
    public async Task Csv_ForCustomerUser_ContainsOnlyOwnCustomer()
    {
        var alpha = await AddTicketAsync(Alpha, "Phishing bij Alpha");
        var beta = await AddTicketAsync(Beta, "Malware bij Beta");
        using var client = await SignInAsync(Mesto);

        using var response = await client.GetAsync("/api/tickets/export");
        var csv = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"CASE-{beta:D4}", csv);
        Assert.DoesNotContain($"CASE-{alpha:D4}", csv);
        Assert.DoesNotContain(Alpha, csv);
    }

    [Fact]
    public async Task Csv_UsesTheSameFiltersAsTheList()
    {
        await AddTicketAsync(Alpha, "Alpha");
        var beta = await AddTicketAsync(Beta, "Beta");
        using var client = await SignInAsync(Erim);

        using var response = await client.GetAsync($"/api/tickets/export?customerId={await CustomerIdAsync(Beta)}");
        var lines = (await response.Content.ReadAsStringAsync()).Trim().Split('\n');

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith($"\"CASE-{beta:D4}\"", lines[1]);
    }

    [Fact]
    public async Task Csv_ForCustomerWithoutAccess_Returns403()
    {
        await AddTicketAsync(Beta, "Beta");
        using var client = await SignInAsync(Boran);

        using var response = await client.GetAsync($"/api/tickets/export?customerId={await CustomerIdAsync(Beta)}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await AuditAsync(AuditActions.CasesExported));
    }

    [Fact]
    public async Task Pdf_ContainsTicketAlertsAndHistory()
    {
        var ticket = await AddTicketAsync(Alpha, "Ransomware bij Alpha");
        await AddAlertAsync(ticket, "Mass file encryption");
        await AddHistoryAsync(ticket, "Status changed from New to Open");
        using var client = await SignInAsync(Boran);

        using var response = await client.GetAsync($"/api/tickets/{ticket}/export");
        var text = await PdfTextAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"CASE-{ticket:D4}.pdf", response.Content.Headers.ContentDisposition?.FileName);
        Assert.Contains("Ransomware bij Alpha", text);
        Assert.Contains("Mass file encryption", text);
        Assert.Contains("Status changed from New to Open", text);

        var audit = Assert.Single(await AuditAsync(AuditActions.CaseExported));
        Assert.Equal($"CASE-{ticket:D4}", audit.TargetName);
    }

    [Fact]
    public async Task Pdf_ForCustomerUser_HasNoAlertsAndNoInternalMessages()
    {
        var ticket = await AddTicketAsync(Beta, "Malware bij Beta");
        await AddAlertAsync(ticket, "Mass file encryption");
        await AddHistoryAsync(ticket, "Status changed from New to Open");
        await AddHistoryAsync(ticket, "Internal message posted");
        using var client = await SignInAsync(Mesto);

        using var response = await client.GetAsync($"/api/tickets/{ticket}/export");
        var text = await PdfTextAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Malware bij Beta", text);
        Assert.Contains("Status changed from New to Open", text);
        Assert.DoesNotContain("Mass file encryption", text);
        Assert.DoesNotContain("Internal message posted", text);
    }

    // De reden van een escalatie is intern (#162): wel in de export voor medewerkers, niet voor de klant.
    [Fact]
    public async Task Pdf_ShowsEscalationReasonOnlyToStaff()
    {
        var ticket = await AddTicketAsync(Beta, "Malware bij Beta");
        await AddHistoryAsync(ticket, "Escalated from tier 1 to tier 2", "Klant reageert traag");
        using var customer = await SignInAsync(Mesto);
        using var staff = await SignInAsync(Erim);

        var customerText = await PdfTextAsync(await customer.GetAsync($"/api/tickets/{ticket}/export"));
        var staffText = await PdfTextAsync(await staff.GetAsync($"/api/tickets/{ticket}/export"));

        Assert.Contains("Escalated from tier 1 to tier 2", customerText);
        Assert.DoesNotContain("traag", customerText);
        Assert.Contains("Klant reageert traag", staffText);
    }

    [Fact]
    public async Task Pdf_ForTicketOfCustomerWithoutAccess_Returns404()
    {
        // 404 en geen 403: net als GET /api/tickets/{id} mag de export niet verraden dat het ticket bestaat.
        var ticket = await AddTicketAsync(Beta, "Malware bij Beta");
        using var client = await SignInAsync(Boran);

        using var response = await client.GetAsync($"/api/tickets/{ticket}/export");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Empty(await AuditAsync(AuditActions.CaseExported));
    }

    [Fact]
    public async Task Pdf_ForUnknownTicket_Returns404()
    {
        using var client = await SignInAsync(Erim);

        using var response = await client.GetAsync("/api/tickets/999999/export");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<string> PdfTextAsync(HttpResponseMessage response)
    {
        using var pdf = PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
        return string.Join(" ", pdf.GetPages().Select(page => page.Text));
    }

    private Task<int> CustomerIdAsync(string name) =>
        WithDatabaseAsync(context => context.Customers.Where(c => c.Name == name).Select(c => c.Id).SingleAsync());

    private Task<int> AddTicketAsync(string customer, string title) => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = title, Description = title, Status = TicketStatuses.New, Priority = "Low", Tier = 1,
            CreatedAt = DateTime.UtcNow, Customer = await context.Customers.SingleAsync(c => c.Name == customer)
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });

    private Task<int> AddAlertAsync(int ticket, string title) => WithDatabaseAsync(async context =>
    {
        var parent = await context.Tickets.SingleAsync(t => t.Id == ticket);
        var alert = new Alert
        {
            Title = title, Source = "EDR", Status = "Linked", Timestamp = DateTime.UtcNow,
            CustomerId = parent.CustomerId, TicketId = ticket
        };
        context.Alerts.Add(alert);
        await context.SaveChangesAsync();
        return alert.Id;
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
}
