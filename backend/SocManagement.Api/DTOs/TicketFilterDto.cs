using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

// De filters van GET api/tickets. Alles is optioneel; meerdere filters samen tellen allemaal.
public class TicketFilterDto
{
    public int? CustomerId { get; set; }
    // Eén van de statussen uit TicketStatuses.
    public string? Status { get; set; }
    public TicketPriority? Priority { get; set; }
    // Aangemaakt vanaf en tot en met dit moment (UTC).
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    // Alleen de tickets van de ingelogde gebruiker zelf.
    public bool AssignedToMe { get; set; }
}
