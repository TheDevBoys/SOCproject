using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs.AuditLog;

public class AuditLogDto
{
    public long Id { get; set; }
    public DateTime OccurredAt { get; set; }
    public Guid? ActorId { get; set; }
    public string ActorName { get; set; } = string.Empty;
    public AuditCategory Category { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? TargetType { get; set; }
    public string? TargetId { get; set; }
    public string? TargetName { get; set; }
    public int? CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public string? IpAddress { get; set; }
    public bool? Success { get; set; }
    public string? Details { get; set; }
}
