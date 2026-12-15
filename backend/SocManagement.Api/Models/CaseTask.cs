namespace SocManagement.Api.Models;

// Een taak binnen een case, bijvoorbeeld "Accounts blokkeren".
// Samen vormen de taken de checklist (playbook) van een case.
public class CaseTask
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    // Afgevinkt of niet.
    public bool IsDone { get; set; }

    // Wanneer de taak klaar moet zijn. null = geen deadline.
    public DateTime? DueAt { get; set; }

    public DateTime CreatedAt { get; set; }

    // Wanneer en door wie hij is afgevinkt. null zolang hij open staat.
    public DateTime? CompletedAt { get; set; }
    public Guid? CompletedById { get; set; }
    public User? CompletedBy { get; set; }

    // Wie de taak uitvoert. null = nog niemand.
    public Guid? AssignedUserId { get; set; }
    public User? AssignedUser { get; set; }

    public int TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;
}
