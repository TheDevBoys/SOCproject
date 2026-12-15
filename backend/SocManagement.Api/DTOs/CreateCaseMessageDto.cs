using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs;

// Wat de client stuurt om een bericht in de case chat te plaatsen.
public class CreateCaseMessageDto
{
    [Required]
    [MaxLength(2000)]
    public string Message { get; set; } = string.Empty;

    // Default intern: een bericht gaat pas naar de klant als de analist dat kiest.
    public bool IsInternal { get; set; } = true;
}
