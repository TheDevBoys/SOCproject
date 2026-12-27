using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

// wat er binnen komt als de securitytool een alert stuurt, geen id, status of timestamp, want die worden door de server bepaald.
// De grenzen zijn dezelfde als bij de OCSF-import (OcsfIngestionService).

public class CreateAlertDto
{
    [Required, StringLength(300)]
    public string Title {get; set;} = string.Empty;

    [Required, StringLength(100)]
    public string Source { get; set; } = string.Empty;

    public Severity Severity { get; set; }

    public int CustomerId { get; set; }

    // Score van 0 tot 100 en de precieze bron (hostnaam of sensor).
    [Range(0, 100)]
    public int Score { get; set; }

    [StringLength(200)]
    public string SourceDetail { get; set; } = string.Empty;

    [MaxLength(50)]
    public List<CreateAlertObservableDto> Observables { get; set; } = [];
}

public class CreateAlertObservableDto
{
    [Required, StringLength(30)]
    public string Type { get; set; } = string.Empty;

    [Required, StringLength(ObservableTypes.MaxValueLength)]
    public string Value { get; set; } = string.Empty;
}
