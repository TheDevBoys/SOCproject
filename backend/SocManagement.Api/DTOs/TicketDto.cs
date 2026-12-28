using System.Text.Json.Serialization;
using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

public class TicketDto
{
    public bool CanModify { get; set; }
    public bool CanDownloadEvidence { get; set; }
    public bool HasReport { get; set; }

    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Severity Severity { get; set; }

    public string Priority { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public int CustomerId { get; set; }

    public Guid? AssignedUserId { get; set; }

        // Naam van de klant, zodat de frontend niet zelf hoeft te zoeken.
    public string CustomerName { get; set; } = string.Empty;

    // Naam van de eigenaar. string? = mag leeg zijn, want een ticket
    // hoeft niet toegewezen te zijn.
    public string? AssignedUserName { get; set; }

    // De actuele SLA-stand: beide timers met resterende tijd, deadline en SLA-status.
    // null als het ticket (nog) geen SLA heeft.
    public TicketSlaDto? Sla { get; set; }

    // De SLA-timers zoals ze in de database staan. Alleen voor intern gebruik:
    // de controller rekent hiermee Sla uit. [JsonIgnore] = komt niet in de JSON.
    [JsonIgnore]
    public SLA? SlaRecord { get; set; }

    // Naar welke statussen dit ticket nu mag. Zo hoeft de frontend de regels niet te kennen.
    public string[] NextStatuses { get; set; } = Array.Empty<string>();

    // Hoeveel alerts aan dit ticket hangen.
    public int AlertCount { get; set; }

    // Laatste wijziging: de nieuwste regel uit de geschiedenis,
    // of de aanmaakdatum als er nog niets is gewijzigd.
    public DateTime LastUpdated { get; set; }

    // Op welk niveau het ticket ligt (1, 2 of 3).
    public int Tier { get; set; }

    // Naam van wie het ticket heeft geëscaleerd, of null.
    public string? EscalatedByName { get; set; }
}