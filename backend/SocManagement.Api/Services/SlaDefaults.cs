using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

// De standaardwaarden uit het document "Standaard SLA – SOC Management Systeem van DevBoyz".
// Een klant zonder eigen SLA-instellingen krijgt deze waarden.
public static class SlaDefaults
{
    public static readonly DayOfWeek[] BusinessDays =
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday
    };

    public static readonly TimeOnly BusinessHoursStart = new(8, 0);
    public static readonly TimeOnly BusinessHoursEnd = new(18, 0);

    public const int WarningThresholdPercent = 75;

    // Nieuwe SLA-instellingen voor een klant, gevuld met de standaardwaarden.
    // Wordt niet opgeslagen; dat gebeurt pas als iemand de instellingen wijzigt.
    public static CustomerSlaSettings For(int customerId) => new()
    {
        CustomerId = customerId,
        BusinessDays = BusinessDays.ToList(),
        BusinessHoursStart = BusinessHoursStart,
        BusinessHoursEnd = BusinessHoursEnd,
        WarningThresholdPercent = WarningThresholdPercent,
        Targets = Targets(customerId)
    };

    // "Reactie- en afhandeltijden per prioriteit" uit de standaard-SLA.
    private static List<SlaTarget> Targets(int customerId) => new()
    {
        // Kritiek: reactie binnen 15 minuten, afhandeling binnen 4 uur, 24/7. Norm 95%.
        new() { CustomerId = customerId, Priority = TicketPriority.Critical, ResponseMinutes = 15, ResolutionMinutes = 4 * 60, Clock = SlaClock.TwentyFourSeven, NormPercent = 95 },

        // Hoog: reactie binnen 30 minuten, afhandeling binnen 8 uur, 24/7. Norm 95%.
        new() { CustomerId = customerId, Priority = TicketPriority.High, ResponseMinutes = 30, ResolutionMinutes = 8 * 60, Clock = SlaClock.TwentyFourSeven, NormPercent = 95 },

        // Gemiddeld: reactie binnen 4 kantooruren, afhandeling binnen 3 werkdagen (30 kantooruren). Norm 90%.
        new() { CustomerId = customerId, Priority = TicketPriority.Medium, ResponseMinutes = 4 * 60, ResolutionMinutes = 30 * 60, Clock = SlaClock.BusinessHours, NormPercent = 90 },

        // Laag: reactie binnen 1 werkdag (10 kantooruren), afhandeling binnen 5 werkdagen (50 kantooruren). Norm 90%.
        new() { CustomerId = customerId, Priority = TicketPriority.Low, ResponseMinutes = 10 * 60, ResolutionMinutes = 50 * 60, Clock = SlaClock.BusinessHours, NormPercent = 90 },
    };
}
