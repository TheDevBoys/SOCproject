namespace SocManagement.Api.DTOs;

public class CaseStatisticsDto
{
    public int Created { get; set; }
    public int CurrentlyOpen { get; set; }
    public int CurrentlyClosed { get; set; }
    public List<ReportCustomerCountDto> PerCustomer { get; set; } = new();
    public List<ReportSeverityCountDto> PerSeverity { get; set; } = new();
    public List<CaseTierCountDto> PerTier { get; set; } = new();
    public int EscalationsToTier2 { get; set; }
    public int EscalationsToTier3 { get; set; }
}

public class CaseTierCountDto
{
    public int Tier { get; set; }
    public int Count { get; set; }
}
