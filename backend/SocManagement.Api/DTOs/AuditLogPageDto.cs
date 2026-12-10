namespace SocManagement.Api.DTOs;

// Eén pagina uit de audit log, met het totaal zodat de frontend kan bladeren.
public class AuditLogPageDto
{
    public List<AuditLogDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}
