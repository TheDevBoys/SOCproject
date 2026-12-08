using System.ComponentModel.DataAnnotations;

namespace SocManagement.Api.DTOs;

public class ChangePasswordDto
{
    [Required]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required]
    public string NewPassword { get; set; } = string.Empty;
    
    [Required]
    public string ConfirmNewPassword { get; set; } = string.Empty;
}