using System.Reflection;
using System.Security.Claims;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Auth;

public static class Permissions
{
    public const string ClaimType = "soc.permission";
    public const string RoleClaimType = "soc.role";
    public const string SuperuserRole = nameof(UserRole.Superuser);

    public static class Roles
    {
        public const string Manage = "role.manage";
    }

    public static class Users
    {
        public const string Read = "user.read";
        public const string Create = "user.create";
        public const string Update = "user.update";
        public const string Delete = "user.delete";
        public const string Invite = "user.invite";
        public const string ResetMfa = "user.mfa.reset";
    }

    public static class Customers
    {
        public const string Read = "customer.read";
        public const string Create = "customer.create";
        // Gegevens van een klant wijzigen, ook de status (deactiveren).
        public const string Update = "customer.update";
    }

    public static class Tickets
    {
        public const string Read = "ticket.read";
        public const string Create = "ticket.create";
        // Status wijzigen en escaleren.
        public const string Update = "ticket.update";
        // Een ticket aan een analist toewijzen.
        public const string Assign = "ticket.assign";
    }

    public static class Evidence
    {
        public const string Download = "evidence.download";
        public const string DownloadSensitive = "evidence.download.sensitive";
    }

    public static class Alerts
    {
        public const string Read = "alert.read";
        // Alerts binnenkrijgen (later doet de securitytooling dit).
        public const string Create = "alert.create";
        // Triage: toewijzen, promoten tot case, koppelen of afsluiten als vals alarm.
        public const string Triage = "alert.triage";
    }

    public static class Sla
    {
        // SLA-instellingen van een klant wijzigen. Volgens de standaard-SLA mag dat alleen
        // een Security Coordinator of systeembeheerder: geef dit recht alleen aan die rollen.
        public const string Manage = "sla.manage";
    }

    // Toegang tot de pagina's die nog geen eigen endpoints hebben. Als die endpoints
    // komen, gebruiken ze dezelfde rechten.
    public static class Audit
    {
        public const string Read = "audit.read";
    }

    public static class Retention
    {
        public const string Read = "retention.read";
        // Legal hold zetten en opheffen.
        public const string Manage = "retention.manage";
    }

    public static class Reports
    {
        public const string Read = "report.read";
    }

    public static IReadOnlyList<string> All { get; } = typeof(Permissions).GetNestedTypes()
        .SelectMany(group => group.GetFields(BindingFlags.Public | BindingFlags.Static))
        .Where(field => field.IsLiteral && field.FieldType == typeof(string))
        .Select(field => (string)field.GetRawConstantValue()!)
        .ToArray()
        .AsReadOnly();

    public static bool IsSuperuser(ClaimsPrincipal principal) =>
        principal.HasClaim(RoleClaimType, SuperuserRole);

    public static bool IsSuperuser(Role role) => role.Key == SuperuserRole;

    public static IReadOnlyList<string> SuperuserOnly { get; } = [Roles.Manage, Users.ResetMfa];

    public static bool CanAssignRole(ClaimsPrincipal actor, Role role) =>
        IsSuperuser(actor) ||
        (role.Key == nameof(UserRole.Tier1) &&
         role.Permissions.All(permission => actor.HasClaim(ClaimType, permission.Key)));

    public static IReadOnlyList<string> ForRole(Role role) => Effective(role, []);

    public static IReadOnlyList<string> ForUser(User user) => Effective(user.AccessRole, user.DirectPermissions);

    private static IReadOnlyList<string> Effective(Role role, IEnumerable<Permission> directPermissions)
    {
        if (IsSuperuser(role))
        {
            return All;
        }

        var granted = role.Permissions.Concat(directPermissions)
            .Select(permission => permission.Key)
            .ToHashSet(StringComparer.Ordinal);
        return All.Where(key => !SuperuserOnly.Contains(key) && granted.Contains(key)).ToArray();
    }
}
