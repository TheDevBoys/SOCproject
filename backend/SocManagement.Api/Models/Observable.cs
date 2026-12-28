namespace SocManagement.Api.Models;

// Een spoor dat bij een case hoort: een domein, IP-adres, e-mailadres, gebruiker of bestand-hash.
public class Observable
{
    public int Id { get; set; }

    // Soort spoor, zie ObservableTypes.
    public string Type { get; set; } = string.Empty;

    // De waarde zelf, bijvoorbeeld "203.0.113.58".
    public string Value { get; set; } = string.Empty;

    // Oordeel van de analist, zie ObservableVerdicts.
    public string Verdict { get; set; } = string.Empty;

    // Wat dit spoor in deze case betekent, bijvoorbeeld "Afzender van de phishingmail".
    public string Context { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public Guid? CreatedById { get; set; }
    public User? CreatedBy { get; set; }

    public int? TicketId { get; set; }
    public Ticket? Ticket { get; set; }

    public int? AlertId { get; set; }
    public Alert? Alert { get; set; }
}

// De toegestane soorten, op één plek (net als TicketStatuses).
public static class ObservableTypes
{
    public const int MaxValueLength = 500;
    public static readonly string[] All = ["Domain", "IP address", "Email address", "URL", "User", "Host", "File hash"];
}

public static class ObservableVerdicts
{
    public const string Unknown = "Unknown";

    public static readonly string[] All = ["Malicious", "Suspicious", "Affected", "Clean"];
}
