using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

[ApiController]
[Authorize(Policy = Permissions.Roles.Manage)]
[Route("api/roles")]
public class RolesController(SocDbContext context, ILogger<RolesController> logger, IAuditService audit) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetRoles()
    {
        var roles = await context.Roles.AsNoTracking().Include(role => role.Permissions)
            .OrderBy(role => role.Name).ToListAsync();
        var permissions = await context.Permissions.AsNoTracking().ToListAsync();
        var userCounts = await context.Users.GroupBy(user => user.RoleId)
            .Select(group => new { RoleId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.RoleId, group => group.Count);

        return Ok(new
        {
            permissions = Permissions.All.Join(permissions, key => key, permission => permission.Key,
                (_, permission) => new
                {
                    permission.Key,
                    permission.Name,
                    permission.Description,
                    permission.IsAssignable
                }).OrderBy(permission => permission.IsAssignable),
            roles = roles.Select(role => new
            {
                role.Id,
                name = role.Key,
                displayName = role.Name,
                permissions = Permissions.ForRole(role),
                userCount = userCounts.GetValueOrDefault(role.Id)
            })
        });
    }

    [HttpDelete("{name}")]
    public async Task<IActionResult> DeleteRole(string name)
    {
        var role = await context.Roles.Include(role => role.Permissions)
            .SingleOrDefaultAsync(role => role.Key == name);
        if (role is null) return NotFound();
        if (Permissions.IsSuperuser(role)) return Forbid();

        var userCount = await context.Users.CountAsync(user => user.RoleId == role.Id);
        if (userCount > 0) return RoleInUse(userCount);

        context.Roles.Remove(role);
        await audit.AddAsync(RoleEvent(AuditActions.RoleDeleted, role.Key, role.Name, $"Permissions: {Describe(role.Permissions)}"));
        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return RoleInUse(await context.Users.CountAsync(user => user.RoleId == role.Id));
        }

        logger.LogInformation("User {ActorId} deleted role {Role} ({DisplayName}) with permissions {Permissions}",
            ActorId, role.Key, role.Name, Describe(role.Permissions));
        return NoContent();
    }

    [HttpPost]
    public async Task<IActionResult> CreateRole(CreateRoleRequest request)
    {
        var name = request.Name.Trim();
        if (await context.Roles.AnyAsync(role => role.Name == name))
        {
            return Conflict(new { message = "This role already exists." });
        }

        var permissions = await ResolveAssignablePermissionsAsync(request.Permissions);
        if (permissions is null)
        {
            return BadRequest(new { message = UnassignablePermissionMessage });
        }

        var key = $"custom_{Guid.NewGuid():N}"[..20];
        context.Roles.Add(new Role { Key = key, Name = name, Permissions = permissions });
        await audit.AddAsync(RoleEvent(AuditActions.RoleCreated, key, name, $"Permissions: {Describe(permissions)}"));
        await context.SaveChangesAsync();
        logger.LogInformation("User {ActorId} created role {Role} with permissions {Permissions}",
            ActorId, name, Describe(permissions));
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpPut("permissions")]
    public async Task<IActionResult> SetRolePermissions(RoleRequest request)
    {
        var role = await context.Roles.Include(role => role.Permissions)
            .SingleOrDefaultAsync(role => role.Key == request.Name);
        if (role is null) return NotFound();
        if (Permissions.IsSuperuser(role)) return Forbid();

        if (request.DisplayName is not null)
        {
            if (string.IsNullOrWhiteSpace(request.DisplayName))
                return BadRequest(new { message = "Role name cannot be blank." });

            var displayName = request.DisplayName.Trim();
            if (await context.Roles.AnyAsync(other => other.Id != role.Id && other.Name == displayName))
                return Conflict(new { message = "This role already exists." });

            if (role.Name != displayName)
            {
                await audit.AddAsync(RoleEvent(AuditActions.RoleRenamed, role.Key, displayName, $"{role.Name} -> {displayName}"));
            }

            role.Name = displayName;
        }

        var permissions = await ResolveAssignablePermissionsAsync(request.Permissions);
        if (permissions is null) return BadRequest(new { message = UnassignablePermissionMessage });

        var previousPermissions = Describe(role.Permissions);
        role.Permissions = permissions;
        if (previousPermissions != Describe(permissions))
        {
            await audit.AddAsync(RoleEvent(AuditActions.PermissionsChanged, role.Key, role.Name,
                $"{previousPermissions} -> {Describe(permissions)}"));
        }
        await context.SaveChangesAsync();
        logger.LogInformation("User {ActorId} changed permissions for role {Role} from {PreviousPermissions} to {Permissions}",
            ActorId, role.Key, previousPermissions, Describe(permissions));
        return NoContent();
    }

    [HttpGet("users/{id:guid}")]
    public async Task<IActionResult> GetUserAccess(Guid id)
    {
        var user = await context.Users.AsNoTracking().Include(user => user.DirectPermissions).Include(user => user.AccessRole)
            .SingleOrDefaultAsync(user => user.Id == id);
        return user is null ? NotFound() : Ok(new
        {
            name = user.AccessRole.Key,
            roleId = user.RoleId,
            user.CustomerId,
            permissions = user.DirectPermissions
                .Where(permission => permission.IsAssignable && Permissions.All.Contains(permission.Key))
                .Select(permission => permission.Key)
        });
    }

    [HttpPut("users/{id:guid}")]
    public async Task<IActionResult> SetUserAccess(Guid id, RoleRequest request)
    {
        var user = await context.Users.Include(user => user.DirectPermissions).Include(user => user.AccessRole)
            .SingleOrDefaultAsync(user => user.Id == id);
        if (user is null) return NotFound();

        var role = await context.Roles.SingleOrDefaultAsync(role => role.Key == request.Name);
        if (role is null) return BadRequest(new { message = "Select an existing role." });
        if (Permissions.IsSuperuser(user.AccessRole) || Permissions.IsSuperuser(role))
        {
            return Forbid();
        }

        var permissions = await ResolveAssignablePermissionsAsync(request.Permissions);
        if (permissions is null) return BadRequest(new { message = UnassignablePermissionMessage });

        var customerId = role.Key == nameof(UserRole.Customer)
            ? request.CustomerId ?? user.CustomerId
            : null;
        if (role.Key == nameof(UserRole.Customer) &&
            (!await context.Customers.AnyAsync(customer => customer.Id == customerId) ||
             await context.TenantAccesses.AnyAsync(access => access.UserId == id)))
        {
            return BadRequest(new { message = "Customer accounts need an existing customer and cannot have employee customer access." });
        }

        var previousRole = user.AccessRole.Key;
        var previousPermissions = Describe(user.DirectPermissions);
        user.AccessRole = role;
        user.CustomerId = customerId;
        user.DirectPermissions = permissions;
        if (previousRole != role.Key)
        {
            await audit.AddAsync(UserAccessEvent(AuditActions.RoleAssigned, user, $"{previousRole} -> {role.Key}"));
        }
        if (previousPermissions != Describe(permissions))
        {
            await audit.AddAsync(UserAccessEvent(AuditActions.DirectPermissionsChanged, user,
                $"{previousPermissions} -> {Describe(permissions)}"));
        }
        await context.SaveChangesAsync();
        logger.LogInformation(
            "User {ActorId} changed access for user {TargetId} from {PreviousRole} ({PreviousPermissions}) to {Role} ({Permissions})",
            ActorId, id, previousRole, previousPermissions, role.Key, Describe(permissions));
        return NoContent();
    }

    private async Task<List<Permission>?> ResolveAssignablePermissionsAsync(string[] keys)
    {
        var uniqueKeys = keys.Distinct(StringComparer.Ordinal).ToArray();
        if (uniqueKeys.Any(key => !Permissions.All.Contains(key))) return null;

        var permissions = await context.Permissions
            .Where(permission => uniqueKeys.Contains(permission.Key) && permission.IsAssignable)
            .ToListAsync();
        return permissions.Count == uniqueKeys.Length ? permissions : null;
    }

    private const string UnassignablePermissionMessage = "Unknown or non-assignable permission.";

    private ConflictObjectResult RoleInUse(int userCount) => Conflict(new
    {
        message = userCount == 1
            ? "This role is still assigned to 1 user. Assign that user another role before deleting it."
            : $"This role is still assigned to {userCount} users. Assign them another role before deleting it."
    });

    private string? ActorId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    private static AuditEvent RoleEvent(string action, string key, string name, string? details) =>
        new(AuditCategory.RoleManagement, action)
        {
            TargetType = AuditTargets.Role,
            TargetId = key,
            TargetName = name,
            Details = details
        };

    private static AuditEvent UserAccessEvent(string action, User user, string? details) =>
        new(AuditCategory.RoleManagement, action)
        {
            TargetType = AuditTargets.User,
            TargetId = user.Id.ToString(),
            TargetName = user.Name,
            Details = details
        };

    private static string Describe(IEnumerable<Permission> permissions) =>
        string.Join(", ", permissions.Select(permission => permission.Key).Order(StringComparer.Ordinal));

    public record CreateRoleRequest(
        [Required, StringLength(100)] string Name,
        [Required] string[] Permissions);

    public record RoleRequest(
        [Required, StringLength(20)] string Name,
        [Required] string[] Permissions,
        int? CustomerId,
        [StringLength(100, MinimumLength = 1)] string? DisplayName);
}
