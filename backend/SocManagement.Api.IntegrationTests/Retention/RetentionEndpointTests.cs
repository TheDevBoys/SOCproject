using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Retention;

public sealed class RetentionEndpointTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Fact]
    public async Task Policies_AreListed()
    {
        using var administrator = await SignInAsync(Erim);

        using var response = await administrator.GetAsync("/api/retention/policies");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var expected = await WithDatabaseAsync(context => context.RetentionPolicies.OrderBy(p => p.Id).Select(p => p.Id).ToListAsync());
        Assert.NotEmpty(expected);
        Assert.Equal(expected, (await ApiClient.JsonAsync(response)).EnumerateArray().Select(p => p.GetProperty("id").GetInt32()));
    }

    [Fact]
    public async Task Status_ShowsLastCleanupButHidesDetailsFromNonSuperusers()
    {
        await WithDatabaseAsync(async context =>
        {
            var analyst = await context.Users.Include(u => u.DirectPermissions).SingleAsync(u => u.Email == Boran.Email);
            analyst.DirectPermissions.Add(await context.Permissions.SingleAsync(p => p.Key == Permissions.Retention.Read));
            foreach (var (minutes, details, success) in new[] { (-10, "Older run", true), (-5, "Latest run", false) })
            {
                context.AuditLogs.Add(new AuditLog
                {
                    OccurredAt = DateTime.UtcNow.AddMinutes(minutes), ActorName = "System", Category = AuditCategory.Retention, Success = success,
                    Action = success ? AuditActions.RetentionCleanupCompleted : AuditActions.RetentionCleanupFailed, Details = details
                });
            }

            return await context.SaveChangesAsync();
        });
        using var administrator = await SignInAsync(Erim);
        using var user = await SignInAsync(Boran);

        using var full = await administrator.GetAsync("/api/retention/status");
        using var limited = await user.GetAsync("/api/retention/status");

        var status = await ApiClient.JsonAsync(full);
        Assert.Equal((false, "Latest run", false), (status.GetProperty("automaticCleanupEnabled").GetBoolean(),
            status.GetProperty("lastCleanupDetails").GetString(), status.GetProperty("lastCleanupSucceeded").GetBoolean()));
        Assert.Equal(HttpStatusCode.OK, limited.StatusCode);
        Assert.DoesNotContain("Latest run", await limited.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task LegalHold_CanBeSetUpdatedAndLifted()
    {
        var ticket = await WithDatabaseAsync(async context =>
        {
            var entity = new Ticket
            {
                Title = "Testticket", Description = "Testticket", Status = TicketStatuses.New, Priority = "Low", CreatedAt = DateTime.UtcNow,
                CustomerId = await context.Customers.Select(c => c.Id).FirstAsync()
            };
            context.Tickets.Add(entity);
            await context.SaveChangesAsync();
            return entity.Id;
        });
        using var administrator = await SignInAsync(Erim);
        Task<HttpResponseMessage> SetAsync(int id, string reason) =>
            administrator.PostAsync("/api/retention/legal-holds", new { ticketId = id, reason });

        using var blank = await SetAsync(ticket, "   ");
        using var missing = await SetAsync(999999, "Onderzoek");
        using var set = await SetAsync(ticket, "  Onderzoek  ");
        var since = await SinceAsync(ticket);
        using var updated = await SetAsync(ticket, "Rechtszaak");
        var stored = await WithDatabaseAsync(context => context.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket));
        using var lifted = await administrator.DeleteAsync($"/api/retention/legal-holds/{ticket}");
        using var liftedAgain = await administrator.DeleteAsync($"/api/retention/legal-holds/{ticket}");

        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("Onderzoek", (await ApiClient.JsonAsync(set)).GetProperty("reason").GetString());
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(("Rechtszaak", since), (stored.LegalHoldReason, stored.LegalHoldSince));
        Assert.Equal(HttpStatusCode.NoContent, lifted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, liftedAgain.StatusCode);
        Assert.Null(await SinceAsync(ticket));
        Assert.Equal(2, (await AuditAsync(AuditActions.LegalHoldSet)).Count);
        Assert.Single(await AuditAsync(AuditActions.LegalHoldLifted));
    }

    private Task<DateTime?> SinceAsync(int ticket) =>
        WithDatabaseAsync(context => context.Tickets.Where(t => t.Id == ticket).Select(t => t.LegalHoldSince).SingleAsync());
}
