using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs;

public class EscalateTicketDto
{
    public const int MaxReasonLength = 500;

    // Waarom het ticket naar een hoger tier moet. Verplicht (#127): komt met naam en tijdstip
    // in de ticketgeschiedenis, zodat het hogere tier weet waarom het ticket bij hem ligt.
    [Required(ErrorMessage = "Enter a reason for the escalation.")]
    [StringLength(MaxReasonLength, ErrorMessage = "The reason may contain at most 500 characters.")]
    public string Reason { get; set; } = string.Empty;
}
