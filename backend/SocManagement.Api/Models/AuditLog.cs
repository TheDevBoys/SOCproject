using SocManagement.Api.Enums;

namespace SocManagement.Api.Models;

// Eén regel in de audit log: wie deed wat, wanneer, waarop en vanaf welk IP.
// Bedoeld als append-only: regels worden nooit aangepast of verwijderd.
public class AuditLog
{
    // long: een audit log groeit hard en mag niet tegen de grens van int aanlopen.
    public long Id { get; set; }

    // Moment van de actie, in UTC.
    public DateTime OccurredAt { get; set; }

    public Guid? ActorId { get; set; }
    public User? Actor { get; set; }
    public string ActorName { get; set; } = string.Empty;

    public AuditCategory Category { get; set; }

    // Wat er gebeurde, bijvoorbeeld "Case escalated".
    public string Action { get; set; } = string.Empty;

    public string? TargetType { get; set; }
    public string? TargetId { get; set; }
    public string? TargetName { get; set; }

    // Bij welke klant de actie hoort (voor het klantfilter). Null bij acties zonder klant.
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    // 45 tekens: genoeg voor het langste IPv6-adres.
    public string? IpAddress { get; set; }
    public bool? Success { get; set; }
    public string? Details { get; set; }
}
