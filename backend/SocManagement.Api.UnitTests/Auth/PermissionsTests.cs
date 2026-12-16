using System.Security.Claims;
using SocManagement.Api.Auth;
using SocManagement.Api.Models;

namespace SocManagement.Api.UnitTests.Auth;

public class PermissionsTests
{
    [Fact]
    public void ForUser_GivesSuperuserEveryPermission() =>
        Assert.Equal(Permissions.All, Permissions.ForUser(new User { AccessRole = Role("Superuser") }));

    [Fact]
    public void ForUser_CombinesRoleAndDirectPermissionsWithoutDuplicates()
    {
        var user = new User
        {
            AccessRole = Role("Tier2", Permissions.Tickets.Read, Permissions.Alerts.Read),
            DirectPermissions = [Permission(Permissions.Alerts.Read), Permission(Permissions.Audit.Read)]
        };

        Assert.Equal(
            new[] { Permissions.Alerts.Read, Permissions.Audit.Read, Permissions.Tickets.Read },
            Permissions.ForUser(user).Order());
    }

    [Fact]
    public void ForUser_NeverGrantsSuperuserOnlyOrUnknownPermissions()
    {
        var user = new User
        {
            AccessRole = Role("Tier3", Permissions.Roles.Manage, "unknown.permission"),
            DirectPermissions = [Permission(Permissions.Users.ResetMfa)]
        };

        Assert.Empty(Permissions.ForUser(user));
    }

    [Fact]
    public void ForRole_ReturnsRolePermissions() =>
        Assert.Equal([Permissions.Tickets.Read], Permissions.ForRole(Role("Tier1", Permissions.Tickets.Read)));

    [Fact]
    public void CanAssignRole_LimitsNonSuperusersToTier1WithinOwnPermissions()
    {
        var actor = Principal("AccountManager", Permissions.Tickets.Read);

        Assert.True(Permissions.CanAssignRole(actor, Role("Tier1", Permissions.Tickets.Read)));
        Assert.False(Permissions.CanAssignRole(actor, Role("Tier1", Permissions.Alerts.Read)));
        Assert.False(Permissions.CanAssignRole(actor, Role("Tier2")));
        Assert.False(Permissions.CanAssignRole(actor, Role("Superuser")));
        Assert.True(Permissions.CanAssignRole(Principal("Superuser"), Role("Superuser")));
    }

    private static Role Role(string key, params string[] permissions) =>
        new() { Key = key, Name = key, Permissions = permissions.Select(Permission).ToList() };

    private static Permission Permission(string key) => new() { Key = key };

    private static ClaimsPrincipal Principal(string role, params string[] permissions) =>
        new(new ClaimsIdentity(permissions.Select(permission => new Claim(Permissions.ClaimType, permission))
            .Append(new Claim(Permissions.RoleClaimType, role)), "Test"));
}
