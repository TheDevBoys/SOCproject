using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs.Auth;

public class ForgotPasswordDto
{
    [Required]
    [MaxLength(254)]
    public string Email { get; set; } = string.Empty;
}
