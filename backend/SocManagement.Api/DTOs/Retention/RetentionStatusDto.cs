namespace SocManagement.Api.DTOs.Retention;

public class RetentionStatusDto
{
    public bool AutomaticCleanupEnabled { get; set; }
    public int IntervalMinutes { get; set; }
    public int BatchSize { get; set; }
    public DateTime? LastCleanupAt { get; set; }
    public string? LastCleanupDetails { get; set; }
    public bool? LastCleanupSucceeded { get; set; }
}
