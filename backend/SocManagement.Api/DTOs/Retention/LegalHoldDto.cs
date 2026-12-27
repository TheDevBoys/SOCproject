namespace SocManagement.Api.DTOs.Retention;

// Een case onder legal hold.
public class LegalHoldDto
{
    public int TicketId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTime Since { get; set; }
    public bool CanModify { get; set; }
}
