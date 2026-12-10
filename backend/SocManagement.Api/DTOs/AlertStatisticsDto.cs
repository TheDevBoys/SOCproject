namespace SocManagement.Api.DTOs;

public class AlertStatisticsDto
{
    public int Total { get; set; }
    public List<ReportDailyCountDto> PerDay { get; set; } = new();
    public List<ReportCustomerCountDto> PerCustomer { get; set; } = new();
    public List<ReportSeverityCountDto> PerSeverity { get; set; } = new();
    public List<AlertSourceCountDto> PerSource { get; set; } = new();
    public int CurrentFalsePositives { get; set; }
    public double? CurrentFalsePositivePercentage { get; set; }
    public int CurrentPromotedToCase { get; set; }
    public int CurrentLinkedToExistingCase { get; set; }
}

public class AlertSourceCountDto
{
    public string Source { get; set; } = string.Empty;
    public int Count { get; set; }
}
