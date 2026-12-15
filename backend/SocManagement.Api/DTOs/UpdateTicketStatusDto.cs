using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs;

public class UpdateTicketStatusDto
{
    // De nieuwe status: New, Open, Waiting on customer, Resolved of Closed.
    public string Status {get; set;} = string.Empty;

    // Reden van de wijziging. Verplicht bij "Waiting on customer": volgens de standaard-SLA
    // wordt vastgelegd waarom het ticket op de klant wacht. Komt in de ticketgeschiedenis.
    [MaxLength(500)]
    public string? Reason { get; set; }
}
