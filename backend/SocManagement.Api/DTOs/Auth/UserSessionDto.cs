namespace SocManagement.Api.DTOs.Auth;

public class UserSessionDto
{
    public Guid Id { get; set; }
    public string DeviceType { get; set; } = string.Empty;
    public string OperatingSystem { get; set; } = string.Empty;
    public string Browser { get; set; } = string.Empty;
    public string? DeviceModel { get; set; }
    public string? Country { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime LastActiveAt { get; set; }
    public bool IsCurrent { get; set; }
}
