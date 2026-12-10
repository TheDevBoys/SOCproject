using SocManagement.Api.Enums;

namespace SocManagement.Api.Models;

// Een medewerker vraagt tijdelijk toegang tot een klant; een Superuser keurt goed of af.
// Zie de customer-access-pagina ("Open access requests").
public class AccessRequest
{
    public int Id { get; set; }

    // Wie vraagt het aan.
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    // Voor welke klant.
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public string Reason { get; set; } = string.Empty;

    // Gevraagde duur in uren. Null als er geen vast getal is
    // (bijvoorbeeld "tot de case gesloten is"); dan staat de uitleg in DurationNote.
    public int? DurationInHours { get; set; }
    public string? DurationNote { get; set; }

    public AccessRequestStatus Status { get; set; } = AccessRequestStatus.Pending;

    public DateTime RequestedAt { get; set; }

    // Pas ingevuld zodra iemand de aanvraag goedkeurt of afwijst.
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User? DecidedBy { get; set; }
}
