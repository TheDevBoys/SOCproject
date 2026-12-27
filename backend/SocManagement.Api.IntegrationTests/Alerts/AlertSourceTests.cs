using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Alerts;

public sealed class AlertSourceTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Fact]
    public async Task Sources_AreUniqueAndLimitedToOwnCustomers()
    {
        await AddAlertsAsync("Test Bank Alpha", "SIEM", "EDR", "EDR", "");
        await AddAlertsAsync("Test Care Beta", "Microsoft Defender");

        Assert.Equal(["EDR", "SIEM"], await SourcesAsync(Boran));
        Assert.Equal(["EDR", "Microsoft Defender", "SIEM"], await SourcesAsync(Erim));
    }

    [Fact]
    public async Task Sources_WithoutAlertRead_Returns403()
    {
        using var client = await SignInAsync(Mesto);
        using var response = await client.GetAsync("/api/alerts/sources");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task<string[]> SourcesAsync(TestAccount account)
    {
        using var client = await SignInAsync(account);
        using var response = await client.GetAsync("/api/alerts/sources");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).EnumerateArray().Select(source => source.GetString()!).ToArray();
    }

    private Task AddAlertsAsync(string customerName, params string[] sources) => WithDatabaseAsync(async context =>
    {
        var customer = await context.Customers.SingleAsync(c => c.Name == customerName);
        context.Alerts.AddRange(sources.Select(source => new Alert
        {
            Title = "Testalert", Source = source, Status = "New", Timestamp = DateTime.UtcNow, Customer = customer
        }));
        return await context.SaveChangesAsync();
    });
}
