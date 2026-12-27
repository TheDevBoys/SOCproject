using System.Net;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.AuditLogs;

public sealed class AuditLogDateFilterTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Fact]
    public async Task DateFilter_LimitsTheListAndTheExportAndKeepsOldEntriesAvailable()
    {
        var day = new DateTime(2020, 3, 10, 0, 0, 0, DateTimeKind.Utc);
        await WithDatabaseAsync(async context =>
        {
            context.AuditLogs.AddRange(new[] { -1, 0, 1 }.Select(offset => new AuditLog
            {
                OccurredAt = day.AddDays(offset).AddHours(12), ActorName = "Tester",
                Category = AuditCategory.Case, Action = $"Event {offset}"
            }));
            return await context.SaveChangesAsync();
        });
        using var administrator = await SignInAsync(Erim);
        const string query = "from=2020-03-10T00:00:00.000Z&to=2020-03-10T23:59:59.999Z";

        using var list = await administrator.GetAsync($"/api/audit-log?{query}");
        using var export = await administrator.GetAsync($"/api/audit-log/export?{query}");

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (list.StatusCode, export.StatusCode));
        Assert.Equal(["Event 0"], (await ApiClient.JsonAsync(list)).GetProperty("items").EnumerateArray().Select(a => a.GetProperty("action").GetString()));
        var csv = await export.Content.ReadAsStringAsync();
        Assert.Contains("Event 0", csv);
        Assert.DoesNotContain("Event 1", csv);
        Assert.DoesNotContain("Event -1", csv);
    }
}
