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

    // Wie het deed. Nullable + SetNull: als een user verwijderd wordt, blijft de regel bestaan.
    public Guid? UserId { get; set; }
    public User? User { get; set; }

    // Momentopname van de naam, zodat de regel leesbaar blijft na hernoemen of verwijderen.
    public string UserName { get; set; } = string.Empty;

    public AuditCategory Category { get; set; }

    // Wat er gebeurde, bijvoorbeeld "Case escalated".
    public string Action { get; set; } = string.Empty;

    // Waarop, bijvoorbeeld "Case-122" of "Bank Alpha / R. Visser".
    public string Target { get; set; } = string.Empty;

    // Bij welke klant de actie hoort (voor het klantfilter). Null bij acties zonder klant.
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    // 45 tekens: genoeg voor het langste IPv6-adres.
    public string IpAddress { get; set; } = string.Empty;
}
