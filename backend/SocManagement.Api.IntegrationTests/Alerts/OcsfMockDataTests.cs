using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Alerts;

// Het mockdatabestand backend/testdata/ocsf-alerts.json (#114).
public sealed class OcsfMockDataTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Fact]
    public void File_HasEnoughAlertsSpreadOverCustomersAndSeverities()
    {
        var alerts = LoadAlerts();

        Assert.True(alerts.Count >= 1000, $"Het bestand bevat maar {alerts.Count} alerts.");
        Assert.Equal(3, alerts.Select(Customer).Distinct().Count());
        Assert.Equal(["Critical", "High", "Low", "Medium"], alerts.Select(alert => (string)alert["severity"]!).Distinct().Order());
        Assert.Equal(alerts.Count, alerts.Select(alert => (string)alert["finding_info"]!["uid"]!).Distinct().Count());
    }

    [Fact]
    public void EveryAlert_HasObservables()
    {
        var alerts = LoadAlerts();
        var types = alerts.SelectMany(alert => alert["observables"]!.AsArray()).Select(observable => (string)observable!["type"]!).Distinct();

        Assert.All(alerts, alert => Assert.NotEmpty(alert["observables"]!.AsArray()));
        Assert.Superset(new HashSet<string> { "IP Address", "Hostname", "Hash" }, types.ToHashSet());
    }

    [Fact]
    public async Task EveryAlert_IsAcceptedByTheImport()
    {
        var customers = LoadAlerts().GroupBy(Customer).ToList();
        using var administrator = await SignInAsync(Erim);

        foreach (var customer in customers)
        {
            var customerId = await AddCustomerAsync(customer.Key);
            var severities = customer.CountBy(alert => Enum.Parse<Severity>((string)alert["severity"]!)).ToDictionary();

            using var first = await ImportAsync(administrator, customerId, customer);
            using var again = await ImportAsync(administrator, customerId, customer);

            Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (first.StatusCode, again.StatusCode));
            Assert.Equal((customer.Count(), 0, 0), await ResultAsync(first));
            Assert.Equal((0, customer.Count(), 0), await ResultAsync(again));
            Assert.Equal(severities, await WithDatabaseAsync(context => context.Alerts.Where(alert => alert.CustomerId == customerId)
                .GroupBy(alert => alert.Severity).ToDictionaryAsync(group => group.Key, group => group.Count())));
        }
    }

    [Fact]
    public async Task AlertsOfAnotherOrUnknownCustomer_AreSkippedAndLogged()
    {
        var alerts = LoadAlerts().Take(4).ToList();
        string[] tenants = ["Bank Alpha", "Care Beta", "Onbekende klant", "Bank Alpha"];
        for (var i = 0; i < alerts.Count; i++) alerts[i]["metadata"]!["tenant_uid"] = tenants[i];
        var alpha = await AddCustomerAsync("Bank Alpha");
        await AddCustomerAsync("Care Beta");
        using var administrator = await SignInAsync(Erim);

        using var mixed = await ImportAsync(administrator, alpha, alerts);
        using var onlyOthers = await ImportAsync(administrator, alpha, alerts.Skip(1).Take(2));

        Assert.Equal(HttpStatusCode.OK, mixed.StatusCode);
        Assert.Equal((2, 0, 2), await ResultAsync(mixed));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, onlyOthers.StatusCode);
        Assert.Equal([alpha, alpha], await WithDatabaseAsync(context => context.Alerts.Select(alert => alert.CustomerId).ToArrayAsync()));
        var audit = await AuditAsync(AuditActions.AlertsIngested);
        Assert.Equal([true, false], audit.Select(entry => entry.Success));
        Assert.All(audit, entry => Assert.EndsWith("2 of another or unknown customer", entry.Details));
    }

    // De import weigert alerts van meer dan een jaar oud. Daarom schuiven we alle tijden op,
    // zodat de nieuwste alert van nu is en deze tests blijven werken.
    private static List<JsonObject> LoadAlerts()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "ocsf-alerts.json"));
        var alerts = JsonNode.Parse(json)!.AsArray().Select(alert => alert!.AsObject()).ToList();
        var shift = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - alerts.Max(alert => (long)alert["time"]!);
        alerts.ForEach(alert => alert["time"] = (long)alert["time"]! + shift);
        return alerts;
    }

    private static string Customer(JsonObject alert) => (string)alert["metadata"]!["tenant_uid"]!;

    private static Task<HttpResponseMessage> ImportAsync(ApiClient client, int customerId, IEnumerable<JsonObject> alerts) =>
        client.PostAsync($"/api/alerts/ingest/ocsf?customerId={customerId}", alerts.ToArray());

    private static async Task<(int Accepted, int Duplicates, int Rejected)> ResultAsync(HttpResponseMessage response)
    {
        JsonElement result = await ApiClient.JsonAsync(response);
        return (result.GetProperty("accepted").GetInt32(), result.GetProperty("duplicates").GetInt32(), result.GetProperty("rejected").GetArrayLength());
    }

    private Task<int> AddCustomerAsync(string name) => WithDatabaseAsync(async context =>
    {
        var customer = new Customer { Name = name, Status = CustomerStatus.Active };
        context.Customers.Add(customer);
        await context.SaveChangesAsync();
        return customer.Id;
    });
}
