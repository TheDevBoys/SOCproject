using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs;

// Filters voor de audit log. Alles is optioneel: leeg = niet filteren.
public class AuditLogFilterDto
{
    // Zoekt in actie, object, gebruiker en IP-adres.
    public string? Search { get; set; }

    // Alleen de laatste zoveel uur. 0 of leeg = alles.
    public int? Hours { get; set; }

    public Guid? UserId { get; set; }
    public int? CustomerId { get; set; }
    public AuditCategory? Category { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
}
