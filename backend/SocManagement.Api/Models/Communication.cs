namespace SocManagement.Api.Models;

public class Communication
{
    public int Id { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    // true = alleen voor het SOC-team. false = de klant ziet het bericht ook.
    // Default true: een bericht is intern tenzij de analist anders kiest.
    public bool IsInternal { get; set; } = true;


    public int TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;


    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
}
