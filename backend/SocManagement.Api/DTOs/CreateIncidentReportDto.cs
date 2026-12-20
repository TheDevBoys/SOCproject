using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

public class CreateIncidentReportDto
{
    [Required(ErrorMessage = "Enter a summary for the customer.")]
    [StringLength(IncidentReport.MaxTextLength, ErrorMessage = "The summary may contain at most 4000 characters.")]
    public string Summary { get; set; } = string.Empty;

    [StringLength(IncidentReport.MaxTextLength, ErrorMessage = "The recommendations may contain at most 4000 characters.")]
    public string? Recommendations { get; set; }
}
