namespace SocManagement.Api.Models;

// De vier prioriteiten uit de standaard-SLA. De prioriteit bepaalt de SLA-termijn.
// Let op: ernst (Severity) en prioriteit zijn niet hetzelfde. De ernst zegt hoe zwaar het
// incident is; de prioriteit houdt ook rekening met de relevantie voor de klant.
public enum TicketPriority
{
    Low,
    Medium,
    High,
    Critical
}

public static class TicketPriorities
{
    // Zet tekst ("high", "High") om naar een prioriteit. Getallen ("2") tellen niet.
    public static bool TryParse(string? value, out TicketPriority priority)
    {
        var name = Enum.GetNames<TicketPriority>()
            .FirstOrDefault(n => string.Equals(n, value?.Trim(), StringComparison.OrdinalIgnoreCase));

        priority = name == null ? default : Enum.Parse<TicketPriority>(name);
        return name != null;
    }

    // Nog geen prioriteit gekozen? Dan nemen we de ernst over als startwaarde.
    public static TicketPriority FromSeverity(Severity severity) =>
        Enum.Parse<TicketPriority>(severity.ToString());

    // De prioriteit waarmee de SLA rekent: de ingevulde prioriteit, anders de ernst.
    public static TicketPriority ForTicket(string? priority, Severity severity) =>
        TryParse(priority, out var parsed) ? parsed : FromSeverity(severity);
}
