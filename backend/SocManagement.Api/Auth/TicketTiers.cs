using System.Security.Claims;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Auth;

// Een analist behandelt alleen tickets van zijn eigen tier en lager.
// Tickets van een hogere tier mag hij wel bekijken.
public static class TicketTiers
{
    // Op welke tier een nieuw ticket begint. Volgens de standaard-SLA behandelt minimaal Tier 3
    // de kritieke tickets en minimaal Tier 2 de hoge: Tier 1 behandelt die nooit.
    public static int ForPriority(TicketPriority priority) => priority switch
    {
        TicketPriority.Critical => 3,
        TicketPriority.High => 2,
        _ => 1
    };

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
