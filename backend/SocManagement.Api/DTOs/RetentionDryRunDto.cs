namespace SocManagement.Api.DTOs;

// Uitkomst van een proefrun: wat de verwijderronde zou weghalen, zonder iets te verwijderen.
public class RetentionDryRunDto
{
    public DateTime CheckedAt { get; set; }

    // Records waarvan de termijn nu al verstreken is.
    public int ExpiredNow { get; set; }

    // Records die binnen 7 dagen verlopen, per bewaarlabel.
    public int Label30Within7Days { get; set; }
    public int Label90Within7Days { get; set; }

    // Cases onder legal hold: die slaat de ronde over.
    public int SkippedLegalHold { get; set; }
}
