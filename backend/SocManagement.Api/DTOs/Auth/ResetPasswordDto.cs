using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Auth;

namespace SocManagement.Api.DTOs.Auth;

public class ResetPasswordDto
{
    [Required]
    [MaxLength(64)]
    public string Token { get; set; } = string.Empty;

    [Required]
    [MinLength(PasswordRules.MinimumLength, ErrorMessage = PasswordRules.LengthMessage)]
    [MaxLength(PasswordRules.MaximumLength, ErrorMessage = PasswordRules.LengthMessage)]
    public string Password { get; set; } = string.Empty;

    [Required]
    public string ConfirmPassword { get; set; } = string.Empty;
}
