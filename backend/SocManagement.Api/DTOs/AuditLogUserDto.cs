namespace SocManagement.Api.DTOs;

// Een gebruiker die in de audit log voorkomt, voor het filter "User".
public class AuditLogUserDto
{
    public Guid UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
}
