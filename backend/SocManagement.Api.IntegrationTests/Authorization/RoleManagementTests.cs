using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authorization;

public sealed class RoleManagementTests(SqlServerFixture database) : AuthenticationTest(database), IAsyncLifetime
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";
    private const string CustomRole = "Integration test role";

    async Task IAsyncLifetime.DisposeAsync()
    {
        await WithDatabaseAsync(async context =>
        {
            foreach (var role in await context.Roles.Include(r => r.Permissions).Where(r => r.Key.StartsWith("custom_")).ToListAsync())
            {
                await context.Users.Where(u => u.RoleId == role.Id).ExecuteDeleteAsync();
                context.Roles.Remove(role);
            }

            return await context.SaveChangesAsync();
        });
        await DisposeAsync();
    }

    [Fact]
    public async Task CustomRole_CanBeCreatedRenamedAndDeleted()
    {
        using var administrator = await SignInAsync(Erim);

        using var created = await CreateRoleAsync(administrator, $"  {CustomRole}  ", Permissions.Tickets.Read);
        var role = await RoleAsync(CustomRole);
        using var duplicate = await CreateRoleAsync(administrator, CustomRole, Permissions.Tickets.Read);
        using var renamed = await administrator.PutAsync("/api/roles/permissions",
            new { name = role!.Key, displayName = "Integration test renamed", permissions = new[] { Permissions.Alerts.Read } });
        var after = await RoleAsync("Integration test renamed");
        using var deleted = await administrator.DeleteAsync($"/api/roles/{role.Key}");
        using var deletedAgain = await administrator.DeleteAsync($"/api/roles/{role.Key}");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal([Permissions.Tickets.Read], role.Permissions.Select(p => p.Key));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, renamed.StatusCode);
        Assert.Equal((role.Key, Permissions.Alerts.Read), (after!.Key, Assert.Single(after.Permissions).Key));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
        foreach (var action in new[] { AuditActions.RoleCreated, AuditActions.RoleRenamed, AuditActions.PermissionsChanged, AuditActions.RoleDeleted })
        {
            Assert.Single(await AuditAsync(action));
        }
    }

    [Theory]
    [InlineData(Permissions.Roles.Manage)]
    [InlineData(Permissions.Users.ResetMfa)]
    [InlineData("does.not.exist")]
    public async Task SuperuserOnlyOrUnknownPermission_CannotBeAssigned(string permission)
    {
        var user = await UserAsync(Yannick);
        using var administrator = await SignInAsync(Erim);

        using var newRole = await CreateRoleAsync(administrator, CustomRole, Permissions.Tickets.Read, permission);
        using var existingRole = await administrator.PutAsync("/api/roles/permissions", new { name = "Tier1", permissions = new[] { permission } });
        using var direct = await administrator.PutAsync($"/api/roles/users/{user.Id}", new { name = "Tier1", permissions = new[] { permission } });

        Assert.All([newRole, existingRole, direct], response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
        Assert.Null(await RoleAsync(CustomRole));
        Assert.Empty(await DirectPermissionsAsync(user.Id));
    }

    [Fact]
    public async Task SuperuserRole_IsProtected()
    {
        var superuser = await UserAsync(Nazih);
        var analyst = await UserAsync(Yannick);
        using var administrator = await SignInAsync(Erim);

        using var delete = await administrator.DeleteAsync("/api/roles/Superuser");
        using var permissions = await administrator.PutAsync("/api/roles/permissions", new { name = "Superuser", permissions = Array.Empty<string>() });
        using var demote = await administrator.PutAsync($"/api/roles/users/{superuser.Id}", new { name = "Tier1", permissions = Array.Empty<string>() });
        using var promote = await administrator.PutAsync($"/api/roles/users/{analyst.Id}", new { name = "Superuser", permissions = Array.Empty<string>() });

        Assert.All([delete, permissions, demote, promote], response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
        Assert.Equal((superuser.RoleId, analyst.RoleId), ((await UserAsync(Nazih)).RoleId, (await UserAsync(Yannick)).RoleId));
    }

    [Fact]
    public async Task RoleInUse_CannotBeDeleted()
    {
        using var administrator = await SignInAsync(Erim);

        using var response = await administrator.DeleteAsync("/api/roles/Tier2");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("1 user", await response.Content.ReadAsStringAsync());
        Assert.True(await WithDatabaseAsync(context => context.Roles.AnyAsync(r => r.Key == "Tier2")));
    }

    [Fact]
    public async Task InvalidRoleChanges_AreRejected()
    {
        using var administrator = await SignInAsync(Erim);
        var taken = await WithDatabaseAsync(context => context.Roles.Where(r => r.Key == "Tier2").Select(r => r.Name).SingleAsync());

        using var unknown = await administrator.PutAsync("/api/roles/permissions", new { name = "Unknown", permissions = Array.Empty<string>() });
        using var blank = await administrator.PutAsync("/api/roles/permissions", new { name = "Tier1", displayName = "   ", permissions = Array.Empty<string>() });
        using var duplicate = await administrator.PutAsync("/api/roles/permissions", new { name = "Tier1", displayName = taken, permissions = Array.Empty<string>() });

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("\t")]
    public async Task BlankRoleName_CannotBeCreated(string name)
    {
        using var administrator = await SignInAsync(Erim);

        using var response = await CreateRoleAsync(administrator, name, Permissions.Tickets.Read);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UserAccess_ShowsAndChangesRoleAndDirectPermissions()
    {
        var user = await UserAsync(Boran);
        using var administrator = await SignInAsync(Erim);
        using var analyst = await SignInAsync(Boran);
        using var auditBefore = await analyst.GetAsync("/api/audit-log");

        using var before = await administrator.GetAsync($"/api/roles/users/{user.Id}");
        using var changed = await administrator.PutAsync($"/api/roles/users/{user.Id}",
            new { name = "Tier1", permissions = new[] { Permissions.Reports.Read, Permissions.Reports.Read } });
        using var auditAfter = await analyst.GetAsync("/api/audit-log");
        using var reportsAfter = await analyst.GetAsync("/api/reports");

        var access = await ApiClient.JsonAsync(before);
        Assert.Equal("Tier2", access.GetProperty("name").GetString());
        Assert.Equal([Permissions.Audit.Read], access.GetProperty("permissions").Deserialize<string[]>());
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal([Permissions.Reports.Read], await DirectPermissionsAsync(user.Id));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Forbidden, HttpStatusCode.OK),
            (auditBefore.StatusCode, auditAfter.StatusCode, reportsAfter.StatusCode));
        Assert.Equal("Tier2 -> Tier1", Assert.Single(await AuditAsync(AuditActions.RoleAssigned)).Details);
        Assert.Single(await AuditAsync(AuditActions.DirectPermissionsChanged));
    }

    [Fact]
    public async Task CustomerRole_RequiresCustomerAndNoEmployeeAccess()
    {
        var withoutAccess = await UserAsync(Yannick);
        var withAccess = await UserAsync(Boran);
        var beta = await WithDatabaseAsync(context => context.Customers.Where(c => c.Name == Beta).Select(c => c.Id).SingleAsync());
        using var administrator = await SignInAsync(Erim);
        Task<HttpResponseMessage> AssignAsync(Guid id, string role, int? customerId) =>
            administrator.PutAsync($"/api/roles/users/{id}", new { name = role, permissions = Array.Empty<string>(), customerId });

        using var noCustomer = await AssignAsync(withoutAccess.Id, "Customer", null);
        using var unknownCustomer = await AssignAsync(withoutAccess.Id, "Customer", 999999);
        using var employee = await AssignAsync(withAccess.Id, "Customer", beta);
        using var valid = await AssignAsync(withoutAccess.Id, "Customer", beta);
        var asCustomer = (await UserAsync(Yannick)).CustomerId;
        using var back = await AssignAsync(withoutAccess.Id, "Tier1", beta);

        Assert.All([noCustomer, unknownCustomer, employee], response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
        Assert.Equal(beta, asCustomer);
        Assert.Equal(HttpStatusCode.NoContent, back.StatusCode);
        Assert.Null((await UserAsync(Yannick)).CustomerId);
    }

    [Fact]
    public async Task UnknownUserOrRole_IsRejected()
    {
        var user = await UserAsync(Yannick);
        using var administrator = await SignInAsync(Erim);

        using var get = await administrator.GetAsync($"/api/roles/users/{Guid.NewGuid()}");
        using var put = await administrator.PutAsync($"/api/roles/users/{Guid.NewGuid()}", new { name = "Tier1", permissions = Array.Empty<string>() });
        using var role = await administrator.PutAsync($"/api/roles/users/{user.Id}", new { name = "Unknown", permissions = Array.Empty<string>() });

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, role.StatusCode);
    }

    [Fact]
    public async Task CustomerAccess_CanBeGrantedChangedListedAndRevoked()
    {
        var user = await UserAsync(Yannick);
        var alpha = await WithDatabaseAsync(context => context.Customers.Where(c => c.Name == Alpha).Select(c => c.Id).SingleAsync());
        var path = $"/api/users/{user.Id}/customers";
        using var administrator = await SignInAsync(Erim);

        using var granted = await administrator.PostAsync(path, new { customerId = alpha });
        using var raised = await administrator.PostAsync(path, new { customerId = alpha, accessLevel = "FullAccess" });
        using var list = await administrator.GetAsync(path);
        using var revoked = await administrator.DeleteAsync($"{path}/{alpha}");
        using var revokedAgain = await administrator.DeleteAsync($"{path}/{alpha}");

        Assert.Equal(HttpStatusCode.Created, granted.StatusCode);
        Assert.Equal(HttpStatusCode.Created, raised.StatusCode);
        var item = Assert.Single((await ApiClient.JsonAsync(list)).EnumerateArray());
        Assert.Equal((Alpha, "FullAccess", Erim.Name), (item.GetProperty("name").GetString(),
            item.GetProperty("accessLevel").GetString(), item.GetProperty("grantedByName").GetString()));
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NotFound), (revoked.StatusCode, revokedAgain.StatusCode));
        Assert.Equal(["Access level ReadOnly", "Access level ReadOnly -> FullAccess"],
            (await AuditAsync(AuditActions.CustomerAccessGranted)).Select(entry => entry.Details));
        Assert.Single(await AuditAsync(AuditActions.CustomerAccessRevoked));
    }

    [Fact]
    public async Task InvalidCustomerAccess_IsRejected()
    {
        var employee = (await UserAsync(Yannick)).Id;
        var customerUser = (await UserAsync(Mesto)).Id;
        var alpha = await WithDatabaseAsync(context => context.Customers.Where(c => c.Name == Alpha).Select(c => c.Id).SingleAsync());
        var before = await WithDatabaseAsync(context => context.TenantAccesses.CountAsync());
        using var administrator = await SignInAsync(Erim);

        foreach (var (user, body, expected) in new (Guid, object, HttpStatusCode)[]
                 {
                     (customerUser, new { customerId = alpha }, HttpStatusCode.BadRequest),
                     (employee, new { customerId = 999999 }, HttpStatusCode.NotFound),
                     (Guid.NewGuid(), new { customerId = alpha }, HttpStatusCode.NotFound),
                     (employee, new { customerId = alpha, accessLevel = 99 }, HttpStatusCode.BadRequest)
                 })
        {
            using var response = await administrator.PostAsync($"/api/users/{user}/customers", body);
            Assert.Equal((body.ToString(), expected), (body.ToString(), response.StatusCode));
        }

        using var unknown = await administrator.GetAsync($"/api/users/{Guid.NewGuid()}/customers");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(before, await WithDatabaseAsync(context => context.TenantAccesses.CountAsync()));
    }

    private static Task<HttpResponseMessage> CreateRoleAsync(ApiClient client, string name, params string[] permissions) =>
        client.PostAsync("/api/roles", new { name, permissions });

    private Task<Role?> RoleAsync(string name) => WithDatabaseAsync(context =>
        context.Roles.AsNoTracking().Include(r => r.Permissions).SingleOrDefaultAsync(r => r.Name == name));

    private Task<List<string>> DirectPermissionsAsync(Guid id) => WithDatabaseAsync(context =>
        context.Users.Where(u => u.Id == id).SelectMany(u => u.DirectPermissions).Select(p => p.Key).ToListAsync());
}
