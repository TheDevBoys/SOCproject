using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs;

// Geen Id en geen Status: die bepaalt de backend (net als CustomerInput in de frontend).
// De MaxLengths zijn gelijk aan die in SocDbContext, zodat een te lange waarde
// een nette 400 geeft in plaats van een databasefout.
public class CreateCustomerDto
{
    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(100)]
    public string Sector { get; set; } = string.Empty;

    public DataIsolation DataIsolation { get; set; } = DataIsolation.SharedRowLevelSecurity;

    [MaxLength(50)]
    public string SlaProfile { get; set; } = string.Empty;

    [Range(1, 3650)]
    public int RetentionDays { get; set; } = 90;

    [MaxLength(50)]
    public string DataResidency { get; set; } = string.Empty;

    [MaxLength(100)]
    public string ContactName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(254)]
    public string ContactEmail { get; set; } = string.Empty;
}
