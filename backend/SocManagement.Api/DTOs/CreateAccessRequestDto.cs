using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs;

// Wat een medewerker invult om tijdelijk toegang tot een klant te vragen.
public class CreateAccessRequestDto
{
    // Maximaal 30 dagen.
    public const int MaxDurationInHours = 30 * 24;

    [Range(1, int.MaxValue, ErrorMessage = "Choose a customer.")]
    public int CustomerId { get; set; }

    [Required(ErrorMessage = "Enter a reason.")]
    [StringLength(500, ErrorMessage = "The reason may contain at most 500 characters.")]
    public string Reason { get; set; } = string.Empty;

    // Verplicht: zonder aantal uren zou goedkeuren permanente toegang geven.
    [Range(1, MaxDurationInHours, ErrorMessage = "The duration must be between 1 hour and 30 days.")]
    public int DurationInHours { get; set; }
}
