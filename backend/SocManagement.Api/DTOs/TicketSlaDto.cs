using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

// De actuele SLA-stand van een ticket, uitgerekend op het moment van opvragen.
public class TicketSlaDto
{
    public TicketPriority Priority { get; set; }
    public SlaClock Clock { get; set; }
    public int WarningThresholdPercent { get; set; }

    // De status die de frontend toont: die van de reactietimer zolang die loopt,
    // daarna die van de afhandeltimer.
    public SlaStatus Status { get; set; }

    public SlaTimerDto Response { get; set; } = new();
    public SlaTimerDto Resolution { get; set; } = new();
}

public class SlaTimerDto
{
    // Termijn, verbruikt en resterend, in minuten op de klok van het ticket.
    // Resterend is negatief als de termijn is overschreden.
    public int TargetMinutes { get; set; }
    public int ElapsedMinutes { get; set; }
    public int RemainingMinutes { get; set; }

    // Moment waarop de termijn verloopt (of verliep), in UTC.
    // null als de timer stilstaat: dan is de deadline niet te bepalen.
    public DateTime? Deadline { get; set; }

    public SlaStatus Status { get; set; }
    public bool IsRunning { get; set; }

    // Wanneer de timer is gestopt. null = nog niet gestopt.
    public DateTime? StoppedAt { get; set; }
}
