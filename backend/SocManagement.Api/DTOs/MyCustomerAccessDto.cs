using SocManagement.Api.Enums;

namespace SocManagement.Api.DTOs;

// Een klant waar de ingelogde medewerker nu toegang toe heeft.
public class MyCustomerAccessDto
{
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public AccessLevel AccessLevel { get; set; }

    // Null = geen einddatum.
    public DateTime? ExpiresAt { get; set; }
}
