using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Customers;

public sealed class CustomerManagementTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";

    [Fact]
    public async Task Customer_CanBeCreatedAndDeactivated()
    {
        using var administrator = await SignInAsync(Erim);

        using var created = await administrator.PostAsync("/api/customers",
            new { name = "New customer", contactEmail = "contact@example.test", retentionDays = 30 });
        var customer = await ApiClient.JsonAsync(created);
        var id = customer.GetProperty("id").GetInt32();
        using var updated = await administrator.PutAsync($"/api/customers/{id}",
            new { name = "  Renamed customer  ", contactEmail = "contact@example.test", retentionDays = 90, status = "Inactive" });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(("Onboarding", true), (customer.GetProperty("status").GetString(), customer.GetProperty("canModify").GetBoolean()));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var stored = await WithDatabaseAsync(context => context.Customers.AsNoTracking().SingleAsync(c => c.Id == id));
        Assert.Equal(("Renamed customer", CustomerStatus.Inactive, 90), (stored.Name, stored.Status, stored.RetentionDays));
        Assert.Single(await AuditAsync(AuditActions.CustomerCreated));
        Assert.Equal("Retention 30 -> 90 days", Assert.Single(await AuditAsync(AuditActions.CustomerDeactivated)).Details);
    }

    [Theory]
    [InlineData("", "contact@example.test", 90)]
    [InlineData("Customer", "geen-adres", 90)]
    [InlineData("Customer", "contact@example.test", 0)]
    [InlineData("Customer", "contact@example.test", 3651)]
    public async Task InvalidCustomer_IsRejected(string name, string contactEmail, int retentionDays)
    {
        var alpha = await CustomerIdAsync(Alpha);
        using var administrator = await SignInAsync(Erim);

        using var created = await administrator.PostAsync("/api/customers", new { name, contactEmail, retentionDays });
        using var updated = await administrator.PutAsync($"/api/customers/{alpha}", new { name, contactEmail, retentionDays, status = "Active" });

        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, updated.StatusCode);
        Assert.Equal(3, await WithDatabaseAsync(context => context.Customers.CountAsync()));
    }

    [Fact]
    public async Task AccountManager_CannotCreateOrChangeCustomers()
    {
        var alpha = await CustomerIdAsync(Alpha);
        using var manager = await SignInAsync(Stijn);

        using var created = await manager.PostAsync("/api/customers", new { name = "x", contactEmail = "contact@example.test" });
        using var updated = await manager.PutAsync($"/api/customers/{alpha}", new { name = "x", contactEmail = "contact@example.test", status = "Active" });

        Assert.Equal(HttpStatusCode.Forbidden, created.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, updated.StatusCode);
    }

    [Fact]
    public async Task SlaSettings_AreSavedAndAudited()
    {
        var path = $"/api/customers/{await CustomerIdAsync(Alpha)}/sla";
        using var administrator = await SignInAsync(Erim);
        var settings = await SettingsAsync(administrator, path);
        Assert.True(settings["isDefault"]!.GetValue<bool>());
        settings["warningThresholdPercent"] = 60;
        settings["businessHoursStart"] = "09:00:00";
        settings["targets"]![0]!["responseMinutes"] = 5;

        using var saved = await administrator.PutAsync(path, settings);
        var stored = await SettingsAsync(administrator, path);
        using var unchanged = await administrator.PutAsync(path, stored);

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal((false, 60, "09:00:00", 5), (stored["isDefault"]!.GetValue<bool>(), stored["warningThresholdPercent"]!.GetValue<int>(),
            stored["businessHoursStart"]!.GetValue<string>(), stored["targets"]![0]!["responseMinutes"]!.GetValue<int>()));
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
        Assert.Contains("-> 60%", Assert.Single(await AuditAsync(AuditActions.SlaSettingsChanged)).Details);
    }

    [Theory]
    [InlineData("geen werkdagen")]
    [InlineData("onbekende werkdag")]
    [InlineData("eind voor begin")]
    [InlineData("ontbrekende prioriteit")]
    [InlineData("dubbele prioriteit")]
    [InlineData("oplossing korter dan reactie")]
    [InlineData("onbekende klok")]
    [InlineData("drempel buiten bereik")]
    public async Task InvalidSlaSettings_AreRejected(string problem)
    {
        var path = $"/api/customers/{await CustomerIdAsync(Alpha)}/sla";
        using var administrator = await SignInAsync(Erim);
        var settings = await SettingsAsync(administrator, path);
        var targets = settings["targets"]!.AsArray();
        switch (problem)
        {
            case "geen werkdagen": settings["businessDays"] = new JsonArray(); break;
            case "onbekende werkdag": settings["businessDays"] = new JsonArray(9); break;
            case "eind voor begin": settings["businessHoursEnd"] = "00:00:00"; break;
            case "ontbrekende prioriteit": targets.RemoveAt(0); break;
            case "dubbele prioriteit": targets[0]!["priority"] = targets[1]!["priority"]!.DeepClone(); break;
            case "oplossing korter dan reactie":
                targets[0]!["responseMinutes"] = 10;
                targets[0]!["resolutionMinutes"] = 5;
                break;
            case "onbekende klok": targets[0]!["clock"] = 99; break;
            case "drempel buiten bereik": settings["warningThresholdPercent"] = 100; break;
        }

        using var response = await administrator.PutAsync(path, settings);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await WithDatabaseAsync(context => context.CustomerSlaSettings.CountAsync()));
    }

    [Fact]
    public async Task SlaSettingsOfMissingCustomer_AreNotFound()
    {
        var path = $"/api/customers/{await CustomerIdAsync(Alpha)}/sla";
        using var administrator = await SignInAsync(Erim);
        var settings = await SettingsAsync(administrator, path);

        using var response = await administrator.PutAsync("/api/customers/999999/sla", settings);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private Task<int> CustomerIdAsync(string name) =>
        WithDatabaseAsync(context => context.Customers.Where(c => c.Name == name).Select(c => c.Id).SingleAsync());

    private static async Task<JsonNode> SettingsAsync(ApiClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }
}
