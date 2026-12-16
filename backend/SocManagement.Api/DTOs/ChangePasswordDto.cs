using System.ComponentModel.DataAnnotations;
using SocManagement.Api.Auth;

namespace SocManagement.Api.DTOs;

public class ChangePasswordDto
{
    [Required]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required]
    [MinLength(PasswordRules.MinimumLength, ErrorMessage = PasswordRules.LengthMessage)]
    [MaxLength(PasswordRules.MaximumLength, ErrorMessage = PasswordRules.LengthMessage)]
    public string NewPassword { get; set; } = string.Empty;
    
    [Required]
    public string ConfirmNewPassword { get; set; } = string.Empty;
}