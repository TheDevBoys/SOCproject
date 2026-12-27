using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.IntegrationTests.Alerts;

public sealed class AlertSlaTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Fact]
    public async Task Alerts_UseTheSlaSettingsOfTheirOwnCustomer()
    {
        var alpha = await AddAlertAsync("Test Bank Alpha", 20);
        var beta = await AddAlertAsync("Test Care Beta", 20, responseMinutes: 10);
        using var administrator = await SignInAsync(Erim);

        using var response = await administrator.GetAsync("/api/alerts");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var statuses = (await ApiClient.JsonAsync(response)).GetProperty("items").EnumerateArray()
            .ToDictionary(a => a.GetProperty("id").GetInt32(), Status);
        Assert.Equal(("OnTrack", "Breached"), (statuses[alpha], statuses[beta]));
    }

    [Fact]
    public async Task Timer_IgnoresAssignmentAndStopsWhenTheAlertIsClosed()
    {
        var alert = await AddAlertAsync("Test Bank Alpha", 5);
        using var administrator = await SignInAsync(Erim);

        using var assigned = await administrator.SendAsync(HttpMethod.Patch, $"/api/alerts/{alert}/assign",
            new { assignedUserId = (await UserAsync(Erim)).Id });
        using var closed = await administrator.SendAsync(HttpMethod.Patch, $"/api/alerts/{alert}/false-positive");
        using var fetched = await administrator.GetAsync($"/api/alerts/{alert}");

        Assert.Equal((HttpStatusCode.OK, "OnTrack"), (assigned.StatusCode, Status(await ApiClient.JsonAsync(assigned))));
        Assert.Equal((HttpStatusCode.OK, "Met"), (closed.StatusCode, Status(await ApiClient.JsonAsync(closed))));
        Assert.Equal("Met", Status(await ApiClient.JsonAsync(fetched)));
    }

    [Fact]
    public async Task PromotedAlert_StopsItsTimerAndTheCaseTakesOver()
    {
        var alert = await AddAlertAsync("Test Bank Alpha", 5);
        using var administrator = await SignInAsync(Erim);

        using var promoted = await administrator.PostAsync($"/api/alerts/{alert}/promote", new { });

        Assert.Equal(HttpStatusCode.OK, promoted.StatusCode);
        var dto = await ApiClient.JsonAsync(promoted);
        Assert.False(dto.GetProperty("sla").GetProperty("response").GetProperty("isRunning").GetBoolean());
        using var ticket = await administrator.GetAsync($"/api/tickets/{dto.GetProperty("ticketId").GetInt32()}");
        Assert.True((await ApiClient.JsonAsync(ticket)).GetProperty("sla").GetProperty("response").GetProperty("isRunning").GetBoolean());
    }

    [Fact]
    public async Task ClosedAlertWithoutClosingTime_HasNoSla()
    {
        var alert = await AddAlertAsync("Test Bank Alpha", 5, status: "Promoted");
        using var administrator = await SignInAsync(Erim);

        using var response = await administrator.GetAsync($"/api/alerts/{alert}");

        Assert.Equal(JsonValueKind.Null, (await ApiClient.JsonAsync(response)).GetProperty("sla").ValueKind);
    }

    private static string? Status(JsonElement alert) =>
        alert.GetProperty("sla").GetProperty("response").GetProperty("status").GetString();

    private Task<int> AddAlertAsync(string customerName, int minutesAgo, int? responseMinutes = null, string status = "New") =>
        WithDatabaseAsync(async context =>
        {
            var customer = await context.Customers.SingleAsync(c => c.Name == customerName);
            if (responseMinutes.HasValue)
            {
                var settings = SlaDefaults.For(customer.Id);
                settings.Targets.Single(t => t.Priority == TicketPriority.High).ResponseMinutes = responseMinutes.Value;
                context.CustomerSlaSettings.Add(settings);
            }
            var alert = new Alert
            {
                Title = "Testalert", Source = "EDR", Severity = Severity.High, Status = status,
                Timestamp = DateTime.UtcNow.AddMinutes(-minutesAgo), Customer = customer
            };
            context.Alerts.Add(alert);
            await context.SaveChangesAsync();
            return alert.Id;
        });
}
