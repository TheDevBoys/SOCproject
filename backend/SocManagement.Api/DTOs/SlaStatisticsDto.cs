namespace SocManagement.Api.DTOs;

public class SlaStatisticsDto
{
    public bool Available { get; set; }
    public string? UnavailableReason { get; set; }
    public double? CompliancePercentage { get; set; }
    public double? AverageFirstResponseMinutes { get; set; }
    public double? AverageResolutionMinutes { get; set; }
    public int? Breached { get; set; }
    public int? MetWithinTarget { get; set; }
    public List<SlaCustomerStatisticsDto> PerCustomer { get; set; } = new();
}

public class SlaCustomerStatisticsDto
{
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public int Cases { get; set; }
    public int MetWithinTarget { get; set; }
    public double? CompliancePercentage { get; set; }
    public double? AverageResolutionMinutes { get; set; }
}
