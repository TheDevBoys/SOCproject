namespace SocManagement.Api.DTOs;

// Een klant in de keuzelijst van een toegangsaanvraag. Bewust alleen het id en de bedrijfsnaam:
// de medewerker heeft nog geen toegang en mag verder niets van deze klant zien.
public class RequestableCustomerDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}
