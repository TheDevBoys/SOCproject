using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.IntegrationTests.Retention;

// Dataretentie (#91): de taak die de achtergronddienst elke run uitvoert, met de standaard bewaarbeleiden:
// gesloten cases volgen de bewaartermijn van de klant, false positives 30 dagen, bewijs het label per bestand.
public sealed class RetentionCleanupTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";

    [Theory]
    [InlineData(30)]
    [InlineData(90)]
    public async Task ExpiredCase_IsDeletedWithEverythingInIt(int days)
    {
        await SetCustomerRetentionAsync(days);
        var expired = await AddClosedCaseAsync(closedDaysAgo: days + 1);
        var linkedAlert = await AddAlertAsync(expired, "Closed", closedDaysAgo: days + 1);
        await AddHistoryAsync(expired);
        await AddEvidenceAsync(expired, retentionDays: days);

        var result = await RunAsync();

        Assert.Equal((true, 1, 1, 1), (result.LockAcquired, result.Cases, result.LinkedAlerts, result.EvidenceFiles));
        await WithDatabaseAsync(async context =>
        {
            Assert.False(await context.Tickets.AnyAsync(t => t.Id == expired));
            Assert.False(await context.Alerts.AnyAsync(a => a.Id == linkedAlert));
            Assert.False(await context.Observables.AnyAsync());
            Assert.False(await context.TicketHistories.AnyAsync(h => h.TicketId == expired));
            Assert.False(await context.EvidenceFiles.AnyAsync(e => e.TicketId == expired));
            return true;
        });
        var audit = await AuditAsync(AuditActions.RetentionCleanupCompleted);
        Assert.Contains(audit, entry => entry.CustomerId != null && entry.Details!.Contains("Deleted 1 closed cases"));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(90)]
    public async Task CaseWithinTheTerm_Stays(int days)
    {
        await SetCustomerRetentionAsync(days);
        var recent = await AddClosedCaseAsync(closedDaysAgo: days - 1);
        await AddEvidenceAsync(recent, retentionDays: days);

        var result = await RunAsync();

        Assert.Equal((0, 0), (result.Cases, result.EvidenceFiles));
        Assert.True(await WithDatabaseAsync(context => context.Tickets.AnyAsync(t => t.Id == recent)));
        Assert.True(await WithDatabaseAsync(context => context.EvidenceFiles.AnyAsync(e => e.TicketId == recent)));
    }

    // Alleen gesloten cases tellen, en een legal hold gaat altijd voor.
    [Fact]
    public async Task OpenCaseAndCaseOnLegalHold_Stay()
    {
        await SetCustomerRetentionAsync(30);
        var open = await AddCaseAsync(TicketStatuses.Open, closedDaysAgo: null, createdDaysAgo: 400);
        var onHold = await AddClosedCaseAsync(closedDaysAgo: 100, legalHold: true);

        var result = await RunAsync();

        Assert.Equal(0, result.Cases);
        Assert.Equal(2, await WithDatabaseAsync(context => context.Tickets.CountAsync(t => t.Id == open || t.Id == onHold)));
    }

    [Fact]
    public async Task FalsePositiveAlert_IsDeletedAfter30Days()
    {
        var expired = await AddAlertAsync(ticket: null, "FalsePositive", closedDaysAgo: 31);
        var recent = await AddAlertAsync(ticket: null, "FalsePositive", closedDaysAgo: 29);
        var otherStatus = await AddAlertAsync(ticket: null, "Closed", closedDaysAgo: 400);

        var result = await RunAsync();

        Assert.Equal(1, result.FalsePositiveAlerts);
        var left = await WithDatabaseAsync(context => context.Alerts.Select(a => a.Id).ToListAsync());
        Assert.Equal([recent, otherStatus], left.Order());
        Assert.DoesNotContain(expired, left);
    }

    // Bewijs met label 30 dagen verdwijnt eerder dan de case zelf (90 dagen).
    [Fact]
    public async Task EvidenceWith30DayLabel_IsDeletedBeforeTheCase()
    {
        await SetCustomerRetentionAsync(90);
        var ticket = await AddClosedCaseAsync(closedDaysAgo: 40);
        var shortFile = await AddEvidenceAsync(ticket, retentionDays: 30);
        var longFile = await AddEvidenceAsync(ticket, retentionDays: 90);

        var result = await RunAsync();

        Assert.Equal((0, 1), (result.Cases, result.EvidenceFiles));
        var left = await WithDatabaseAsync(context => context.EvidenceFiles.Where(e => e.TicketId == ticket).Select(e => e.Id).ToListAsync());
        Assert.Equal([longFile], left);
        Assert.DoesNotContain(shortFile, left);
    }

    private async Task<RetentionRunResult> RunAsync()
    {
        using var scope = Api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IRetentionService>().RunAsync();
    }

    private Task SetCustomerRetentionAsync(int days) => WithDatabaseAsync(async context =>
    {
        var customer = await context.Customers.SingleAsync(c => c.Name == Alpha);
        customer.RetentionDays = days;
        return await context.SaveChangesAsync();
    });

    private Task<int> AddClosedCaseAsync(int closedDaysAgo, bool legalHold = false) =>
        AddCaseAsync(TicketStatuses.Closed, closedDaysAgo, closedDaysAgo + 5, legalHold);

    private Task<int> AddCaseAsync(string status, int? closedDaysAgo, int createdDaysAgo, bool legalHold = false) =>
        WithDatabaseAsync(async context =>
        {
            var now = DateTime.UtcNow;
            var ticket = new Ticket
            {
                Title = "Retentiecase", Description = "Retentiecase", Status = status, Priority = "Low", Tier = 1,
                CreatedAt = now.AddDays(-createdDaysAgo),
                ClosedAt = closedDaysAgo is int days ? now.AddDays(-days) : null,
                LegalHoldSince = legalHold ? now.AddDays(-10) : null,
                LegalHoldReason = legalHold ? "Lopend onderzoek" : null,
                Customer = await context.Customers.SingleAsync(c => c.Name == Alpha)
            };
            context.Tickets.Add(ticket);
            await context.SaveChangesAsync();
            return ticket.Id;
        });

    private Task<int> AddAlertAsync(int? ticket, string status, int closedDaysAgo) => WithDatabaseAsync(async context =>
    {
        var now = DateTime.UtcNow;
        var alert = new Alert
        {
            Source = "SIEM", Title = "Retentiealert", Severity = Severity.Low, Status = status,
            Timestamp = now.AddDays(-closedDaysAgo - 1), ClosedAt = now.AddDays(-closedDaysAgo), TicketId = ticket,
            Customer = await context.Customers.SingleAsync(c => c.Name == Alpha),
            Observables = { new Observable { Type = "IP address", Value = "192.0.2.1", Verdict = "Unknown", CreatedAt = now } }
        };
        context.Alerts.Add(alert);
        await context.SaveChangesAsync();
        return alert.Id;
    });

    private async Task AddHistoryAsync(int ticket)
    {
        var user = await UserAsync(Erim);
        await WithDatabaseAsync(context =>
        {
            context.TicketHistories.Add(new TicketHistory { TicketId = ticket, UserId = user.Id, Action = "Status changed to Closed", Timestamp = DateTime.UtcNow.AddDays(-100) });
            return context.SaveChangesAsync();
        });
    }

    private async Task<int> AddEvidenceAsync(int ticket, int retentionDays)
    {
        var user = await UserAsync(Erim);
        return await WithDatabaseAsync(async context =>
        {
            var file = new EvidenceFile
            {
                FileName = "log.txt", ContentType = "text/plain", SizeBytes = 3, Content = "log"u8.ToArray(),
                RetentionDays = retentionDays, UploadedAt = DateTime.UtcNow.AddDays(-100), UploadedById = user.Id, TicketId = ticket
            };
            context.EvidenceFiles.Add(file);
            await context.SaveChangesAsync();
            return file.Id;
        });
    }
}
