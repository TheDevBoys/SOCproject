using SocManagement.Api.DTOs;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

// Het deel van de SLA-logica dat de database nodig heeft.
// De rekenregels zelf staan in SlaTimers en SlaCalendar.
public interface ISlaService
{
    // De SLA-instellingen van een klant. Nog niets opgeslagen? Dan de standaardwaarden.
    Task<CustomerSlaSettings> GetSettingsAsync(int customerId);

    // Start de SLA-timers van een nieuw ticket (vult ticket.Sla).
    // Ticket.Priority, Severity, CustomerId en CreatedAt moeten al ingevuld zijn.
    Task StartAsync(Ticket ticket);

    Task EvaluateAsync(IReadOnlyCollection<AlertDto> alerts);
}
