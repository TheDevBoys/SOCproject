using SocManagement.Api.DTOs.Reports;
using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

public class ReportsDto
{
    public int Period { get; set; }
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public DateTime GeneratedAt { get; set; }
    public int? CustomerId { get; set; }
    public List<ReportCustomerDto> Customers { get; set; } = new();
    public AlertStatisticsDto Alerts { get; set; } = new();
    public CaseStatisticsDto Cases { get; set; } = new();
    public SlaStatisticsDto Sla { get; set; } = new();
}

public class ReportCustomerDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class ReportCustomerCountDto
{
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class ReportSeverityCountDto
{
    public Severity Severity { get; set; }
    public int Count { get; set; }
}

public class ReportDailyCountDto
{
    public DateOnly Date { get; set; }
    public int Count { get; set; }
}
