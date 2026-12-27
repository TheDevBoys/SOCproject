namespace SocManagement.Api.Models;

public class Alert
{
    public int Id { get; set; }
    public string Source { get; set; } = string.Empty;

    public string Title {get; set;} = string.Empty;// korte omschrijving van de alert, "Ransomware behaviour: mass file encryption".

    public Severity Severity { get; set; }
    public DateTime Timestamp { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? Description { get; set; }
    public string? ExternalId { get; set; }
    public string Status { get; set; } = string.Empty;

    // Hoe ernstig de tool de alert inschat, van 0 tot 100. Gebruikt om de queue te sorteren.
    public int Score { get; set; }

    // Waar precies de alert vandaan komt, bijvoorbeeld een hostnaam of sensor ("BA-WKS-0412").
    public string SourceDetail { get; set; } = string.Empty;

    // Welke analist de alert in behandeling heeft. Leeg = nog niemand.
    public Guid? AssignedUserId { get; set; }
    public User? AssignedUser { get; set; }

    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public int? TicketId { get; set; }
    public Ticket? Ticket { get; set; }

    public List<Observable> Observables { get; set; } = [];
}
