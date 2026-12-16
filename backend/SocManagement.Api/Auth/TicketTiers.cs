using System.Security.Claims;
using SocManagement.Api.Enums;

namespace SocManagement.Api.Auth;

// Een analist wijzigt alleen tickets van zijn eigen tier en lager.
// Tickets van een hogere tier mag hij wel bekijken.
public static class TicketTiers
{
    public static bool CanModify(ClaimsPrincipal user, int ticketTier) =>
        user.FindFirstValue(Permissions.RoleClaimType) switch
        {
            nameof(UserRole.Tier1) => ticketTier <= 1,
            nameof(UserRole.Tier2) => ticketTier <= 2,
            // Tier 3 is het hoogste niveau. Andere rollen hebben geen tier:
            // daar bepalen de rechten van de rol wat mag.
            _ => true
        };
}
