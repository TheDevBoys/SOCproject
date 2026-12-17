using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

// Body van PATCH api/tickets/5/handover (#80).
public class HandoverTicketDto
{
    // De collega die de case overneemt. Guid? zodat een ontbrekende ontvanger een nette 400 geeft.
    [Required(ErrorMessage = "Choose who takes over the case.")]
    public Guid? ToUserId { get; set; }

    // Waarom je overdraagt en hoe ver het werk is. Verplicht.
    [Required(ErrorMessage = "Enter an explanation for the handover.")]
    [StringLength(TicketHandover.MaxTextLength, ErrorMessage = "The explanation may contain at most 1000 characters.")]
    public string Explanation { get; set; } = string.Empty;

    // Waar de ontvanger op moet letten. Optioneel.
    [StringLength(TicketHandover.MaxTextLength, ErrorMessage = "The attention points may contain at most 1000 characters.")]
    public string? AttentionPoints { get; set; }
}
