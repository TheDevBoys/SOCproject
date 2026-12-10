namespace SocManagement.Api.DTOs;

// Wat de server teruggeeft over een spoor (observable) van een case.
public class ObservableDto
{
    public int Id { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Verdict { get; set; } = string.Empty;
    public string Context { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string? CreatedByName { get; set; }
}
