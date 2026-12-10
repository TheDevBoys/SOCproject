namespace SocManagement.Api.DTOs;

// Cijfers over alerts voor het dashboard.
public class AlertStatsDto
{
    // Alerts die nog afgehandeld moeten worden (New of In triage).
    public int OpenCount { get; set; }

    // Binnengekomen in het afgelopen uur.
    public int ReceivedLastHour { get; set; }

    // Binnengekomen per uur, de afgelopen 24 uur. Oudste uur eerst, het huidige uur laatst.
    public List<int> PerHour { get; set; } = new();

    // Open alerts per bron (SIEM, EDR, NDR), grootste eerst.
    public List<SourceCountDto> OpenBySource { get; set; } = new();
}

public class SourceCountDto
{
    public string Source { get; set; } = string.Empty;
    public int Count { get; set; }
}
