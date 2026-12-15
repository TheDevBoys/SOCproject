using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs.Retention;

// Bewaarbeleid voor één soort data.
public class RetentionPolicyDto
{
    public int Id { get; set; }
    public string DataType { get; set; } = string.Empty;

    // Aantal dagen, of null als de termijn als tekst is beschreven (RetentionNote).
    public int? RetentionPeriodInDays { get; set; }
    public string? RetentionNote { get; set; }
    public string CountedFrom { get; set; } = string.Empty;
    public bool CanOverride { get; set; }
    public ExpiryAction WhenExpired { get; set; }
}
