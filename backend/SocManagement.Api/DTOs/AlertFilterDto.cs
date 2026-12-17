using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

public class AlertFilterDto
{
    public int? CustomerId { get; set; }
    // Alleen de alerts die aan dit ticket hangen (voor de case-detailpagina).
    public int? TicketId { get; set; }
    public Severity? Severity { get; set; }
    public string? Source { get; set; }
    public string? Status { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    // Langer dan de kolommen waarin we zoeken gaf een SQL-fout (500); nu een nette 400.
    [MaxLength(SearchLimits.MaxLength, ErrorMessage = SearchLimits.TooLongMessage)]
    public string? Search { get; set; }
    public string Sort { get; set; } = "priority";
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
