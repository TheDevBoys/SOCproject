using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs;

// Wat de client stuurt om een taak toe te voegen.
public class CreateCaseTaskDto
{
    [Required]
    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    // Leeg = nog niemand.
    public Guid? AssignedUserId { get; set; }

    // Leeg = geen deadline.
    public DateTime? DueAt { get; set; }
}
