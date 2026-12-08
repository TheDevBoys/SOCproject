namespace SocManagement.Api.Models;

// De SLA-instellingen van één klantorganisatie ("Aanpassen per klantorganisatie" in de standaard-SLA).
// Heeft een klant nog geen rij? Dan gelden de standaardwaarden uit SlaDefaults.
public class CustomerSlaSettings
{
    // Eén rij per klant: het klant-Id is ook de sleutel.
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    // Kantoortijden: op welke dagen en tussen welke tijden de kantoortijden-klok loopt.
    // Standaard maandag t/m vrijdag van 08:00 tot 18:00 (Nederlandse tijd).
    public List<DayOfWeek> BusinessDays { get; set; } = new();
    public TimeOnly BusinessHoursStart { get; set; }
    public TimeOnly BusinessHoursEnd { get; set; }

    // Bij welk percentage van de termijn een ticket "Dreigt te verlopen" wordt. Standaard 75.
    public int WarningThresholdPercent { get; set; }

    // Per prioriteit de termijnen, de klok en het normpercentage. Altijd vier stuks.
    public List<SlaTarget> Targets { get; set; } = new();
}
