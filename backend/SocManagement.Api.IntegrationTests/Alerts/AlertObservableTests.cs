using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Alerts;

public sealed class AlertObservableTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";
    private const string Hash = "44d88612fea8a8f36de82e1278abb02f";

    [Fact]
    public async Task Import_StoresSupportedObservablesOnce()
    {
        using var administrator = await SignInAsync(Erim);

        var alert = await ImportAsync(administrator, Alpha,
            new { name = "device.ip", type_id = 2, value = "192.0.2.10" },
            new { name = "src_endpoint.ip", type_id = 2, value = " 192.0.2.10 " },
            new { name = "evidences[0].dst_endpoint.hostname", type_id = 1, value = "evil.example" },
            new { name = "device.hostname", type_id = 1, value = "BA-WKS-01" },
            new { name = "file.hash", type_id = 8, value = Hash },
            new { name = "device.mac", type_id = 3, value = "00:00:5e:00:53:01" },
            new { name = "empty", type_id = 2, value = "" });

        Assert.Equal(
            [("IP address", "192.0.2.10", "Unknown"), ("Domain", "evil.example", "Unknown"), ("Host", "BA-WKS-01", "Unknown"), ("File hash", Hash, "Unknown")],
            await ObservablesAsync(administrator, $"/api/alerts/{alert}/observables"));
    }

    [Theory]
    [InlineData("promote")]
    [InlineData("link")]
    public async Task Observables_StayWithTheCaseWithoutDuplicates(string action)
    {
        using var administrator = await SignInAsync(Erim);
        var first = await CreateAsync(administrator, Alpha, "192.0.2.10");
        using var promoted = await administrator.PostAsync($"/api/alerts/{first}/promote");
        var ticket = (await ApiClient.JsonAsync(promoted)).GetProperty("ticketId").GetInt32();

        if (action == "link")
        {
            var second = await CreateAsync(administrator, Alpha, "192.0.2.10");
            using var linked = await administrator.SendAsync(HttpMethod.Patch, $"/api/alerts/{second}/link", new { ticketId = ticket });
            Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        }

        var path = $"/api/tickets/{ticket}/observables";
        Assert.Equal([("IP address", "192.0.2.10", "Unknown")], await ObservablesAsync(administrator, path));

        using var judged = await administrator.PostAsync(path, new { type = "IP address", value = "192.0.2.10", verdict = "Malicious", context = "C2" });
        Assert.Equal(HttpStatusCode.OK, judged.StatusCode);
        Assert.Equal([("IP address", "192.0.2.10", "Malicious")], await ObservablesAsync(administrator, path));
    }

    [Fact]
    public async Task Search_FindsAlertsAndCasesByObservableOfOwnCustomersOnly()
    {
        using var administrator = await SignInAsync(Erim);
        var alpha = await CreateAsync(administrator, Alpha, Hash);
        var beta = await CreateAsync(administrator, Beta, Hash);
        using var promoted = await administrator.PostAsync($"/api/alerts/{alpha}/promote");
        var ticket = (await ApiClient.JsonAsync(promoted)).GetProperty("ticketId").GetInt32();
        using var analyst = await SignInAsync(Boran);

        using var all = await administrator.GetAsync($"/api/search?q={Hash}");
        using var own = await analyst.GetAsync($"/api/search?q={Hash}");
        using var hidden = await analyst.GetAsync($"/api/alerts/{beta}/observables");

        var ownResult = await ApiClient.JsonAsync(own);
        Assert.Equal([alpha, beta], Ids(await ApiClient.JsonAsync(all), "alerts").Order());
        Assert.Equal([alpha], Ids(ownResult, "alerts"));
        Assert.Equal([ticket], Ids(ownResult, "cases"));
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task Create_WithUnknownType_IsRejected()
    {
        using var administrator = await SignInAsync(Erim);

        using var response = await administrator.PostAsync("/api/alerts", await BodyAsync(Alpha, "MAC", "x"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(await WithDatabaseAsync(context => context.Alerts.AnyAsync()));
    }

    private async Task<int> CreateAsync(ApiClient client, string customer, string value)
    {
        using var response = await client.PostAsync("/api/alerts", await BodyAsync(customer, "IP address", value));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).GetProperty("id").GetInt32();
    }

    private async Task<object> BodyAsync(string customer, string type, string value) => new
    {
        title = "Testalert", source = "EDR", severity = "High", customerId = await CustomerIdAsync(customer),
        observables = new[] { new { type, value } }
    };

    private async Task<int> ImportAsync(ApiClient client, string customer, params object[] observables)
    {
        using var response = await client.PostAsync($"/api/alerts/ingest/ocsf?customerId={await CustomerIdAsync(customer)}", new
        {
            class_uid = 2004, severity_id = 4, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            metadata = new { version = "1.3.0", product = new { name = "EDR" } },
            finding_info = new { uid = "finding-1", title = "Testalert" },
            observables
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).GetProperty("alertIds")[0].GetInt32();
    }

    private static async Task<(string?, string?, string?)[]> ObservablesAsync(ApiClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).EnumerateArray()
            .Select(o => (o.GetProperty("type").GetString(), o.GetProperty("value").GetString(), o.GetProperty("verdict").GetString())).ToArray();
    }

    private static int[] Ids(JsonElement result, string group) =>
        result.GetProperty(group).EnumerateArray().Select(item => item.GetProperty("id").GetInt32()).ToArray();

    private Task<int> CustomerIdAsync(string name) => WithDatabaseAsync(context =>
        context.Customers.Where(c => c.Name == name).Select(c => c.Id).SingleAsync());
}
