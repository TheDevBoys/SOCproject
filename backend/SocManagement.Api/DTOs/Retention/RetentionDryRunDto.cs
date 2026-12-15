namespace SocManagement.Api.DTOs.Retention;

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

    public int UnknownClosureDate { get; set; }
    public int LookAheadDays { get; set; }
    public List<RetentionCategoryCountDto> Categories { get; set; } = new();
    public List<string> MissingPolicies { get; set; } = new();
}

public class RetentionCategoryCountDto
{
    public string DataType { get; set; } = string.Empty;
    public int ExpiredNow { get; set; }
    public int ExpiringSoon { get; set; }
    public int UnknownClosureDate { get; set; }
    public int SkippedLegalHold { get; set; }
}
