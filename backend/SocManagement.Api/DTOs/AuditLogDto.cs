using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs;

// Eén regel uit de audit log.
public class AuditLogDto
{
    public long Id { get; set; }
    public DateTime OccurredAt { get; set; }
    public Guid? UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public AuditCategory Category { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public int? CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public string IpAddress { get; set; } = string.Empty;
}
