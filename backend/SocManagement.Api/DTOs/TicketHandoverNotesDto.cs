namespace SocManagement.Api.DTOs;

// De toelichting en aandachtspunten van een overdracht, bij de regel in de tijdlijn.
// Alleen voor medewerkers: een klant krijgt hier null.
public class TicketHandoverNotesDto
{
    public string ToUserName { get; set; } = string.Empty;
    public string Explanation { get; set; } = string.Empty;
    public string? AttentionPoints { get; set; }
}
