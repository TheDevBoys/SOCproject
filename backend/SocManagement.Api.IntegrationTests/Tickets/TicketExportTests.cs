using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.Models;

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
    public async Task Csv_UsesTheFilters()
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
    public async Task Pdf_ReturnsFileAndIsWrittenToAuditLog()
    {
        var ticket = await AddTicketAsync(Alpha, "Ransomware bij Alpha");
        await AddAlertAsync(ticket, "Mass file encryption");
        await AddHistoryAsync(ticket, "Status changed from New to Open");
        using var client = await SignInAsync(Boran);

        using var response = await client.GetAsync($"/api/tickets/{ticket}/export");
        var pdf = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"CASE-{ticket:D4}.pdf", response.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));

        var audit = Assert.Single(await AuditAsync(AuditActions.CaseExported));
        Assert.Equal($"CASE-{ticket:D4}", audit.TargetName);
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

    private Task<int> AddHistoryAsync(int ticket, string action) => WithDatabaseAsync(async context =>
    {
        var history = new TicketHistory
        {
            TicketId = ticket, Action = action, Timestamp = DateTime.UtcNow,
            UserId = (await context.Users.SingleAsync(u => u.Email == Erim.Email)).Id
        };
        context.TicketHistories.Add(history);
        await context.SaveChangesAsync();
        return history.Id;
    });
}
