namespace SocManagement.Api.Models;

// De SLA-termijnen van één prioriteit bij één klant.
// Sleutel = CustomerId + Priority, zodat iedere prioriteit maar één keer per klant voorkomt.
public class SlaTarget
{
    public int CustomerId { get; set; }
    public TicketPriority Priority { get; set; }

    // Maximale reactietijd: van aanmaken tot status Open. In minuten op de klok hieronder.
    public int ResponseMinutes { get; set; }

    // Maximale afhandeltijd: van aanmaken tot status Resolved, zonder de tijd dat het ticket
    // op de klant wacht. In minuten op de klok hieronder.
    public int ResolutionMinutes { get; set; }

    public SlaClock Clock { get; set; }

    // Normpercentage: hoeveel procent van de tickets per maand binnen de termijn moet blijven.
    public int NormPercent { get; set; }
}
