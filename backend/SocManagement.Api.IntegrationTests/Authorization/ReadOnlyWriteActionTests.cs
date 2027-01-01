using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authorization;

public sealed class ReadOnlyWriteActionTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";

    [Fact]
    public async Task ReadOnlyWithAllPermissions_CannotPerformAnyWriteOrEvidenceDownload()
    {
        var data = await SeedAsync(AccessLevel.ReadOnly);
        using var analyst = await SignInAsync(Boran);
        var before = await StateAsync(data);

        foreach (var (name, method, path, body) in Actions(data))
        {
            using var response = await analyst.SendAsync(method, path, body);
            Assert.Equal((name, HttpStatusCode.Forbidden), (name, response.StatusCode));
        }

        Assert.Equal(before, await StateAsync(data));
    }

    [Fact]
    public async Task FullAccessWithSamePermissions_IsNotBlockedByCustomerAccess()
    {
        var data = await SeedAsync(AccessLevel.FullAccess);
        using var analyst = await SignInAsync(Boran);

        foreach (var (name, method, path, body) in Actions(data))
        {
            using var response = await analyst.SendAsync(method, path, body);
            Assert.True(response.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.InternalServerError),
                $"{name} gaf {(int)response.StatusCode}");
        }
    }

    private static (string Name, HttpMethod Method, string Path, object? Body)[] Actions(Data data) =>
    [
        ("alert aanmaken", HttpMethod.Post, "/api/alerts", new { title = "x", source = "EDR", severity = "Low", customerId = data.Customer }),
        ("alerts importeren", HttpMethod.Post, $"/api/alerts/ingest/ocsf?customerId={data.Customer}", Array.Empty<object>()),
        ("alert toewijzen", HttpMethod.Patch, $"/api/alerts/{data.Alert}/assign", new { assignedUserId = (Guid?)null }),
        ("alert koppelen", HttpMethod.Patch, $"/api/alerts/{data.Alert}/link", new { ticketId = data.Ticket }),
        ("alert promoveren", HttpMethod.Post, $"/api/alerts/{data.SecondAlert}/promote", null),
        ("ticket aanmaken", HttpMethod.Post, "/api/tickets", new { title = "x", description = "x", severity = "Low", priority = "Low", customerId = data.Customer }),
        ("bewijs downloaden", HttpMethod.Get, $"/api/tickets/{data.Ticket}/evidence/{data.Evidence}/download", null),
        ("legal hold opheffen", HttpMethod.Delete, $"/api/retention/legal-holds/{data.Ticket}", null)
    ];

    private Task<string> StateAsync(Data data) => WithDatabaseAsync(async context => string.Join("|",
        await context.Alerts.CountAsync(), await context.Tickets.CountAsync(),
        await context.Alerts.CountAsync(a => a.TicketId != null || a.AssignedUserId != null || a.Status != "New"),
        await context.Tickets.Where(t => t.Id == data.Ticket).Select(t => t.LegalHoldReason).SingleAsync(),
        await context.AuditLogs.CountAsync(a => a.Action == AuditActions.EvidenceDownloaded)));

    private Task<Data> SeedAsync(AccessLevel level) => WithDatabaseAsync(async context =>
    {
        var now = DateTime.UtcNow;
        var user = await context.Users.Include(u => u.DirectPermissions).Include(u => u.TenantAccesses).SingleAsync(u => u.Email == Boran.Email);
        user.DirectPermissions = await context.Permissions.Where(p => p.IsAssignable).ToListAsync();
        user.TenantAccesses.Single().AccessLevel = level;
        var customer = await context.Customers.SingleAsync(c => c.Name == Alpha);
        var evidence = new EvidenceFile { FileName = "bewijs.txt", ContentType = "text/plain", SizeBytes = 1, Content = [1], UploadedAt = now, UploadedBy = user };
        var ticket = new Ticket
        {
            Title = "Testticket", Description = "Testticket", Status = TicketStatuses.New, Priority = "Low", Tier = 1, CreatedAt = now,
            Customer = customer, LegalHoldSince = now, LegalHoldReason = "Onderzoek", Evidence = { evidence }
        };
        Alert NewAlert() => new() { Title = "Testalert", Source = "EDR", Status = "New", Timestamp = now, Customer = customer };
        var (first, second) = (NewAlert(), NewAlert());
        context.AddRange(ticket, first, second);
        await context.SaveChangesAsync();
        return new Data(customer.Id, ticket.Id, first.Id, second.Id, evidence.Id);
    });

    private sealed record Data(int Customer, int Ticket, int Alert, int SecondAlert, int Evidence);
}
