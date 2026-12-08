using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

// De SLA-instellingen van één klant, zoals de frontend ze krijgt.
public class CustomerSlaSettingsDto
{
    public int CustomerId { get; set; }

    // true = de klant heeft niets aangepast en de standaard-SLA geldt.
    public bool IsDefault { get; set; }

    public List<DayOfWeek> BusinessDays { get; set; } = new();
    public TimeOnly BusinessHoursStart { get; set; }
    public TimeOnly BusinessHoursEnd { get; set; }
    public int WarningThresholdPercent { get; set; }

    // Altijd vier stuks, van Critical naar Low.
    public List<SlaTargetDto> Targets { get; set; } = new();
}

// Wat de frontend stuurt om de SLA-instellingen van een klant te wijzigen.
public class UpdateCustomerSlaSettingsDto
{
    public List<DayOfWeek> BusinessDays { get; set; } = new();

    // Als tekst "08:00:00".
    public TimeOnly BusinessHoursStart { get; set; }
    public TimeOnly BusinessHoursEnd { get; set; }

    [Range(1, 99)]
    public int WarningThresholdPercent { get; set; }

    // Precies één per prioriteit.
    public List<SlaTargetDto> Targets { get; set; } = new();
}

public class SlaTargetDto
{
    public TicketPriority Priority { get; set; }

    // Maximaal een jaar (525.600 minuten), zodat er geen onzinwaarden in komen.
    [Range(1, 525600)]
    public int ResponseMinutes { get; set; }

    [Range(1, 525600)]
    public int ResolutionMinutes { get; set; }

    public SlaClock Clock { get; set; }

    [Range(1, 100)]
    public int NormPercent { get; set; }
}
