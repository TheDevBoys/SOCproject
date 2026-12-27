using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

// Klantscheiding: rekent uit welke klanten de ingelogde gebruiker mag zien.
public class CustomerScope : ICustomerScope
{
    private readonly SocDbContext _context;
    private readonly ITenantService _tenantService;

    // We gebruiken de TenantService van Mohamad om de TenantAccess op te halen.
    public CustomerScope(SocDbContext context, ITenantService tenantService)
    {
        _context = context;
        _tenantService = tenantService;
    }

    public async Task<List<int>?> GetAllowedCustomerIdsAsync(ClaimsPrincipal user)
    {
        // 1. Superuser: mag alles zien. null betekent "geen filter".
        if (Permissions.IsSuperuser(user))
        {
            return null;
        }

        // Het Id van de ingelogde gebruiker staat in de cookie.
        var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // 2. Klantgebruiker: alleen zijn eigen klant.
        // De rol staat in de cookie als claim "soc.role".
        if (user.HasClaim(Permissions.RoleClaimType, nameof(UserRole.Customer)))
        {
            var customerId = await _context.Users
                .Where(u => u.Id == userId)
                .Select(u => u.CustomerId)
                .FirstOrDefaultAsync();

            // Geen klant gekoppeld? Dan mag hij niets zien: een lege lijst.
            return customerId.HasValue ? new List<int> { customerId.Value } : new List<int>();
        }

        // 3. Medewerker: de klanten uit zijn TenantAccess.
        return await _tenantService.GetAllowedCustomerIdsAsync(userId);
    }

    public async Task<bool> CanAccessAsync(ClaimsPrincipal user, int customerId)
    {
        // null = Superuser = alles mag. Anders moet de klant in de lijst staan.
        return await HasAccessAsync(user, customerId, false);
    }

    public Task<bool> CanModifyAsync(ClaimsPrincipal user, int customerId) =>
        HasAccessAsync(user, customerId, true);

    public async Task<bool> CanModifyTicketAsync(ClaimsPrincipal user, int customerId, int ticketTier) =>
        TicketTiers.CanModify(user, ticketTier) && await CanModifyAsync(user, customerId);

    private async Task<bool> HasAccessAsync(ClaimsPrincipal user, int customerId, bool modify)
    {
        if (Permissions.IsSuperuser(user)) return true;
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return false;
        if (user.HasClaim(Permissions.RoleClaimType, nameof(UserRole.Customer)))
        {
            return await _context.Users.AnyAsync(u => u.Id == userId && u.CustomerId == customerId);
        }

        var now = DateTime.UtcNow;
        return await _context.TenantAccesses.AnyAsync(t => t.UserId == userId && t.CustomerId == customerId &&
            (t.ExpiresAt == null || t.ExpiresAt > now) &&
            (t.AccessLevel == AccessLevel.FullAccess || (!modify && t.AccessLevel == AccessLevel.ReadOnly)));
    }

    public async Task<List<int>?> GetModifiableCustomerIdsAsync(ClaimsPrincipal user)
    {
        if (Permissions.IsSuperuser(user)) return null;
        if (user.HasClaim(Permissions.RoleClaimType, nameof(UserRole.Customer)))
        {
            return await GetAllowedCustomerIdsAsync(user);
        }
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return [];
        var now = DateTime.UtcNow;
        return await _context.TenantAccesses.AsNoTracking()
            .Where(t => t.UserId == userId && t.AccessLevel == AccessLevel.FullAccess &&
                (t.ExpiresAt == null || t.ExpiresAt > now))
            .Select(t => t.CustomerId).ToListAsync();
    }

    public IQueryable<User> TicketAssignees(int customerId, int ticketTier)
    {
        var now = DateTime.UtcNow;
        string[] excludedRoles = [nameof(UserRole.Customer), .. TicketTiers.RolesBelow(ticketTier)];

        return _context.Users.AsNoTracking()
            .Where(u => u.Status == UserStatus.Active)
            .Where(u => u.AccessRole.Key == Permissions.SuperuserRole ||
                (!excludedRoles.Contains(u.AccessRole.Key) &&
                 (u.AccessRole.Permissions.Any(p => p.Key == Permissions.Tickets.Update) ||
                  u.DirectPermissions.Any(p => p.Key == Permissions.Tickets.Update)) &&
                 u.TenantAccesses.Any(t => t.CustomerId == customerId &&
                     t.AccessLevel == AccessLevel.FullAccess &&
                     (t.ExpiresAt == null || t.ExpiresAt > now))));
    }

    public async Task<bool> CanBeAssignedAsync(Guid userId, int customerId)
    {
        var candidate = await _context.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.Status == UserStatus.Active)
            .Select(u => new { RoleKey = u.AccessRole.Key })
            .FirstOrDefaultAsync();

        if (candidate == null || candidate.RoleKey == nameof(UserRole.Customer))
        {
            return false;
        }

        if (candidate.RoleKey == Permissions.SuperuserRole)
        {
            return true;
        }

        var now = DateTime.UtcNow;
        return await _context.TenantAccesses.AnyAsync(t => t.UserId == userId && t.CustomerId == customerId &&
            t.AccessLevel == AccessLevel.FullAccess && (t.ExpiresAt == null || t.ExpiresAt > now));
    }
}
