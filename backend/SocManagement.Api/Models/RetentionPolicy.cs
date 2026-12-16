using SocManagement.Api.Enums;

namespace SocManagement.Api.Models;

// Bewaarbeleid per soort data, zoals getoond op de retention-policy-pagina.
public class RetentionPolicy
{
    public int Id { get; set; }

    // Soort data, bijvoorbeeld "Alerts, false positive". Uniek (zie SocDbContext).
    public string DataType { get; set; } = string.Empty;

    // Bewaartermijn in dagen. Null als er geen vast getal is
    // (bijvoorbeeld "volgt de case" of "nog te bepalen"); dan staat de uitleg in RetentionNote.
    public int? RetentionPeriodInDays { get; set; }
    public string? RetentionNote { get; set; }

    // Vanaf welk moment de termijn telt, bijvoorbeeld "Case closed".
    public string CountedFrom { get; set; } = string.Empty;

    // Mag een klant of analist de termijn per geval aanpassen?
    public bool CanOverride { get; set; }

    public ExpiryAction WhenExpired { get; set; } = ExpiryAction.Delete;

    public List<Ticket> Tickets { get; set; } = new();
}

public static class RetentionDataTypes
{
    public const string FalsePositiveAlerts = "Alerts, false positive";
    public const string PromotedAlerts = "Alerts, promoted to case";
    public const string ClosedCases = "Closed cases (tasks, chat, timeline)";
    public const string EvidenceAttachments = "Evidence attachments";
    public const string AuditLog = "Audit log";
}
