using SocManagement.Api.DTOs;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

// De regels van "SLA-timer: start, pauze en stop" uit de standaard-SLA.
// Deze klasse gebruikt geen database: alles wat ze nodig heeft krijgt ze mee.
//
//   Status               Reactietimer      Afhandeltimer
//   New                  loopt             loopt
//   Open                 stopt             loopt (loopt weer na Waiting/Resolved)
//   Waiting on customer  -                 pauzeert
//   Resolved             -                 stopt
//   Closed               stopt             stopt
//
// Escalatie en overdracht pauzeren de timer niet; daar hoeft hier dus niets voor.
public static class SlaTimers
{
    // Maakt de timers voor een nieuw ticket. Beide timers starten bij het aanmaken.
    // De termijnen en kantoortijden worden gekopieerd, zodat latere wijzigingen
    // in de klant-SLA dit ticket niet raken.
    public static SLA Start(DateTime createdAtUtc, TicketPriority priority, CustomerSlaSettings settings)
    {
        var target = settings.Targets.FirstOrDefault(t => t.Priority == priority)
            ?? SlaDefaults.For(settings.CustomerId).Targets.First(t => t.Priority == priority);

        return new SLA
        {
            Priority = priority,
            Clock = target.Clock,
            ResponseTargetMinutes = target.ResponseMinutes,
            ResolutionTargetMinutes = target.ResolutionMinutes,
            WarningThresholdPercent = settings.WarningThresholdPercent,
            BusinessDays = settings.BusinessDays.ToList(),
            BusinessHoursStart = settings.BusinessHoursStart,
            BusinessHoursEnd = settings.BusinessHoursEnd,
            ResponseRunningSince = createdAtUtc,
            ResolutionRunningSince = createdAtUtc
        };
    }

    // Past de timers aan als de status van een ticket verandert.
    public static void ApplyStatusChange(SLA sla, string oldStatus, string newStatus, DateTime nowUtc)
    {
        var calendar = CalendarFor(sla);

        // Reactietimer: stopt zodra het ticket niet meer New is.
        // Daarmee staat vast of de reactietijd is gehaald.
        if (oldStatus == TicketStatuses.New && newStatus != TicketStatuses.New)
        {
            Stop(calendar, nowUtc, sla.ResponseElapsedMinutes, sla.ResponseRunningSince, sla.ResponseStoppedAt,
                out var elapsed, out var stoppedAt);
            sla.ResponseElapsedMinutes = elapsed;
            sla.ResponseRunningSince = null;
            sla.ResponseStoppedAt = stoppedAt;
        }

        // Afhandeltimer.
        switch (newStatus)
        {
            case TicketStatuses.WaitingOnCustomer:
                // Pauzeren: verbruikte tijd optellen, timer stil, maar niet klaar.
                sla.ResolutionElapsedMinutes = ElapsedNow(calendar, nowUtc, sla.ResolutionElapsedMinutes, sla.ResolutionRunningSince);
                sla.ResolutionRunningSince = null;
                break;

            case TicketStatuses.Resolved:
            case TicketStatuses.Closed:
                // Stoppen. Van Resolved naar Closed blijft het oorspronkelijke stopmoment staan.
                Stop(calendar, nowUtc, sla.ResolutionElapsedMinutes, sla.ResolutionRunningSince, sla.ResolutionStoppedAt,
                    out var elapsed, out var stoppedAt);
                sla.ResolutionElapsedMinutes = elapsed;
                sla.ResolutionRunningSince = null;
                sla.ResolutionStoppedAt = stoppedAt;
                break;

            case TicketStatuses.Open:
                // Weer verder: de klant heeft gereageerd, of het probleem is er nog (heropend).
                // De timer loopt verder vanaf de resterende tijd.
                if (sla.ResolutionRunningSince == null)
                {
                    sla.ResolutionRunningSince = nowUtc;
                    sla.ResolutionStoppedAt = null;
                }
                break;
        }
    }

    // Rekent de actuele SLA-stand uit voor de frontend.
    public static TicketSlaDto Evaluate(SLA sla, DateTime nowUtc)
    {
        var calendar = CalendarFor(sla);

        var response = EvaluateTimer(calendar, nowUtc, sla.ResponseTargetMinutes, sla.WarningThresholdPercent,
            sla.ResponseElapsedMinutes, sla.ResponseRunningSince, sla.ResponseStoppedAt);

        var resolution = EvaluateTimer(calendar, nowUtc, sla.ResolutionTargetMinutes, sla.WarningThresholdPercent,
            sla.ResolutionElapsedMinutes, sla.ResolutionRunningSince, sla.ResolutionStoppedAt);

        return new TicketSlaDto
        {
            Priority = sla.Priority,
            Clock = sla.Clock,
            WarningThresholdPercent = sla.WarningThresholdPercent,
            // Zolang niemand begonnen is, is de reactietijd het belangrijkst.
            Status = response.StoppedAt == null ? response.Status : resolution.Status,
            Response = response,
            Resolution = resolution
        };
    }

