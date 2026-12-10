namespace SocManagement.Api.Models;

// De statussen van een ticket, precies zoals de standaard-SLA ze noemt:
// Nieuw -> Open -> Wacht op klant -> Opgelost -> Gesloten.
// De SLA-timers hangen aan deze statussen (zie SlaTimers).
public static class TicketStatuses
{
    // Ticket is aangemaakt, nog niemand is met de analyse begonnen. Beide timers lopen.
    public const string New = "New";

    // Een analist is begonnen met de analyse. De reactietimer stopt.
    public const string Open = "Open";

    // Het SOC wacht op de klant (vraag gesteld, of de System Owner voert de oplossing uit).
    // De afhandeltimer pauzeert.
    public const string WaitingOnCustomer = "Waiting on customer";

    // De analist heeft gecontroleerd dat de dreiging is verholpen. De afhandeltimer stopt.
    public const string Resolved = "Resolved";

    // Afgesloten. Beide timers staan stil.
    public const string Closed = "Closed";

    public static readonly string[] All = { New, Open, WaitingOnCustomer, Resolved, Closed };

    // Welke statussen mogen na de huidige status komen.
    // - Wacht op klant gaat terug naar Open zodra de klant reageert.
    // - Opgelost gaat terug naar Open als de klant meldt dat het probleem er nog is.
    // - Gesloten is definitief.
    private static readonly Dictionary<string, string[]> NextStatuses = new()
    {
        [New] = new[] { Open, Closed },
        [Open] = new[] { WaitingOnCustomer, Resolved, Closed },
        [WaitingOnCustomer] = new[] { Open, Closed },
        [Resolved] = new[] { Open, Closed },
        [Closed] = Array.Empty<string>(),
    };

    // De statussen waar een ticket vanuit deze status naartoe mag.
    // Onbekende status (bijvoorbeeld oude data)? Dan een lege lijst.
    public static string[] NextFrom(string status) =>
        NextStatuses.TryGetValue(status, out var next) ? next : Array.Empty<string>();

    public static bool CanChange(string from, string to) => NextFrom(from).Contains(to);

    // Telt het ticket nog als "lopend werk" voor het SOC?
    public static bool IsFinished(string status) => status == Resolved || status == Closed;
}
