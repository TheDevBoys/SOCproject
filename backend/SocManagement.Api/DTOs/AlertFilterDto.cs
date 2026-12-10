using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

public class AlertFilterDto
{
    public int? CustomerId { get; set; }
    public Severity? Severity { get; set; }
    public string? Source { get; set; }
    public string? Status { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public string? Search { get; set; }
    public string Sort { get; set; } = "priority";
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
