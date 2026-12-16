using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

public class SearchResultDto
{
    public string Query { get; set; } = string.Empty;
    public List<SearchAlertDto> Alerts { get; set; } = new();
    public List<SearchCaseDto> Cases { get; set; } = new();
    public List<SearchObservableDto> Observables { get; set; } = new();
}

public class SearchAlertDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public Severity Severity { get; set; }
    public string Status { get; set; } = string.Empty;
    public string SourceDetail { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
}

public class SearchCaseDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public Severity Severity { get; set; }
    public string Status { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class SearchObservableDto
{
    public int Id { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Verdict { get; set; } = string.Empty;
    public int TicketId { get; set; }
    public string TicketTitle { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
}
