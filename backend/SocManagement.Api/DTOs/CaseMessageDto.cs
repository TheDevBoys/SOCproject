namespace SocManagement.Api.DTOs;

// Een bericht in de case chat.
public class CaseMessageDto
{
    public int Id { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    // true = alleen het SOC-team ziet het. false = de klant ziet het ook.
    public bool IsInternal { get; set; }

    public Guid UserId { get; set; }
    public string UserName { get; set; } = string.Empty;

    // Rol van de schrijver, bijvoorbeeld "Tier2" of "Customer".
    public string UserRole { get; set; } = string.Empty;
}
