using System.Net;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Alerts;

// De zoekbalk van de alert queue: titel, host of alertnummer.
public sealed class AlertSearchTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Theory]
    [InlineData("ransomware")]
    [InlineData("srv-0111")]
    [InlineData("{id}")]
    [InlineData("ALR-{id}")]
    [InlineData(" alr-{id} ")]
    public async Task Search_FindsOnlyTheMatchingAlert(string search)
    {
        var expected = await AddAlertAsync("Ransomware behaviour", "BA-SRV-0111");
        // Zonder cijfers in de naam, anders kan een alertnummer toevallig ook deze host vinden.
        await AddAlertAsync("Port scan", "BA-WKS-TEST");
        using var administrator = await SignInAsync(Erim);

        var query = Uri.EscapeDataString(search.Replace("{id}", expected.ToString()));
        using var response = await administrator.GetAsync($"/api/alerts?search={query}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var found = (await ApiClient.JsonAsync(response)).GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt32());
        Assert.Equal([expected], found);
    }

    [Theory]
    [InlineData("ALR-")]
    [InlineData("ALR-abc")]
    public async Task Search_WithAnIncompleteNumber_FindsNothing(string search)
    {
        await AddAlertAsync("Port scan", "BA-WKS-TEST");
        using var administrator = await SignInAsync(Erim);

        using var response = await administrator.GetAsync($"/api/alerts?search={search}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await ApiClient.JsonAsync(response)).GetProperty("totalCount").GetInt32());
    }

    private Task<int> AddAlertAsync(string title, string host) => WithDatabaseAsync(async context =>
    {
        var alert = new Alert
        {
            Title = title,
            Source = "EDR",
            SourceDetail = host,
            Severity = Severity.High,
            Score = 80,
            Status = "New",
            Timestamp = DateTime.UtcNow,
            Customer = new Customer { Name = $"Search {title}", Status = CustomerStatus.Active }
        };
        context.Alerts.Add(alert);
        await context.SaveChangesAsync();
        return alert.Id;
    });
}
