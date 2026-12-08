using SocManagement.Api.Enums;

namespace SocManagement.Api.Models;

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    // Branche van de klant, bijvoorbeeld "Finance" of "Healthcare".
    public string Sector { get; set; } = string.Empty;

    // Hoe de data van deze klant gescheiden is (opgeslagen als tekst, zie SocDbContext).
    public DataIsolation DataIsolation { get; set; } = DataIsolation.SharedRowLevelSecurity;

    // Naam van het SLA-profiel, bijvoorbeeld "Gold". Bewust geen enum: profielen kunnen veranderen.
    public string SlaProfile { get; set; } = string.Empty;

    // Hoeveel dagen data van deze klant bewaard wordt.
    public int RetentionDays { get; set; }

    // Waar de data fysiek staat, bijvoorbeeld "NL" (eis K-06).
    public string DataResidency { get; set; } = string.Empty;

    // Contactpersoon bij de klant.
    public string ContactName { get; set; } = string.Empty;
    public string ContactEmail { get; set; } = string.Empty;

    // Nieuwe klanten beginnen in Onboarding.
    public CustomerStatus Status { get; set; } = CustomerStatus.Onboarding;

    public List<Ticket> Tickets { get; set; } = new();
    public List<Alert> Alerts { get; set; } = new();

    // Customer 1 - 0..* TenantAccess (welke gebruikers toegang hebben)
    public List<TenantAccess> TenantAccesses { get; set; } = new();

    // Customer 1 - 0..* User (klantgebruikers die namens deze klant inloggen)
    public List<User> Users { get; set; } = new();

    // Customer 1 - 0..1 SLA-instellingen. Leeg = de standaard-SLA geldt.
    public CustomerSlaSettings? SlaSettings { get; set; }
}
