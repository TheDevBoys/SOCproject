using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocManagement.Api.Auth;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;
using SocManagement.Api.Services;
namespace SocManagement.Api.Controllers;

// Vertelt ASP.NET dat dit een API-controller is.
// Dit zorgt ook dat een object-parameter (zoals CreateCustomerDto)
// automatisch uit de JSON in de body van het verzoek komt.
[ApiController]
[Authorize]
// Alle methodes in deze controller zijn bereikbaar via .../api/customers
[Route("api/customers")]
public class CustomersController : ControllerBase
{
    // Verbinding met de database.
    // private readonly = alleen deze klasse mag erbij en hij wordt niet meer vervangen.
    private readonly SocDbContext _context;

    // Constructor met dependency injection: ASP.NET geeft de SocDbContext zelf mee.
    // Klantscheiding: welke klanten mag de ingelogde gebruiker zien.
    private readonly ICustomerScope _customerScope;

    // Aanmaken en wijzigen van klanten komt in de audit log.
    private readonly IAuditService _audit;

    public CustomersController(SocDbContext context, ICustomerScope customerScope, IAuditService audit)
    {
        _context = context;
        _customerScope = customerScope;
        _audit = audit;
    }

    // GET http://localhost:3001/api/customers
    // Geeft alle klanten terug.
    [HttpGet]
    [Authorize(Policy = Permissions.Customers.Read)]
    public async Task<ActionResult<List<CustomerDto>>> GetCustomers()
    {
        // Select zet elke Customer om naar een CustomerDto.
        // ToListAsync haalt het resultaat uit de database als lijst.
        // Welke klanten mag deze gebruiker zien? (null = alle)
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);

        IQueryable<Customer> query = _context.Customers;

        if (allowed != null)
        {
            query = query.Where(c => allowed.Contains(c.Id));
        }

        var customers = await query
            .Select(CustomerDto.Projection)
            .ToListAsync();

        var modifiable = await _customerScope.GetModifiableCustomerIdsAsync(User);
        foreach (var customer in customers)
        {
            customer.CanModify = modifiable == null || modifiable.Contains(customer.Id);
        }

        // 200 met de lijst als JSON.
        return Ok(customers);
    }

    // GET http://localhost:3001/api/customers/5
    // {id:int} = het getal uit de URL komt in de parameter id.
    [HttpGet("{id:int}")]
    [Authorize(Policy = Permissions.Customers.Read)]
    public async Task<ActionResult<CustomerDto>> GetCustomer(int id)
    {
        // Zoek de klant met dit Id en zet hem om naar een CustomerDto.
        // FirstOrDefaultAsync geeft null als hij niet bestaat.
        var customer = await _context.Customers
            .Where(c => c.Id == id)
            .Select(CustomerDto.Projection)
            .FirstOrDefaultAsync();

        // Niet gevonden: statuscode 404.
        // Bestaat niet, of je hebt geen toegang tot deze klant: allebei 404.
        if (customer == null || !await _customerScope.CanAccessAsync(User, customer.Id))
        {
            return NotFound();
        }

        customer.CanModify = await _customerScope.CanModifyAsync(User, customer.Id);

        // Gevonden: statuscode 200 met de klant.
        return Ok(customer);
    }

    // POST http://localhost:3001/api/customers
    // Maakt een nieuwe klant aan.
    [HttpPost]
    [Authorize(Policy = Permissions.Customers.Create)]
    public async Task<ActionResult<CustomerDto>> CreateCustomer(CreateCustomerDto dto)
    {
        // Maak een nieuw Customer-model van de data uit de DTO.
        // Status staat niet in de DTO: een nieuwe klant krijgt de default uit het model (Onboarding).
        var customer = new Customer
        {
            Name = dto.Name,
            Sector = dto.Sector,
            DataIsolation = dto.DataIsolation,
            RetentionDays = dto.RetentionDays,
            DataResidency = dto.DataResidency,
            ContactName = dto.ContactName,
            ContactEmail = dto.ContactEmail
        };

        // Add = klaarzetten om op te slaan (nog niet in de database).
        _context.Customers.Add(customer);

        // SaveChangesAsync = echt opslaan. Daarna heeft customer.Id een waarde.
        await _context.SaveChangesAsync();

        // Pas na het opslaan weten we het Id van de klant, dus de audit-regel komt erna.
        await _audit.AddAsync(CustomerEvent(AuditActions.CustomerCreated, customer));
        await _context.SaveChangesAsync();

        // Zet het opgeslagen model om naar een DTO voor het antwoord.
        var result = CustomerDto.FromModel(customer);
        result.CanModify = await _customerScope.CanModifyAsync(User, customer.Id);

        // 201 (aangemaakt) met de URL van de nieuwe klant in de header.
        return CreatedAtAction(nameof(GetCustomer), new { id = customer.Id }, result);
    }

    // PUT http://localhost:3001/api/customers/5
    // Wijzigt een klant. Deactiveren = Status op Inactive zetten: de klant blijft bestaan,
    // zodat tickets, alerts en de audit log van die klant bewaard blijven.
    [HttpPut("{id:int}")]
    [Authorize(Policy = Permissions.Customers.Update)]
    public async Task<ActionResult<CustomerDto>> UpdateCustomer(int id, UpdateCustomerDto dto)
    {
        var customer = await _context.Customers.FindAsync(id);

        // Bestaat niet, of je hebt geen toegang tot deze klant: allebei 404.
        if (customer == null || !await _customerScope.CanAccessAsync(User, id))
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyAsync(User, id))
        {
            return Forbid();
        }

        // Is er iets veranderd aan de status? Dan noemen we dat apart in de audit log.
        var action = customer.Status != dto.Status && dto.Status == CustomerStatus.Inactive
            ? AuditActions.CustomerDeactivated
            : AuditActions.CustomerUpdated;
        var retentionChange = customer.RetentionDays != dto.RetentionDays
            ? $"Retention {customer.RetentionDays} -> {dto.RetentionDays} days"
            : null;

        customer.Name = dto.Name.Trim();
        customer.Sector = dto.Sector.Trim();
        customer.DataIsolation = dto.DataIsolation;
        customer.RetentionDays = dto.RetentionDays;
        customer.DataResidency = dto.DataResidency.Trim();
        customer.ContactName = dto.ContactName.Trim();
        customer.ContactEmail = dto.ContactEmail.Trim();
        customer.Status = dto.Status;

        await _audit.AddAsync(CustomerEvent(action, customer) with { Details = retentionChange });
        await _context.SaveChangesAsync();

        var result = CustomerDto.FromModel(customer);
        result.CanModify = true;
        return Ok(result);
    }

    private static AuditEvent CustomerEvent(string action, Customer customer) =>
        new(AuditCategory.Customer, action)
        {
            TargetType = AuditTargets.Customer,
            TargetId = customer.Id.ToString(),
            TargetName = customer.Name,
            CustomerId = customer.Id
        };
}
