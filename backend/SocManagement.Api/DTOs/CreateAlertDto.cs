using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

// wat er binnen komt als de securitytool een alert stuurt, geen id, status of timestamp, want die worden door de server bepaald.

public class CreateAlertDto
{
    public string Title {get; set;} = string.Empty;

    public string Source { get; set; } = string.Empty;

    public Severity Severity { get; set; }

    public int CustomerId { get; set; }

    // Score van 0 tot 100 en de precieze bron (hostnaam of sensor).
    public int Score { get; set; }
    public string SourceDetail { get; set; } = string.Empty;
}