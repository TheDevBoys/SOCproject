namespace SocManagement.Api.Models;

// Een overdracht van een case aan een collega (#80): wie draagt over, aan wie en wanneer,
// met een toelichting en aandachtspunten, zodat de ontvanger verder kan zonder iets te missen.
// In de tijdlijn staat een regel "Handed over to ..." die naar deze overdracht wijst.
public class TicketHandover
{
    // Maximale lengte van de toelichting en van de aandachtspunten.
    public const int MaxTextLength = 1000;

    public int Id { get; set; }

    // Waarom de case wordt overgedragen en hoe ver het werk is. Verplicht.
    public string Explanation { get; set; } = string.Empty;

    // Waar de ontvanger op moet letten. Optioneel.
    public string? AttentionPoints { get; set; }

    public DateTime HandedOverAt { get; set; }

    public Guid FromUserId { get; set; }
    public User FromUser { get; set; } = null!;

    public Guid ToUserId { get; set; }
    public User ToUser { get; set; } = null!;

    public int TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;
}
