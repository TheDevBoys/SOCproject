namespace SocManagement.Api.DTOs.AuditLog;

public class AuditLogPageDto
{
    public List<AuditLogDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public bool CanViewIpAddresses { get; set; }
}
