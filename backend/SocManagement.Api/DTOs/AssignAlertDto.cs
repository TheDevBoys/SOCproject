namespace SocManagement.Api.DTOs;

// Wat de client stuurt om een alert aan een analist toe te wijzen.
// null = de toewijzing weghalen.
public class AssignAlertDto
{
    public Guid? AssignedUserId { get; set; }
}
