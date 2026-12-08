using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

// Rekent met de klok van een SLA-termijn.
// - 24/7-klok: elke minuut telt.
// - Kantoortijden-klok: alleen minuten binnen de kantoortijden tellen, in Nederlandse tijd,
//   en niet op nationale feestdagen. Eén werkdag van 08:00 tot 18:00 is dus 600 minuten.
// Alle tijden die erin gaan en eruit komen zijn UTC, net als in de database.
public class SlaCalendar
{
    // Kantoortijden gelden in Nederlandse tijd, ook als de server in een andere tijdzone draait.
    private static readonly TimeZoneInfo DutchTime = FindDutchTimeZone();

    // Veiligheidsgrens voor de lussen: nooit verder rekenen dan 10 jaar.
    private const int MaxDays = 3660;

    private readonly SlaClock _clock;
    private readonly HashSet<DayOfWeek> _businessDays;
    private readonly TimeOnly _start;
    private readonly TimeOnly _end;

    public SlaCalendar(SlaClock clock, IEnumerable<DayOfWeek> businessDays, TimeOnly start, TimeOnly end)
    {
        _clock = clock;
        _businessDays = businessDays.ToHashSet();
        _start = start;
        _end = end;
    }

    // Hoeveel minuten tellen er op deze klok tussen twee momenten?
    public double MinutesBetween(DateTime fromUtc, DateTime toUtc)
    {
        fromUtc = AsUtc(fromUtc);
        toUtc = AsUtc(toUtc);

        if (toUtc <= fromUtc)
        {
            return 0;
        }

        if (_clock == SlaClock.TwentyFourSeven)
        {
            return (toUtc - fromUtc).TotalMinutes;
        }

        // Kantoortijden: tel per dag het stuk kantoortijd dat binnen [from, to] valt.
        double total = 0;
        var day = LocalDate(fromUtc);
        var lastDay = LocalDate(toUtc);

        for (var i = 0; day <= lastDay && i < MaxDays; i++, day = day.AddDays(1))
        {
            if (!TryGetBusinessWindow(day, out var windowStart, out var windowEnd))
            {
                continue;
            }

            var start = windowStart > fromUtc ? windowStart : fromUtc;
            var end = windowEnd < toUtc ? windowEnd : toUtc;

            if (end > start)
            {
                total += (end - start).TotalMinutes;
            }
        }

        return total;
    }

    // Op welk moment zijn er, vanaf fromUtc, zoveel minuten op deze klok verstreken?
    // Hiermee rekenen we de deadline uit.
    public DateTime AddMinutes(DateTime fromUtc, double minutes)
    {
        fromUtc = AsUtc(fromUtc);

        if (minutes <= 0)
        {
            return fromUtc;
        }

        if (_clock == SlaClock.TwentyFourSeven)
        {
            return fromUtc.AddMinutes(minutes);
        }

        // Kantoortijden: loop dag voor dag vooruit en verbruik de kantoortijd van die dag.
        var day = LocalDate(fromUtc);

        for (var i = 0; i < MaxDays; i++, day = day.AddDays(1))
        {
            if (!TryGetBusinessWindow(day, out var windowStart, out var windowEnd))
            {
                continue;
            }

            var start = windowStart > fromUtc ? windowStart : fromUtc;

            if (windowEnd <= start)
            {
                continue;
            }

            var available = (windowEnd - start).TotalMinutes;

            if (minutes <= available)
            {
                return start.AddMinutes(minutes);
            }

            minutes -= available;
        }

        throw new InvalidOperationException("The SLA deadline is more than ten years away. Check the business hours.");
    }

    // De kantoortijd van één dag, in UTC. false = op deze dag telt geen kantoortijd.
    private bool TryGetBusinessWindow(DateOnly day, out DateTime startUtc, out DateTime endUtc)
    {
        startUtc = default;
        endUtc = default;

        if (!_businessDays.Contains(day.DayOfWeek) || DutchHolidays.IsHoliday(day))
        {
            return false;
        }

        startUtc = ToUtc(day.ToDateTime(_start));
        endUtc = ToUtc(day.ToDateTime(_end));
        return endUtc > startUtc;
    }

    private static DateOnly LocalDate(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, DutchTime));

    private static DateTime ToUtc(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);

        // Een tijd die door de zomertijd niet bestaat (bijvoorbeeld 02:30 op de wisseldag)
        // schuiven we een uur op, anders geeft .NET een fout.
        if (DutchTime.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, DutchTime);
    }

    // EF geeft datums uit de database terug zonder tijdzone. Wij slaan altijd UTC op.
    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static TimeZoneInfo FindDutchTimeZone()
    {
        try
        {
            // IANA-naam: werkt op Linux en op Windows met .NET 6 of nieuwer.
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
        }
        catch (TimeZoneNotFoundException)
        {
            // Oudere Windows-servers kennen alleen de Windows-naam.
            return TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        }
    }
}
