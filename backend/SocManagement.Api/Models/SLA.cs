namespace SocManagement.Api.Models;

// De SLA-timers van één ticket.
// Ieder ticket heeft twee timers: één voor de reactietijd en één voor de afhandeltijd.
// Beide starten zodra het ticket wordt aangemaakt (zie SlaTimers voor de regels).
//
// Bij het aanmaken kopiëren we de termijnen en kantoortijden van de klant naar dit record.
// Zo houden lopende tickets hun oorspronkelijke termijn als de klant-SLA later wijzigt.
public class SLA
{
    public int Id { get; set; }

    public int TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;

    // Met welke prioriteit en klok de termijnen zijn bepaald.
    public TicketPriority Priority { get; set; }
    public SlaClock Clock { get; set; }

    public int ResponseTargetMinutes { get; set; }
    public int ResolutionTargetMinutes { get; set; }
    public int WarningThresholdPercent { get; set; }

    // Kopie van de kantoortijden (alleen nodig bij de kantoortijden-klok).
    public List<DayOfWeek> BusinessDays { get; set; } = new();
    public TimeOnly BusinessHoursStart { get; set; }
    public TimeOnly BusinessHoursEnd { get; set; }

    // Een timer bewaren we als: verbruikte minuten tot nu + sinds wanneer hij weer loopt.
    // RunningSince = null betekent: de timer staat stil (gepauzeerd of gestopt).
    // StoppedAt gevuld betekent: de timer is klaar en loopt niet meer.

    // Reactietimer: stopt zodra het ticket niet meer New is.
    public double ResponseElapsedMinutes { get; set; }
    public DateTime? ResponseRunningSince { get; set; }
    public DateTime? ResponseStoppedAt { get; set; }

    // Afhandeltimer: pauzeert bij Waiting on customer, stopt bij Resolved of Closed.
    public double ResolutionElapsedMinutes { get; set; }
    public DateTime? ResolutionRunningSince { get; set; }
    public DateTime? ResolutionStoppedAt { get; set; }
}
