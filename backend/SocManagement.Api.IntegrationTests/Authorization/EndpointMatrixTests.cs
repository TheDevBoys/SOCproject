using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authorization;

public sealed class EndpointMatrixTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    [Theory]
    [InlineData("Yannick")]
    [InlineData("Boran")]
    [InlineData("Stijn")]
    [InlineData("Mesto")]
    public async Task EveryEndpointWithoutGrantedPermission_IsForbidden(string key)
    {
        var account = TestDataSet.Account(key);
        if (key == Yannick.Key)
        {
            await UpdateUserAsync(account, user => user.MfaEnabled = false);
            account = account with { MfaEnabled = false };
        }

        var granted = await WithDatabaseAsync(context => context.Users.Where(u => u.Email == account.Email)
            .SelectMany(u => u.AccessRole.Permissions.Select(p => p.Key).Concat(u.DirectPermissions.Select(p => p.Key))).ToListAsync());
        using var client = await SignInAsync(account);
        var denied = Endpoints().Where(endpoint => endpoint.Policies.Except(granted).Any()).ToList();
        var failures = new List<string>();

        foreach (var endpoint in denied)
        {
            var path = "/" + Regex.Replace(Regex.Replace(endpoint.Route, @"\{[^}]*guid\}", Guid.NewGuid().ToString()), @"\{[^}]*\}", "1");
            using var response = await client.SendAsync(new HttpMethod(endpoint.Method), path);
            if (response.StatusCode != HttpStatusCode.Forbidden) failures.Add($"{endpoint.Method} {path} -> {(int)response.StatusCode}");
        }

        Assert.True(denied.Count > 20);
        Assert.Empty(failures);
    }

    [Fact]
    public async Task EveryDetailEndpoint_HidesOtherCustomersFromAnalystWithAllPermissions()
    {
        var (ticket, alert, customer, task, evidence, own, ownCustomer) = await SeedAsync();
        using var client = await SignInAsync(Boran);
        var before = await StateAsync();
        using var slaResponse = await client.GetAsync($"/api/customers/{ownCustomer}/sla");
        var sla = await ApiClient.JsonAsync(slaResponse);
        var body = new
        {
            title = "Test", description = "Test", reason = "Onderzoek", text = "Test", body = "Test", message = "Test", note = "Test", comment = "Test",
            summary = "Test", name = "Test", contactEmail = "contact@example.test", status = "Open", priority = "Low", severity = "Low", tier = 2,
            targetTier = 2, ticketId = own, type = "IP", value = "192.0.2.1", verdict = "Unknown", explanation = "Test", isDone = true, isCompleted = true, retentionDays = 90,
            assignedUserId = (Guid?)null, toUserId = Guid.NewGuid()
        };
        var customerBody = new { name = "Test", contactEmail = "contact@example.test", retentionDays = 90, status = "Active" };
        var checkedRoutes = 0;
        var failures = new List<string>();

        foreach (var endpoint in Endpoints().Where(e => Regex.IsMatch(e.Route, @"^api/(tickets|alerts|customers)/\{|^api/retention/legal-holds/\{")))
        {
            var id = endpoint.Route.StartsWith("api/alerts") ? alert : endpoint.Route.StartsWith("api/customers") ? customer : ticket;
            var path = "/" + endpoint.Route.Replace("{taskId:int}", $"{task}").Replace("{fileId:int}", $"{evidence}");
            path = Regex.Replace(path, @"\{[^}]*\}", $"{id}");
            using var response = await client.SendAsync(new HttpMethod(endpoint.Method), path,
                endpoint.Method == "GET" ? null : endpoint.Route.EndsWith("/sla") ? sla : endpoint.Method == "PUT" ? customerBody : body);
            checkedRoutes++;
            if (response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Forbidden))
            {
                failures.Add($"{endpoint.Method} {path} -> {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            }
        }

        Assert.True(checkedRoutes > 20);
        Assert.Empty(failures);
        Assert.Equal(before, await StateAsync());
    }

    private IEnumerable<(string Method, string Route, string[] Policies)> Endpoints() =>
        Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(endpoint => (endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods[0], endpoint.RoutePattern.RawText!,
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(data => data.Policy).OfType<string>().ToArray()));

    private Task<string> StateAsync() => WithDatabaseAsync(async context => string.Join("|",
        await context.Tickets.CountAsync(), await context.Alerts.CountAsync(), await context.Tickets.CountAsync(t => t.LegalHoldSince != null),
        await context.Tickets.Where(t => t.Customer.Name == Beta).Select(t => t.Status + t.Title + t.AssignedUserId).SingleAsync(),
        await context.Alerts.Select(a => a.Status + a.TicketId + a.AssignedUserId).SingleAsync(),
        await context.Customers.Where(c => c.Name == Beta).Select(c => c.ContactEmail).SingleOrDefaultAsync()));

    private Task<(int, int, int, int, int, int, int)> SeedAsync() => WithDatabaseAsync(async context =>
    {
        var now = DateTime.UtcNow;
        var user = await context.Users.Include(u => u.DirectPermissions).SingleAsync(u => u.Email == Boran.Email);
        user.DirectPermissions = await context.Permissions.Where(p => p.IsAssignable).ToListAsync();
        Ticket NewTicket(Customer customer) => new()
        {
            Title = "Testticket", Description = "Testticket", Status = TicketStatuses.New, Priority = "Low", Tier = 1, CreatedAt = now, Customer = customer
        };
        var beta = await context.Customers.SingleAsync(c => c.Name == Beta);
        var foreign = NewTicket(beta);
        foreign.LegalHoldSince = now;
        foreign.LegalHoldReason = "Onderzoek";
        var evidence = new EvidenceFile { FileName = "bewijs.txt", ContentType = "text/plain", SizeBytes = 1, Content = [1], UploadedAt = now, UploadedBy = user };
        foreign.Evidence.Add(evidence);
        var task = new CaseTask { Ticket = foreign, Title = "Testtaak", CreatedAt = now };
        var own = NewTicket(await context.Customers.SingleAsync(c => c.Name == Alpha));
        var alert = new Alert { Title = "Testalert", Source = "EDR", Status = "New", Timestamp = now, Customer = beta };
        context.AddRange(foreign, own, alert, task);
        await context.SaveChangesAsync();
        return (foreign.Id, alert.Id, beta.Id, task.Id, evidence.Id, own.Id, own.CustomerId);
    });
}
