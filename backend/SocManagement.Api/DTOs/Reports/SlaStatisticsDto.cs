namespace SocManagement.Api.DTOs.Reports;

public class SlaStatisticsDto
{
    public bool Available { get; set; }
    public string? UnavailableReason { get; set; }

    public int CasesInPeriod { get; set; }
    public int CasesWithoutSla { get; set; }
    public int Measured { get; set; }
    public int Pending { get; set; }

    public double? CompliancePercentage { get; set; }
    public double? ResponseCompliancePercentage { get; set; }
    public double? ResolutionCompliancePercentage { get; set; }
    public int ResponseMeasured { get; set; }
    public int ResolutionMeasured { get; set; }

    public double? AverageFirstResponseMinutes { get; set; }
    public double? AverageResolutionMinutes { get; set; }

    public int? Breached { get; set; }
    public int ActiveBreaches { get; set; }
    public int CompletedBreaches { get; set; }
    public int? MetWithinTarget { get; set; }

    public List<SlaCustomerStatisticsDto> PerCustomer { get; set; } = new();
}

public class SlaCustomerStatisticsDto
{
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public int Cases { get; set; }
    public int Measured { get; set; }
    public int MetWithinTarget { get; set; }
    public int Breached { get; set; }
    public double? CompliancePercentage { get; set; }
    public double? AverageResolutionMinutes { get; set; }
}
