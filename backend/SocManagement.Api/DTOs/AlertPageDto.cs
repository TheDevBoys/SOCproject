namespace SocManagement.Api.DTOs;

public class AlertPageDto
{
    public List<AlertDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}
