using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs;

// Wat de client stuurt om een klant te wijzigen: dezelfde velden als bij aanmaken, plus de status.
public class UpdateCustomerDto : CreateCustomerDto
{
    // Onboarding, Active of Inactive. Inactive = gedeactiveerd.
    [Required]
    public CustomerStatus Status { get; set; }
}
