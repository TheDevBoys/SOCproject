using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs.Users;

public class ResetMfaDto
{
    [Required]
    [StringLength(500, MinimumLength = 10, ErrorMessage = "Enter a reason of at least 10 characters.")]
    public string Reason { get; set; } = string.Empty;

    public bool IdentityVerified { get; set; }

    [Required]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Enter the 6-digit code from your authenticator app.")]
    public string AdministratorCode { get; set; } = string.Empty;
}
