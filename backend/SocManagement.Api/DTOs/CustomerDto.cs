using System.Linq.Expressions;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

public class CustomerDto
{
    public AccessLevel? AccessLevel { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string? GrantedByName { get; set; }
    public bool? CanModify { get; set; }

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
    public string Sector { get; set; } = string.Empty;
    public DataIsolation DataIsolation { get; set; }
    public int RetentionDays { get; set; }
    public string DataResidency { get; set; } = string.Empty;
    public string ContactName { get; set; } = string.Empty;
    public string ContactEmail { get; set; } = string.Empty;
    public CustomerStatus Status { get; set; }

    // Eén centrale plek voor Customer -> CustomerDto.
    // Een Expression (in plaats van een gewone methode) kan EF vertalen naar SQL,
    // zodat in .Select(CustomerDto.Projection) alleen deze kolommen worden opgehaald.
    public static readonly Expression<Func<Customer, CustomerDto>> Projection = c => new CustomerDto
    {
        Id = c.Id,
        Name = c.Name,
        Sector = c.Sector,
        DataIsolation = c.DataIsolation,
        RetentionDays = c.RetentionDays,
        DataResidency = c.DataResidency,
        ContactName = c.ContactName,
        ContactEmail = c.ContactEmail,
        Status = c.Status
    };

    // Dezelfde mapping als gewone functie, voor een Customer die al in het geheugen staat.
    private static readonly Func<Customer, CustomerDto> FromModelCompiled = Projection.Compile();

    public static CustomerDto FromModel(Customer customer) => FromModelCompiled(customer);
}
