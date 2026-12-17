using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs;

// Een aanvraag van een medewerker voor toegang tot een klant.
public class AccessRequestDto
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string UserRole { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public int? DurationInHours { get; set; }
    public string? DurationNote { get; set; }
    public AccessRequestStatus Status { get; set; }
    public DateTime RequestedAt { get; set; }

    // Null zolang niemand heeft beslist.
    public DateTime? DecidedAt { get; set; }
}
