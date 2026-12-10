using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs;

// Legal hold zetten op een case.
public class SetLegalHoldDto
{
    [Required]
    public int TicketId { get; set; }

    [Required]
    [MaxLength(300)]
    public string Reason { get; set; } = string.Empty;
}
