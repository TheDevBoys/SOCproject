namespace SocManagement.Api.DTOs;

// Een medewerker aan wie een ticket kan worden toegewezen.
public class TicketAssigneeDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;

    // Rol, bijvoorbeeld "Tier2". De frontend maakt er "T2" van.
    public string Role { get; set; } = string.Empty;
}
