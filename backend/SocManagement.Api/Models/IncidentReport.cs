namespace SocManagement.Api.Models;

public class IncidentReport
{
    public const int MaxTextLength = 4000;

    public int Id { get; set; }

    public string Summary { get; set; } = string.Empty;

    public string? Recommendations { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; } = null!;

    public int TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;
}
