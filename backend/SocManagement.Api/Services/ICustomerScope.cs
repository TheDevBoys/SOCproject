using System.Security.Claims;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

// Rekent uit welke klanten de ingelogde gebruiker mag zien.
// Zo zit de regel voor de klantscheiding op één plek, en niet in elke controller.
public interface ICustomerScope
{
    // Geeft de Id's van de klanten die deze gebruiker mag zien.
    // null = alle klanten (alleen voor Superusers).
    Task<List<int>?> GetAllowedCustomerIdsAsync(ClaimsPrincipal user);

    // Mag deze gebruiker bij deze ene klant?
    Task<bool> CanAccessAsync(ClaimsPrincipal user, int customerId);

    Task<bool> CanModifyAsync(ClaimsPrincipal user, int customerId);

    // Mag deze gebruiker dit ticket wijzigen? Kijkt naar de klant én naar de tier van het ticket.
    Task<bool> CanModifyTicketAsync(ClaimsPrincipal user, int customerId, int ticketTier);

    Task<List<int>?> GetModifiableCustomerIdsAsync(ClaimsPrincipal user);

    Task<bool> CanBeAssignedAsync(Guid userId, int customerId);

    // De medewerkers die een ticket van deze klant en tier mogen behandelen.
    // Alleen aan hen kan het ticket worden toegewezen.
    IQueryable<User> TicketAssignees(int customerId, int ticketTier);
}
