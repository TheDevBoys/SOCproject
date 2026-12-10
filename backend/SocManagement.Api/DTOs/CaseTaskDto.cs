namespace SocManagement.Api.DTOs;

// Wat de server teruggeeft over een taak van een case.
public class CaseTaskDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsDone { get; set; }
    public DateTime? DueAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    // Naam van wie hem afvinkte. null zolang hij open staat.
    public string? CompletedByName { get; set; }

    public Guid? AssignedUserId { get; set; }
    public string? AssignedUserName { get; set; }

    // Rol van de uitvoerder, bijvoorbeeld "Tier2". De frontend maakt er "T2" van.
    public string? AssignedUserRole { get; set; }
}
