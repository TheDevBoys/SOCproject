using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class AuthorizationTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private static readonly string[] AnonymousEndpoints =
    [
        "POST api/auth/forgot-password", "POST api/auth/login", "POST api/auth/logout", "POST api/auth/reset-password",
        "POST api/auth/reset-password/validate", "GET health", "POST api/invitations/accept", "GET api/invitations/validate"
    ];

    [Fact]
    public void OnlyKnownEndpoints_AllowAnonymousAccess()
    {
        var endpoints = Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .SelectMany(endpoint => endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods
                .Select(method => $"{method} {endpoint.RoutePattern.RawText}"));

        Assert.Equal(AnonymousEndpoints.Order(), endpoints.Order());
    }

    [Fact]
    public async Task EveryProtectedEndpoint_RejectsAnonymousRequests()
    {
        using var client = Api.CreateApiClient();
        var endpoints = Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .ToList();
        Assert.NotEmpty(endpoints);

        foreach (var endpoint in endpoints)
        {
            var path = Regex.Replace(endpoint.RoutePattern.RawText!, @"\{[^}]*guid\}", Guid.NewGuid().ToString());
            path = "/" + Regex.Replace(path, @"\{[^}]*\}", "1");
            var method = endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods[0];

            using var response = await client.SendAsync(new HttpMethod(method), path);

            Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests,
                $"{method} {path} returned {(int)response.StatusCode}");
        }
    }

    [Fact]
    public async Task Permissions_DecideAccessPerRole()
    {
        var expectations = new (TestData.TestAccount Account, HttpStatusCode Users, HttpStatusCode Audit, HttpStatusCode Roles)[]
        {
            (Erim, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK),
            (Boran, HttpStatusCode.Forbidden, HttpStatusCode.OK, HttpStatusCode.Forbidden),
            (Stijn, HttpStatusCode.OK, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
            (Mesto, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)
        };

        foreach (var (account, users, audit, roles) in expectations)
        {
            using var client = await SignInAsync(account);
            using var usersResponse = await client.GetAsync("/api/users");
            using var auditResponse = await client.GetAsync("/api/audit-log");
            using var rolesResponse = await client.GetAsync("/api/roles");

            Assert.Equal((account.Key, users, audit, roles),
                (account.Key, usersResponse.StatusCode, auditResponse.StatusCode, rolesResponse.StatusCode));
        }
    }

    [Fact]
    public async Task ChangedPermissions_ApplyToExistingSession()
    {
        using var administrator = await SignInAsync(Erim);
        using var manager = await SignInAsync(Stijn);
        using var before = await manager.GetAsync("/api/users");

        using var changed = await administrator.PutAsync("/api/roles/permissions",
            new { name = "AccountManager", permissions = new[] { Permissions.Customers.Read } });
        using var after = await manager.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, after.StatusCode);
    }

    [Fact]
    public async Task UserManager_CannotEscalatePrivileges()
    {
        using var manager = await SignInAsync(Stijn);
        var stijn = await UserAsync(Stijn);
        var erim = await UserAsync(Erim);

        using var ownRole = await manager.PutAsync($"/api/users/{stijn.Id}", new { email = stijn.Email, role = "Superuser" });
        using var superuserEmail = await manager.PutAsync($"/api/users/{erim.Id}", new { email = "other@devboyzTest.com" });
        using var superuserStatus = await manager.PutAsync($"/api/users/{erim.Id}/status", new { status = "Inactive" });
        using var newSuperuser = await manager.PostAsync("/api/users",
            new { name = "Extra", email = "extra@devboyzTest.com", password = "Fictief-Wachtwoord-123", role = "Superuser" });

        Assert.All([ownRole, superuserEmail, superuserStatus, newSuperuser],
            response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
    }

    [Fact]
    public async Task UsersWithoutReadPermission_SeeOnlyTheirOwnProfile()
    {
        using var client = await SignInAsync(Boran);

        using var own = await client.GetAsync($"/api/users/{(await UserAsync(Boran)).Id}");
        using var other = await client.GetAsync($"/api/users/{(await UserAsync(Stijn)).Id}");

        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
    }

    [Fact]
    public async Task CustomerAssignments_LimitVisibleCustomers()
    {
        using var manager = await SignInAsync(Stijn);
        var beta = await WithDatabaseAsync(context => context.Customers.SingleAsync(customer => customer.Name == "Test Care Beta"));

        using var list = await manager.GetAsync("/api/customers");
        using var expired = await manager.GetAsync($"/api/customers/{beta.Id}");
        var names = (await ApiClient.JsonAsync(list)).EnumerateArray().Select(customer => customer.GetProperty("name").GetString());

        Assert.Equal(["Test Bank Alpha"], names);
        Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
    }
}
