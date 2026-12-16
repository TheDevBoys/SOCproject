namespace SocManagement.Api.DTOs.AuditLog;

public class AuditLogActorDto
{
    public Guid ActorId { get; set; }
    public string ActorName { get; set; } = string.Empty;
}
