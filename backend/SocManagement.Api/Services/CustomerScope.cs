using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;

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
        var allowed = await GetAllowedCustomerIdsAsync(user);

        // null = Superuser = alles mag. Anders moet de klant in de lijst staan.
        return allowed == null || allowed.Contains(customerId);
    }
}
