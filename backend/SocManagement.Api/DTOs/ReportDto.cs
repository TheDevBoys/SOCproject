namespace SocManagement.Api.DTOs;

// SOC-rapport over een periode, alleen over klanten waar de gebruiker toegang toe heeft.
public class ReportDto
{
    public int Days { get; set; }

    // Eerste dag van de periode (UTC). AlertsPerDay begint bij deze dag.
    public DateTime From { get; set; }

    public int CustomerCount { get; set; }

    // Cases afgehandeld in de periode, en hoeveel daarvan binnen de afhandeltermijn.
    public int CasesResolved { get; set; }
    public int ResolvedWithinSla { get; set; }

    // null = geen afgehandelde cases, dus geen percentage.
    public double? SlaCompliancePercent { get; set; }

    // Gemiddelde reactietijd (tot de case geopend werd), in minuten.
    public double? AvgFirstResponseMinutes { get; set; }

    // Gemiddelde afhandeltijd van Critical cases, in minuten.
    public double? AvgCriticalResolutionMinutes { get; set; }

    // Van alert naar case.
    public int AlertsReceived { get; set; }
    public int AlertsFalsePositive { get; set; }
    public int CasesCreated { get; set; }
    public int EscalatedToTier2 { get; set; }
    public int EscalatedToTier3 { get; set; }

    // Alerts per dag, oudste dag eerst.
    public List<int> AlertsPerDay { get; set; } = new();

    // Laagste naleving eerst.
    public List<CustomerSlaRowDto> PerCustomer { get; set; } = new();
}

public class CustomerSlaRowDto
{
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public int CasesResolved { get; set; }
    public int WithinSla { get; set; }
    public double CompliancePercent { get; set; }
    public double AvgResolutionMinutes { get; set; }
}
