using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authorization;

public sealed class AccessRequestTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";
    private const string Gamma = "Test Energy Gamma";

    [Fact]
    public async Task Employee_CanRequestAccessAndSeesOnlyOwnRequests()
    {
        await AddRequestAsync(Stijn, Gamma);
        var beta = await CustomerIdAsync(Beta);
        using var analyst = await SignInAsync(Boran);

        using var created = await analyst.PostAsync("/api/access-requests",
            new { customerId = beta, reason = "  Investigate Beta  ", durationInHours = 4 });
        using var mine = await analyst.GetAsync("/api/access-requests/mine");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var request = Assert.Single((await ApiClient.JsonAsync(mine)).EnumerateArray());
        Assert.Equal((Beta, "Investigate Beta", 4, "Pending"), (request.GetProperty("customerName").GetString(),
            request.GetProperty("reason").GetString(), request.GetProperty("durationInHours").GetInt32(), request.GetProperty("status").GetString()));
        Assert.Null(await AccessAsync(Boran, Beta));
        Assert.Equal(beta, Assert.Single(await AuditAsync(AuditActions.AccessRequestSubmitted)).CustomerId);
    }

    [Theory]
    [InlineData("", 4)]
    [InlineData("Investigate", 0)]
    [InlineData("Investigate", -1)]
    [InlineData("Investigate", CreateDurationTooLong)]
    public async Task InvalidRequest_IsRejected(string reason, int hours)
    {
        var beta = await CustomerIdAsync(Beta);
        using var analyst = await SignInAsync(Boran);

        using var response = await analyst.PostAsync("/api/access-requests", new { customerId = beta, reason, durationInHours = hours });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await WithDatabaseAsync(context => context.AccessRequests.CountAsync()));
    }

    [Fact]
    public async Task ExistingAccessOrOpenRequest_CannotBeRequestedAgain()
    {
        await AddRequestAsync(Boran, Beta);
        using var analyst = await SignInAsync(Boran);

        using var alreadyAccess = await RequestAsync(analyst, Alpha);
        using var alreadyPending = await RequestAsync(analyst, Beta);
        using var available = await analyst.GetAsync("/api/access-requests/customers");

        Assert.Equal(HttpStatusCode.Conflict, alreadyAccess.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, alreadyPending.StatusCode);
        Assert.Equal([Gamma], (await ApiClient.JsonAsync(available)).EnumerateArray().Select(c => c.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task InactiveOrMissingCustomer_CannotBeRequested()
    {
        await WithDatabaseAsync(async context =>
        {
            (await context.Customers.SingleAsync(c => c.Name == Gamma)).Status = CustomerStatus.Inactive;
            return await context.SaveChangesAsync();
        });
        using var analyst = await SignInAsync(Boran);

        using var inactive = await RequestAsync(analyst, Gamma);
        using var missing = await analyst.PostAsync("/api/access-requests", new { customerId = 999999, reason = "x", durationInHours = 1 });
        using var available = await analyst.GetAsync("/api/access-requests/customers");

        Assert.Equal(HttpStatusCode.NotFound, inactive.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.DoesNotContain(Gamma, await available.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("Mesto")]
    [InlineData("Erim")]
    public async Task CustomersAndSuperusers_CannotUseEmployeeRequestEndpoints(string key)
    {
        using var client = await SignInAsync(TestDataSet.Account(key));

        foreach (var path in new[] { "mine", "my-customers", "customers" })
        {
            using var response = await client.GetAsync($"/api/access-requests/{path}");
            Assert.Equal((path, HttpStatusCode.Forbidden), (path, response.StatusCode));
            Assert.DoesNotContain(Alpha, await response.Content.ReadAsStringAsync());
        }

        using var created = await RequestAsync(client, Alpha);
        Assert.Equal(HttpStatusCode.Forbidden, created.StatusCode);
    }

    [Theory]
    [InlineData("Boran")]
    [InlineData("Stijn")]
    [InlineData("Mesto")]
    public async Task OnlySuperusers_CanViewAndDecideRequests(string key)
    {
        var id = await AddRequestAsync(Boran, Beta);
        using var client = await SignInAsync(TestDataSet.Account(key));

        using var list = await client.GetAsync("/api/access-requests");
        using var approve = await client.PostAsync($"/api/access-requests/{id}/approve", new { accessLevel = "FullAccess" });
        using var reject = await client.PostAsync($"/api/access-requests/{id}/reject");

        Assert.All([list, approve, reject], response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
        Assert.Null(await AccessAsync(Boran, Beta));
        Assert.Equal(AccessRequestStatus.Pending, (await RequestAsync(id)).Status);
    }

    [Theory]
    [InlineData(null, AccessLevel.ReadOnly)]
    [InlineData("ReadOnly", AccessLevel.ReadOnly)]
    [InlineData("FullAccess", AccessLevel.FullAccess)]
    public async Task Approve_GivesTemporaryAccessWithChosenLevel(string? level, AccessLevel expected)
    {
        var id = await AddRequestAsync(Boran, Beta, hours: 4);
        var beta = await CustomerIdAsync(Beta);
        using var analyst = await SignInAsync(Boran);
        using var administrator = await SignInAsync(Erim);
        using var before = await analyst.GetAsync($"/api/tickets?customerId={beta}");

        using var approved = await administrator.PostAsync($"/api/access-requests/{id}/approve", level is null ? null : new { accessLevel = level });

        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        var access = await AccessAsync(Boran, Beta);
        Assert.NotNull(access);
        Assert.Equal((expected, (Guid?)(await UserAsync(Erim)).Id), (access.AccessLevel, access.GrantedById));
        Assert.NotNull(access.ExpiresAt);
        Assert.InRange(access.ExpiresAt.Value, DateTime.UtcNow.AddHours(3.9), DateTime.UtcNow.AddHours(4.1));
        var request = await RequestAsync(id);
        Assert.Equal((AccessRequestStatus.Approved, (Guid?)(await UserAsync(Erim)).Id), (request.Status, request.DecidedById));
        Assert.Contains(expected.ToString(), Assert.Single(await AuditAsync(AuditActions.AccessRequestApproved)).Details);

        using var mine = await analyst.GetAsync("/api/access-requests/my-customers");
        Assert.Contains(Beta, await mine.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Reject_GivesNoAccess()
    {
        var id = await AddRequestAsync(Boran, Beta);
        using var administrator = await SignInAsync(Erim);

        using var rejected = await administrator.PostAsync($"/api/access-requests/{id}/reject");
        using var open = await administrator.GetAsync("/api/access-requests");

        Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);
        Assert.Null(await AccessAsync(Boran, Beta));
        Assert.Equal(AccessRequestStatus.Rejected, (await RequestAsync(id)).Status);
        Assert.Empty((await ApiClient.JsonAsync(open)).EnumerateArray());
        Assert.Single(await AuditAsync(AuditActions.AccessRequestRejected));
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("reject")]
    public async Task DecidedOrMissingRequest_CannotBeDecided(string action)
    {
        var id = await AddRequestAsync(Boran, Beta);
        using var administrator = await SignInAsync(Erim);
        using var first = await administrator.PostAsync($"/api/access-requests/{id}/reject");

        using var again = await administrator.PostAsync($"/api/access-requests/{id}/{action}");
        using var missing = await administrator.PostAsync($"/api/access-requests/999999/{action}");

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Null(await AccessAsync(Boran, Beta));
    }

    [Fact]
    public async Task Approve_WithUnknownAccessLevel_IsRejected()
    {
        var id = await AddRequestAsync(Boran, Beta);
        using var administrator = await SignInAsync(Erim);

        using var response = await administrator.PostAsync($"/api/access-requests/{id}/approve", new { accessLevel = 99 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(await AccessAsync(Boran, Beta));
    }

    [Fact]
    public async Task ExpiredAccess_CanBeRequestedAndRenewed()
    {
        await SetAccessAsync(Boran, Beta, AccessLevel.FullAccess, DateTime.UtcNow.AddDays(-1));
        using var analyst = await SignInAsync(Boran);
        using var administrator = await SignInAsync(Erim);

        using var created = await RequestAsync(analyst, Beta);
        var id = (await ApiClient.JsonAsync(created)).GetProperty("id").GetInt32();
        using var approved = await administrator.PostAsync($"/api/access-requests/{id}/approve", new { accessLevel = "ReadOnly" });

        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        var access = await AccessAsync(Boran, Beta);
        Assert.Equal(AccessLevel.ReadOnly, access!.AccessLevel);
        Assert.InRange(access.ExpiresAt!.Value, DateTime.UtcNow.AddHours(3.9), DateTime.UtcNow.AddHours(4.1));
    }

    [Fact]
    public async Task TemporaryFullAccess_DoesNotBecomePermanentForUserWithPermanentReadOnly()
    {
        var id = await AddRequestAsync(Boran, Beta, hours: 4);
        await SetAccessAsync(Boran, Beta, AccessLevel.ReadOnly, expiresAt: null);
        using var administrator = await SignInAsync(Erim);

        using var approved = await administrator.PostAsync($"/api/access-requests/{id}/approve", new { accessLevel = "FullAccess" });

        var access = await AccessAsync(Boran, Beta);
        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);
        Assert.Equal((AccessLevel.ReadOnly, (DateTime?)null), (access!.AccessLevel, access.ExpiresAt));
        Assert.Equal(AccessRequestStatus.Pending, (await RequestAsync(id)).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(24)]
    public async Task Approve_DoesNotLowerActiveFullAccess(int? remainingHours)
    {
        var id = await AddRequestAsync(Boran, Beta, hours: 4);
        await SetAccessAsync(Boran, Beta, AccessLevel.FullAccess, remainingHours is int hours ? DateTime.UtcNow.AddHours(hours) : null);
        var before = await AccessAsync(Boran, Beta);
        using var administrator = await SignInAsync(Erim);

        using var approved = await administrator.PostAsync($"/api/access-requests/{id}/approve", new { accessLevel = "ReadOnly" });
        using var rejected = await administrator.PostAsync($"/api/access-requests/{id}/reject");

        var after = await AccessAsync(Boran, Beta);
        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);
        Assert.Equal((before!.AccessLevel, before.ExpiresAt), (after!.AccessLevel, after.ExpiresAt));
        Assert.Empty(await AuditAsync(AuditActions.AccessRequestApproved));
    }

    [Fact]
    public async Task Approve_DoesNotGiveEmployeeAccessToUserWhoBecameCustomer()
    {
        var id = await AddRequestAsync(Yannick, Beta);
        var alpha = await CustomerIdAsync(Alpha);
        var user = await UserAsync(Yannick);
        using var administrator = await SignInAsync(Erim);
        using var changed = await administrator.PutAsync($"/api/users/{user.Id}", new { email = user.Email, role = "Customer", customerId = alpha });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        using var approved = await administrator.PostAsync($"/api/access-requests/{id}/approve");

        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);
        Assert.Null(await AccessAsync(Yannick, Beta));
        Assert.Equal(AccessRequestStatus.Pending, (await RequestAsync(id)).Status);
    }

    private const int CreateDurationTooLong = DTOs.CreateAccessRequestDto.MaxDurationInHours + 1;

    private async Task<HttpResponseMessage> RequestAsync(ApiClient client, string customer) =>
        await client.PostAsync("/api/access-requests",
            new { customerId = await CustomerIdAsync(customer), reason = "Investigation", durationInHours = 4 });

    private Task<AccessRequest> RequestAsync(int id) =>
        WithDatabaseAsync(context => context.AccessRequests.AsNoTracking().SingleAsync(r => r.Id == id));

    private Task<int> CustomerIdAsync(string name) =>
        WithDatabaseAsync(context => context.Customers.Where(c => c.Name == name).Select(c => c.Id).SingleAsync());

    private Task<TenantAccess?> AccessAsync(TestAccount account, string customer) => WithDatabaseAsync(context =>
        context.TenantAccesses.AsNoTracking().SingleOrDefaultAsync(t => t.User.Email == account.Email && t.Customer.Name == customer));

    private Task<int> AddRequestAsync(TestAccount account, string customer, int hours = 4) => WithDatabaseAsync(async context =>
    {
        var request = new AccessRequest
        {
            User = await context.Users.SingleAsync(u => u.Email == account.Email),
            Customer = await context.Customers.SingleAsync(c => c.Name == customer),
            Reason = "Investigation", DurationInHours = hours, Status = AccessRequestStatus.Pending, RequestedAt = DateTime.UtcNow
        };
        context.AccessRequests.Add(request);
        await context.SaveChangesAsync();
        return request.Id;
    });

    private Task SetAccessAsync(TestAccount account, string customer, AccessLevel level, DateTime? expiresAt) => WithDatabaseAsync(async context =>
    {
        context.TenantAccesses.Add(new TenantAccess
        {
            User = await context.Users.SingleAsync(u => u.Email == account.Email),
            Customer = await context.Customers.SingleAsync(c => c.Name == customer),
            AccessLevel = level, GrantedAt = DateTime.UtcNow.AddDays(-2), ExpiresAt = expiresAt
        });
        return await context.SaveChangesAsync();
    });
}
