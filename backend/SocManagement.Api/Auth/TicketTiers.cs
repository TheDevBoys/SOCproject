using System.Security.Claims;
using SocManagement.Api.Enums;

namespace SocManagement.Api.Auth;

// Een analist behandelt alleen tickets van zijn eigen tier en lager.
// Tickets van een hogere tier mag hij wel bekijken.
public static class TicketTiers
{
    public static bool CanModify(ClaimsPrincipal user, int ticketTier) =>
        ticketTier <= HighestTier(user.FindFirstValue(Permissions.RoleClaimType));

    // De rollen die te laag zijn voor een ticket van deze tier.
    public static string[] RolesBelow(int ticketTier) =>
        Enum.GetNames<UserRole>().Where(role => HighestTier(role) < ticketTier).ToArray();

    // Tier 3 is het hoogste niveau. Andere rollen hebben geen tier:
    // daar bepalen de rechten van de rol wat mag.
    private static int HighestTier(string? role) => role switch
    {
        nameof(UserRole.Tier1) => 1,
        nameof(UserRole.Tier2) => 2,
        _ => int.MaxValue
    };
}
