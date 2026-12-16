using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs.Auth;

public class ValidateResetTokenDto
{
    [Required]
    [MaxLength(64)]
    public string Token { get; set; } = string.Empty;
}