    public static AlertSlaDto EvaluateAlert(
        DateTime receivedAtUtc, DateTime? closedAtUtc, Severity severity, CustomerSlaSettings settings, DateTime nowUtc)
    {
        var sla = Start(receivedAtUtc, TicketPriorities.FromSeverity(severity), settings);
        var calendar = CalendarFor(sla);

        if (closedAtUtc.HasValue)
        {
            sla.ResponseElapsedMinutes = calendar.MinutesBetween(receivedAtUtc, closedAtUtc.Value);
            sla.ResponseRunningSince = null;
            sla.ResponseStoppedAt = closedAtUtc;
        }

        return new AlertSlaDto
        {
            Priority = sla.Priority,
            Clock = sla.Clock,
            WarningThresholdPercent = sla.WarningThresholdPercent,
            Response = EvaluateTimer(calendar, nowUtc, sla.ResponseTargetMinutes, sla.WarningThresholdPercent,
                sla.ResponseElapsedMinutes, sla.ResponseRunningSince, sla.ResponseStoppedAt)
        };
    }

    private static SlaTimerDto EvaluateTimer(
        SlaCalendar calendar, DateTime nowUtc, int targetMinutes, int warningThresholdPercent,
        double elapsedMinutes, DateTime? runningSince, DateTime? stoppedAt)
    {
        var isRunning = runningSince.HasValue;
        var elapsed = ElapsedNow(calendar, nowUtc, elapsedMinutes, runningSince);
        var remaining = targetMinutes - elapsed;

        // De deadline is alleen te bepalen als de timer loopt:
        // het moment waarop de resterende tijd (bij de start van deze periode) op is.
        DateTime? deadline = null;
        var leftAtStart = targetMinutes - elapsedMinutes;
        if (isRunning && leftAtStart > 0)
        {
            deadline = calendar.AddMinutes(runningSince!.Value, leftAtStart);
        }

        SlaStatus status;
        if (stoppedAt != null)
        {
            status = elapsed <= targetMinutes ? SlaStatus.Met : SlaStatus.Breached;
        }
        else if (elapsed >= targetMinutes)
        {
            status = SlaStatus.Breached;
        }
        else if (!isRunning)
        {
            status = SlaStatus.Paused;
        }
        else if (elapsed >= targetMinutes * warningThresholdPercent / 100.0)
        {
            status = SlaStatus.AtRisk;
        }
        else
        {
            status = SlaStatus.OnTrack;
        }

        return new SlaTimerDto
        {
            TargetMinutes = targetMinutes,
            ElapsedMinutes = (int)Math.Floor(elapsed),
            // Naar beneden afronden: liever een minuut te weinig tonen dan te veel.
            RemainingMinutes = (int)Math.Floor(remaining),
            Deadline = deadline,
            Status = status,
            IsRunning = isRunning,
            StoppedAt = stoppedAt.HasValue ? AsUtc(stoppedAt.Value) : null
        };
    }

    // Verbruikte minuten tot nu: wat al was opgeteld + wat er sinds de start bij is gekomen.
    private static double ElapsedNow(SlaCalendar calendar, DateTime nowUtc, double elapsedMinutes, DateTime? runningSince) =>
        runningSince.HasValue ? elapsedMinutes + calendar.MinutesBetween(runningSince.Value, nowUtc) : elapsedMinutes;

    private static void Stop(SlaCalendar calendar, DateTime nowUtc, double elapsedMinutes, DateTime? runningSince,
        DateTime? alreadyStoppedAt, out double elapsed, out DateTime stoppedAt)
    {
        elapsed = ElapsedNow(calendar, nowUtc, elapsedMinutes, runningSince);
        stoppedAt = alreadyStoppedAt ?? nowUtc;
    }

    private static SlaCalendar CalendarFor(SLA sla) =>
        new(sla.Clock, sla.BusinessDays, sla.BusinessHoursStart, sla.BusinessHoursEnd);

    // Zodat de JSON een "Z" krijgt en de browser weet dat het UTC is.
    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
