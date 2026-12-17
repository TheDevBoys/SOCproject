using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authorization;

// De vijf testscenario's voor klantscheiding uit D2, paragraaf 2.2 (#106).
// Elke klant krijgt dezelfde soorten gegevens, met de naam van de klant erin. Zo is aan een
// antwoord van de API te zien of er gegevens van een andere klant in zitten.
public sealed class CustomerSeparationScenarioTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";
    private const string Gamma = "Test Energy Gamma";

    // De gebruikers krijgen hier alle rechten, zodat alleen de klantscheiding ze nog kan tegenhouden.
    private static readonly string[] AllPermissions = Permissions.All.Except(Permissions.SuperuserOnly).ToArray();

    // Elk overzicht met gegevens van klanten.
    private static readonly string[] Lists =
    [
        "/api/tickets", "/api/alerts", "/api/customers", "/api/audit-log", "/api/audit-log/export",
        "/api/reports", "/api/retention/legal-holds", "/api/retention/dry-run", "/api/stats/alerts"
    ];

    [Fact]
    public async Task Scenario1_CustomerUser_SeesOnlyOwnTickets()
    {
        await AddDataAsync(Alpha);
        var own = await AddDataAsync(Beta);
        using var customer = await SignInAsync(Mesto);

        using var list = await customer.GetAsync("/api/tickets");

        Assert.Equal([own.TicketId], await IdsAsync(list));
        await AssertVisibleAsync(customer, own, HttpStatusCode.OK, "", "/tasks", "/observables", "/messages", "/evidence", "/history");
    }

    [Fact]
    public async Task Scenario1_CustomerUserWithAllPermissions_SeesOnlyOwnDataInEveryList()
    {
        await AddDataAsync(Alpha);
        await AddDataAsync(Beta);
        await AddDataAsync(Gamma);
        await GrantAllPermissionsAsync(Mesto);
        using var customer = await SignInAsync(Mesto);

        await AssertListsContainAsync(customer, visible: [Beta], hidden: [Alpha, Gamma]);
    }

    [Fact]
    public async Task Scenario2_CustomerUser_CannotOpenDataOfOtherCustomerById()
    {
        var own = await AddDataAsync(Beta);
        var other = await AddDataAsync(Alpha);
        await GrantAllPermissionsAsync(Mesto);
        using var customer = await SignInAsync(Mesto);

        await AssertHiddenAsync(customer, other);

        // Een bestand van een andere klant opvragen via het eigen ticket mag ook niet werken.
        using var mixed = await customer.GetAsync($"/api/tickets/{own.TicketId}/evidence/{other.EvidenceId}/download");
        Assert.Equal(HttpStatusCode.NotFound, mixed.StatusCode);
    }

    [Fact]
    public async Task Scenario2_TicketOfOtherCustomer_LooksTheSameAsMissingTicket()
    {
        var other = await AddDataAsync(Alpha);
        using var customer = await SignInAsync(Mesto);

        using var forbidden = await customer.GetAsync($"/api/tickets/{other.TicketId}");
        using var missing = await customer.GetAsync("/api/tickets/999999");

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(missing.StatusCode, forbidden.StatusCode);
        Assert.Equal(await BodyWithoutTraceAsync(missing), await BodyWithoutTraceAsync(forbidden));
    }

    [Fact]
    public async Task Scenario3_Analyst_SeesAllAssignedCustomersButNoOthers()
    {
        var alpha = await AddDataAsync(Alpha);
        var beta = await AddDataAsync(Beta);
        var gamma = await AddDataAsync(Gamma);
        await GrantAllPermissionsAsync(Boran);
        await AddAccessAsync(Boran, Beta, AccessLevel.ReadOnly);
        using var analyst = await SignInAsync(Boran);

        using var list = await analyst.GetAsync("/api/tickets");

        Assert.Equal([alpha.TicketId, beta.TicketId], (await IdsAsync(list)).Order());
        await AssertVisibleAsync(analyst, alpha, HttpStatusCode.OK, "", "/tasks", "/observables", "/messages", "/evidence", "/history");
        await AssertVisibleAsync(analyst, beta, HttpStatusCode.OK, "", "/tasks", "/observables", "/messages", "/evidence", "/history");
        await AssertListsContainAsync(analyst, visible: [Alpha, Beta], hidden: [Gamma]);
        await AssertHiddenAsync(analyst, gamma);
        await AssertUnchangedAsync(analyst, gamma);
    }

    [Fact]
    public async Task Scenario4_WithoutSession_EveryRequestIsRejected()
    {
        var data = await AddDataAsync(Alpha);
        using var anonymous = Api.CreateApiClient();

        foreach (var path in Lists.Concat(DetailPaths(data)))
        {
            using var response = await anonymous.GetAsync(path);
            Assert.Equal((path, HttpStatusCode.Unauthorized), (path, response.StatusCode));
            Assert.DoesNotContain(Alpha, await response.Content.ReadAsStringAsync());
        }
    }

    [Theory]
    [InlineData("geen toegang")]
    [InlineData("verlopen toegang")]
    [InlineData("klantgebruiker zonder klant")]
    public async Task Scenario4_WithoutValidCustomerAccess_NoCustomerDataIsReturned(string situation)
    {
        var alpha = await AddDataAsync(Alpha);
        var beta = await AddDataAsync(Beta);
        var account = situation == "klantgebruiker zonder klant" ? Mesto : Boran;
        await GrantAllPermissionsAsync(account);
        await WithDatabaseAsync(async context =>
        {
            var user = await context.Users.Include(u => u.TenantAccesses).SingleAsync(u => u.Email == account.Email);
            user.CustomerId = null;
            foreach (var access in user.TenantAccesses.ToList())
            {
                if (situation == "verlopen toegang") access.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
                else context.TenantAccesses.Remove(access);
            }

            return await context.SaveChangesAsync();
        });
        using var client = await SignInAsync(account);

        await AssertListsContainAsync(client, visible: [], hidden: [Alpha, Beta]);
        await AssertHiddenAsync(client, alpha);
        await AssertHiddenAsync(client, beta);
    }

    [Fact]
    public async Task Scenario4_WithoutRequiredPermission_RequestIsForbidden()
    {
        var own = await AddDataAsync(Alpha);
        await WithDatabaseAsync(async context =>
        {
            var role = await context.Roles.Include(r => r.Permissions).SingleAsync(r => r.Key == nameof(UserRole.Tier2));
            role.Permissions.Clear();
            return await context.SaveChangesAsync();
        });
        using var analyst = await SignInAsync(Boran);

        foreach (var path in new[] { "/api/tickets", $"/api/tickets/{own.TicketId}", "/api/alerts", $"/api/alerts/{own.AlertId}" })
        {
            using var response = await analyst.GetAsync(path);
            Assert.Equal((path, HttpStatusCode.Forbidden), (path, response.StatusCode));
        }
    }

    [Fact]
    public async Task Scenario4_RevokedAccess_AppliesToExistingSession()
    {
        var alpha = await AddDataAsync(Alpha);
        using var administrator = await SignInAsync(Erim);
        using var analyst = await SignInAsync(Boran);
        using var before = await analyst.GetAsync($"/api/tickets/{alpha.TicketId}");

        using var revoked = await administrator.DeleteAsync($"/api/users/{(await UserAsync(Boran)).Id}/customers/{alpha.CustomerId}");
        using var after = await analyst.GetAsync($"/api/tickets/{alpha.TicketId}");
        using var list = await analyst.GetAsync("/api/tickets");

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.True(revoked.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
        Assert.Empty(await IdsAsync(list));
    }

    [Fact]
    public async Task Scenario5_CustomerIdInQuery_DoesNotGiveAccess()
    {
        await AddDataAsync(Alpha);
        var other = await AddDataAsync(Gamma);
        await GrantAllPermissionsAsync(Boran);
        using var analyst = await SignInAsync(Boran);

        foreach (var path in new[] { "/api/tickets", "/api/alerts", "/api/audit-log" })
        {
            using var response = await analyst.GetAsync($"{path}?customerId={other.CustomerId}");
            Assert.Equal((path, HttpStatusCode.OK), (path, response.StatusCode));
            Assert.DoesNotContain(Gamma, await response.Content.ReadAsStringAsync());
        }

        foreach (var path in new[] { "/api/reports", "/api/audit-log/export" })
        {
            using var response = await analyst.GetAsync($"{path}?customerId={other.CustomerId}");
            Assert.Equal((path, HttpStatusCode.NotFound), (path, response.StatusCode));
        }

        // Het id van een andere klant in een header of onder een andere naam verandert niets.
        using var viaHeader = await analyst.SendAsync(HttpMethod.Get, "/api/tickets?tenant_id=" + other.CustomerId, null,
            ("X-Tenant-Id", other.CustomerId.ToString()), ("X-Customer-Id", other.CustomerId.ToString()));
        Assert.DoesNotContain(Gamma, await viaHeader.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Scenario5_CustomerIdInBody_IsNotTrusted()
    {
        var own = await AddDataAsync(Alpha);
        var other = await AddDataAsync(Gamma);
        await GrantAllPermissionsAsync(Boran);
        using var analyst = await SignInAsync(Boran);
        var self = await UserAsync(Boran);

        var requests = new (string Name, HttpStatusCode Expected, Func<Task<HttpResponseMessage>> Send)[]
        {
            ("ticket aanmaken", HttpStatusCode.NotFound, () => analyst.PostAsync("/api/tickets",
                new { title = "x", description = "x", severity = "Low", customerId = other.CustomerId })),
            ("alert aanmaken", HttpStatusCode.NotFound, () => analyst.PostAsync("/api/alerts",
                new { title = "x", source = "x", severity = "Low", customerId = other.CustomerId })),
            ("alerts inlezen", HttpStatusCode.NotFound, () => analyst.PostAsync($"/api/alerts/ingest/ocsf?customerId={other.CustomerId}",
                Array.Empty<object>())),
            ("eigen alert aan ticket van andere klant", HttpStatusCode.BadRequest, () => analyst.SendAsync(HttpMethod.Patch,
                $"/api/alerts/{own.AlertId}/link", new { ticketId = other.TicketId })),
            ("rapport van andere klant", HttpStatusCode.NotFound, () => analyst.PostAsync("/api/reports/export-requests",
                new { period = 30, customerId = other.CustomerId })),
            ("zichzelf toegang geven", HttpStatusCode.Forbidden, () => analyst.PostAsync($"/api/users/{self.Id}/customers",
                new { customerId = other.CustomerId, accessLevel = "FullAccess" })),
            // Een extra customerId bij een eigen ticket wordt genegeerd: het ticket blijft bij Alpha.
            ("status met customerId", HttpStatusCode.OK, () => analyst.SendAsync(HttpMethod.Patch,
                $"/api/tickets/{own.TicketId}/status", new { status = TicketStatuses.Open, customerId = other.CustomerId, tenant_id = other.CustomerId }))
        };

        foreach (var (name, expected, send) in requests)
        {
            using var response = await send();
            Assert.Equal((name, expected), (name, response.StatusCode));
            Assert.DoesNotContain(Gamma, await response.Content.ReadAsStringAsync());
        }

        var (tickets, alerts, access, owner) = await WithDatabaseAsync(async context => (
            await context.Tickets.CountAsync(t => t.CustomerId == other.CustomerId),
            await context.Alerts.CountAsync(a => a.CustomerId == other.CustomerId),
            await context.TenantAccesses.CountAsync(t => t.UserId == self.Id && t.CustomerId == other.CustomerId),
            await context.Tickets.Where(t => t.Id == own.TicketId).Select(t => t.CustomerId).SingleAsync()));
        Assert.Equal((1, 1, 0, own.CustomerId), (tickets, alerts, access, owner));
    }

    private static string[] DetailPaths(CustomerData data) =>
    [
        $"/api/tickets/{data.TicketId}", $"/api/tickets/{data.TicketId}/history", $"/api/tickets/{data.TicketId}/assignees",
        $"/api/tickets/{data.TicketId}/tasks", $"/api/tickets/{data.TicketId}/observables", $"/api/tickets/{data.TicketId}/messages",
        $"/api/tickets/{data.TicketId}/evidence", $"/api/tickets/{data.TicketId}/evidence/{data.EvidenceId}/download",
        $"/api/alerts/{data.AlertId}", $"/api/customers/{data.CustomerId}", $"/api/customers/{data.CustomerId}/sla"
    ];

    // Elk adres met een id van deze klant geeft 404, zonder gegevens.
    private static async Task AssertHiddenAsync(ApiClient client, CustomerData data)
    {
        foreach (var path in DetailPaths(data))
        {
            using var response = await client.GetAsync(path);
            Assert.Equal((path, HttpStatusCode.NotFound), (path, response.StatusCode));
            Assert.DoesNotContain(data.CustomerName, await response.Content.ReadAsStringAsync());
        }
    }

    private static async Task AssertVisibleAsync(ApiClient client, CustomerData data, HttpStatusCode expected, params string[] paths)
    {
        foreach (var path in paths)
        {
            using var response = await client.GetAsync($"/api/tickets/{data.TicketId}{path}");
            Assert.Equal((path, expected), (path, response.StatusCode));
            Assert.Contains(data.CustomerName, await response.Content.ReadAsStringAsync());
        }
    }

    private static async Task AssertListsContainAsync(ApiClient client, string[] visible, string[] hidden)
    {
        foreach (var path in Lists)
        {
            using var response = await client.GetAsync(path);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Equal((path, HttpStatusCode.OK), (path, response.StatusCode));
            Assert.All(hidden, customer => Assert.False(body.Contains(customer), $"{path} bevat gegevens van {customer}"));

            // De dry-run geeft alleen aantallen terug, geen namen.
            if (path != "/api/retention/dry-run")
            {
                Assert.All(visible, customer => Assert.True(body.Contains(customer), $"{path} mist gegevens van {customer}"));
            }
        }

        // Aantallen bevatten geen klantnaam, dus die controleren we apart.
        using var stats = await client.GetAsync("/api/stats/alerts");
        Assert.Equal(visible.Length, (await ApiClient.JsonAsync(stats)).GetProperty("openCount").GetInt32());
    }

    // Elke wijziging op gegevens van een klant zonder toegang geeft 404 en verandert niets.
    private async Task AssertUnchangedAsync(ApiClient client, CustomerData data)
    {
        var ticket = $"/api/tickets/{data.TicketId}";
        var alert = $"/api/alerts/{data.AlertId}";
        var changes = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Patch, $"{ticket}/status", new { status = TicketStatuses.Open }),
            (HttpMethod.Patch, $"{ticket}/assign", new { assignedUserId = (Guid?)null }),
            (HttpMethod.Patch, $"{ticket}/escalate", new { reason = "x" }),
            (HttpMethod.Patch, $"{ticket}/handover", new { toUserId = Guid.NewGuid(), explanation = "x" }),
            (HttpMethod.Post, $"{ticket}/tasks", new { title = "x" }),
            (HttpMethod.Post, $"{ticket}/messages", new { message = "x", isInternal = false }),
            (HttpMethod.Post, $"{ticket}/observables", new { type = "Domain", value = "x", verdict = "Clean", context = "" }),
            (HttpMethod.Post, $"{ticket}/evidence", new MultipartFormDataContent
            {
                { new ByteArrayContent([1]), "file", "bewijs.txt" },
                { new StringContent("30"), "retentionDays" }
            }),
            (HttpMethod.Patch, $"{alert}/assign", new { assignedUserId = (Guid?)null }),
            (HttpMethod.Post, $"{alert}/promote", null),
            (HttpMethod.Patch, $"{alert}/false-positive", null),
            (HttpMethod.Patch, $"{alert}/link", new { ticketId = data.TicketId }),
            (HttpMethod.Post, "/api/retention/legal-holds", new { ticketId = data.TicketId, reason = "x" }),
            (HttpMethod.Delete, $"/api/retention/legal-holds/{data.TicketId}", null)
        };
        var before = await SnapshotAsync(data);

        foreach (var (method, path, body) in changes)
        {
            using var response = await client.SendAsync(method, path, body);
            Assert.Equal((path, HttpStatusCode.NotFound), (path, response.StatusCode));
            Assert.DoesNotContain(data.CustomerName, await response.Content.ReadAsStringAsync());
        }

        Assert.Equal(before, await SnapshotAsync(data));
    }

    private Task<string> SnapshotAsync(CustomerData data) => WithDatabaseAsync(async context => JsonSerializer.Serialize(new
    {
        Ticket = await context.Tickets.Where(t => t.CustomerId == data.CustomerId)
            .Select(t => new { t.Id, t.Status, t.Tier, t.AssignedUserId, t.LegalHoldReason, Tasks = t.Tasks.Count, Messages = t.Communications.Count,
                Observables = t.Observables.Count, Evidence = t.Evidence.Count, History = t.History.Count }).ToListAsync(),
        Alerts = await context.Alerts.Where(a => a.CustomerId == data.CustomerId)
            .Select(a => new { a.Id, a.Status, a.TicketId, a.AssignedUserId }).ToListAsync()
    }));

    // Een foutantwoord heeft per verzoek een eigen traceId; die laten we weg bij het vergelijken.
    private static async Task<string> BodyWithoutTraceAsync(HttpResponseMessage response) =>
        string.Join(",", (await ApiClient.JsonAsync(response)).EnumerateObject()
            .Where(property => property.Name != "traceId").Select(property => property.ToString()));

    private static async Task<int[]> IdsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).EnumerateArray().Select(item => item.GetProperty("id").GetInt32()).ToArray();
    }

    private Task GrantAllPermissionsAsync(TestAccount account) => WithDatabaseAsync(async context =>
    {
        var user = await context.Users.Include(u => u.DirectPermissions).SingleAsync(u => u.Email == account.Email);
        user.DirectPermissions = await context.Permissions.Where(p => AllPermissions.Contains(p.Key)).ToListAsync();
        return await context.SaveChangesAsync();
    });

    private Task AddAccessAsync(TestAccount account, string customerName, AccessLevel level) => WithDatabaseAsync(async context =>
    {
        context.TenantAccesses.Add(new TenantAccess
        {
            User = await context.Users.SingleAsync(u => u.Email == account.Email),
            Customer = await context.Customers.SingleAsync(c => c.Name == customerName),
            AccessLevel = level,
            GrantedAt = DateTime.UtcNow.AddDays(-1)
        });
        return await context.SaveChangesAsync();
    });

    // Eén ticket met alles erop en eraan, één open alert en één auditregel voor deze klant.
    private Task<CustomerData> AddDataAsync(string customerName) => WithDatabaseAsync(async context =>
    {
        var now = DateTime.UtcNow;
        var customer = await context.Customers.SingleAsync(c => c.Name == customerName);
        var author = await context.Users.SingleAsync(u => u.Email == Erim.Email);
        var evidence = new EvidenceFile
        {
            FileName = $"{customerName}.txt", ContentType = "text/plain", SizeBytes = 1, Content = [1], UploadedAt = now, UploadedBy = author
        };
        var ticket = new Ticket
        {
            Title = $"Ticket van {customerName}", Description = customerName, Status = TicketStatuses.New, Priority = "Low",
            CreatedAt = now, Customer = customer, LegalHoldReason = customerName, LegalHoldSince = now,
            Tasks = { new CaseTask { Title = customerName, CreatedAt = now } },
            Observables = { new Observable { Type = "Domain", Value = customerName, Verdict = "Clean", CreatedAt = now } },
            Communications = { new Communication { Message = customerName, IsInternal = false, CreatedAt = now, User = author } },
            History = { new TicketHistory { Action = customerName, Timestamp = now, User = author } },
            Evidence = { evidence }
        };
        var alert = new Alert
        {
            Title = customerName, Source = customerName, SourceDetail = customerName, Status = "New", Timestamp = now, Customer = customer
        };
        context.AddRange(ticket, alert, new AuditLog
        {
            OccurredAt = now, Actor = author, ActorName = author.Name, Category = AuditCategory.Case,
            Action = "Case created", TargetName = customerName, Customer = customer
        });
        await context.SaveChangesAsync();
        return new CustomerData(customerName, customer.Id, ticket.Id, alert.Id, evidence.Id);
    });

    private sealed record CustomerData(string CustomerName, int CustomerId, int TicketId, int AlertId, int EvidenceId);
}
