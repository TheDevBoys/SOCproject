using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs;

// Wat de client stuurt om een spoor toe te voegen.
// Type en Verdict controleert de controller (zie ObservableTypes en ObservableVerdicts).
public class CreateObservableDto
{
    [Required]
    [MaxLength(30)]
    public string Type { get; set; } = string.Empty;

    [Required]
    [MaxLength(500)]
    public string Value { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    public string Verdict { get; set; } = string.Empty;

    [MaxLength(300)]
    public string Context { get; set; } = string.Empty;
}
