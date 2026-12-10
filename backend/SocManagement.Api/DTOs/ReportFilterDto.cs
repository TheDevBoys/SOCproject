namespace SocManagement.Api.DTOs;

public class ReportFilterDto
{
    public static readonly int[] AllowedPeriods = [7, 30, 90];

    public int Period { get; set; } = 30;

    public int? CustomerId { get; set; }
}
