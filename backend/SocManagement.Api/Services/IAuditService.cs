using System.Security.Claims;
using SocManagement.Api.Enums;

namespace SocManagement.Api.Services;

// Schrijft regels in de audit log: wie deed wat, wanneer en vanaf welk IP-adres.
public interface IAuditService
{
    // Zet een audit-regel klaar. De controller slaat hem op met zijn eigen SaveChangesAsync,
    // zodat de actie en de audit-regel samen worden opgeslagen (of allebei niet).
    Task AddAsync(ClaimsPrincipal user, string? ipAddress, AuditCategory category,
        string action, string target, int? customerId = null);
}
