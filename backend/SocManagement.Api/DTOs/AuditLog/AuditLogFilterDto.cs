using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs.AuditLog;

public class AuditLogFilterDto
{
    [MaxLength(SearchLimits.MaxLength, ErrorMessage = SearchLimits.TooLongMessage)]
    public string? Search { get; set; }

    public int? Hours { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }

    public Guid? ActorId { get; set; }
    public int? CustomerId { get; set; }
    public AuditCategory? Category { get; set; }
    public AuditResultFilter? Result { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
}

public enum AuditResultFilter
{
    Success,
    Failure,
    Unknown
}
