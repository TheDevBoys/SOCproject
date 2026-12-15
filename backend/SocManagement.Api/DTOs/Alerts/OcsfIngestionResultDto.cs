namespace SocManagement.Api.DTOs.Alerts;

public class OcsfIngestionResultDto
{
    public int Accepted { get; set; }
    public int Duplicates { get; set; }
    public List<int> AlertIds { get; set; } = new();
    public List<OcsfRejectionDto> Rejected { get; set; } = new();
}

public class OcsfRejectionDto
{
    public int Index { get; set; }
    public string Error { get; set; } = string.Empty;
}
