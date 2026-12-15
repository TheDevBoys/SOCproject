using System.Linq.Expressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Models;
using SocManagement.Api.Services;
using SocManagement.Api.Auth;
using System.Security.Claims;

namespace SocManagement.Api.Controllers;

[ApiController]
[Authorize]// alleen ingelogde gebruikers mogen deze controller gebruiken
[Route("api/alerts")]// alle methodes bereikbaar via .../api/alerts

public class AlertController : ControllerBase
{
    private readonly SocDbContext _context;

    // Klantscheiding: welke klanten mag de ingelogde gebruiker zien.
    private readonly ICustomerScope _customerScope;

    // SLA: start de timers van het ticket dat uit een alert ontstaat.
    private readonly ISlaService _slaService;

    // Triage-acties (promoten, koppelen, vals alarm, toewijzen) komen in de audit log.
    private readonly IAuditService _audit;

    public AlertController(SocDbContext context, ICustomerScope customerScope, ISlaService slaService, IAuditService audit)
    {
        _context = context;
        _customerScope = customerScope;
        _slaService = slaService;
        _audit = audit;
    }

    // Een regel in de audit log voor een triage-actie op deze alert. Opslaan doet de aanroeper.
    private Task AuditAsync(Alert alert, string action) =>
        _audit.AddAsync(User, HttpContext.Connection.RemoteIpAddress?.ToString(), Enums.AuditCategory.Alert,
            action, $"ALR-{alert.Id}", alert.CustomerId);

    // get api alerts
    // Sorteert zoals een alert queue: hoogste score bovenaan.
    [HttpGet]
    [Authorize(Policy = Permissions.Alerts.Read)]
    public async Task<ActionResult<AlertPageDto>> GetAlerts([FromQuery] AlertFilterDto filter)
    {
        // Welke klanten mag deze gebruiker zien? (null = alle)
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);

        IQueryable<Alert> query = _context.Alerts;

        if (allowed != null)
        {
            query = query.Where(a => allowed.Contains(a.CustomerId));
        }

        if (filter.CustomerId.HasValue)
        {
            query = query.Where(a => a.CustomerId == filter.CustomerId.Value);
        }

        if (filter.TicketId.HasValue)
        {
            query = query.Where(a => a.TicketId == filter.TicketId.Value);
        }

        if (filter.Severity.HasValue)
        {
            query = query.Where(a => a.Severity == filter.Severity.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Source))
        {
            query = query.Where(a => a.Source == filter.Source);
        }

        if (filter.Status == "open")
        {
            query = query.Where(a => a.Status == "New" || a.Status == "In triage");
        }
        else if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            query = query.Where(a => a.Status == filter.Status);
        }

        if (filter.From.HasValue)
        {
            query = query.Where(a => a.Timestamp >= filter.From.Value);
        }

        if (filter.To.HasValue)
        {
            query = query.Where(a => a.Timestamp <= filter.To.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            // int.TryParse kijkt of de zoektekst een getal is, zodat je ook op alert id kunt zoeken
            var isNumber = int.TryParse(search, out var searchId);

            query = query.Where(a =>
                a.Title.Contains(search) ||
                a.SourceDetail.Contains(search) ||
                (isNumber && a.Id == searchId));
        }

        var totalCount = await query.CountAsync();

        // Math.Clamp houdt een getal tussen een minimum en maximum, dus nooit meer dan 50 per pagina
        var pageSize = Math.Clamp(filter.PageSize, 1, 50);
        var page = Math.Max(filter.Page, 1);

        if (filter.Sort == "received")
        {
            query = query.OrderByDescending(a => a.Timestamp);
        }
        else if (filter.Sort == "sla")
        {
            query = query.OrderBy(a =>
                a.Severity == Severity.Critical ? a.Timestamp.AddHours(1) :
                a.Severity == Severity.High ? a.Timestamp.AddHours(4) :
                a.Severity == Severity.Medium ? a.Timestamp.AddHours(8) :
                a.Timestamp.AddHours(24));
        }
        else
        {
            query = query
                .OrderByDescending(a => a.Score)
                .ThenByDescending(a => a.Timestamp);
        }

        // Skip slaat de alerts van de vorige pagina's over en Take pakt alleen de alerts van deze pagina
        var alerts = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(ToDto)
            .ToListAsync();

        return Ok(new AlertPageDto
        {
            Items = alerts,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        });
    }
     // GET api/alerts/{id}
    // Haal een alert op met dit id.
    [HttpGet("{id:int}")]
    [Authorize(Policy = Permissions.Alerts.Read)]
    public async Task<ActionResult<AlertDto>> GetAlert(int id)
    {
        var alert = await _context.Alerts
            .Where(a => a.Id == id)
            .Select(ToDto)
            .FirstOrDefaultAsync();

        // Bestaat niet, of hoort bij een klant waar je geen toegang toe hebt: allebei 404.
        if (alert == null || !await _customerScope.CanAccessAsync(User, alert.CustomerId))
        {
            return NotFound();
        }

        return Ok(alert);
    }

    // POST api/alerts
    // Een nieuwe alert binnenkrijgen (later doet de securitytooling dit).
    [HttpPost]
    [Authorize(Policy = Permissions.Alerts.Create)]
    public async Task<ActionResult<AlertDto>> CreateAlert(CreateAlertDto dto)
    {
        var customerExists = await _context.Customers
            .AnyAsync(c => c.Id == dto.CustomerId);

        if (!customerExists)
        {
            return BadRequest("Customer does not exist.");
        }

        // Je mag alleen alerts aanmaken voor klanten waar je toegang toe hebt.
        if (!await _customerScope.CanAccessAsync(User, dto.CustomerId))
        {
            return NotFound("Customer does not exist.");
        }

        var alert = new Alert
        {
            Title = dto.Title,
            Source = dto.Source,
            Severity = dto.Severity,
            Score = dto.Score,
            SourceDetail = dto.SourceDetail,
            CustomerId = dto.CustomerId,
            Status = "New",               // een nieuwe alert begint altijd als New
            Timestamp = DateTime.UtcNow   // tijd bepaalt de server
            // TicketId blijft leeg: de alert hangt nog nergens aan
        };

        _context.Alerts.Add(alert);
        await _context.SaveChangesAsync();

        var result = await _context.Alerts
            .Where(a => a.Id == alert.Id)
            .Select(ToDto)
            .FirstAsync();

        return CreatedAtAction(nameof(GetAlert), new { id = alert.Id }, result);
    }
     private static readonly Expression<Func<Alert, AlertDto>> ToDto = a => new AlertDto
    {
        Id = a.Id,
        Title = a.Title,
        Source = a.Source,
        Severity = a.Severity,
        Status = a.Status,
        Timestamp = a.Timestamp,
        CustomerId = a.CustomerId,
        CustomerName = a.Customer.Name,
        TicketId = a.TicketId,
        Score = a.Score,
        SourceDetail = a.SourceDetail,
        AssignedUserId = a.AssignedUserId,
        AssignedUserName = a.AssignedUser != null ? a.AssignedUser.Name : null
    };

        // POST api/alerts/5/promote
    // Maakt van een alert een ticket (case) en koppelt de alert daaraan.
    // POST en geen PATCH, omdat er iets nieuws wordt aangemaakt: een ticket.
    [HttpPost("{id:int}/promote")]
    [Authorize(Policy = Permissions.Alerts.Triage)]
    public async Task<ActionResult<AlertDto>> PromoteToCase(int id)
    {
        var alert = await _context.Alerts.FindAsync(id);

        // Bestaat niet, of hoort bij een klant waar je geen toegang toe hebt: allebei 404.
        if (alert == null || !await _customerScope.CanAccessAsync(User, alert.CustomerId))
        {
            return NotFound();
        }

        // Hangt de alert al aan een ticket? Dan niet nog een keer promoten.
        // 409 Conflict = het verzoek botst met de huidige toestand.
        if (alert.TicketId != null)
        {
            return Conflict("Alert is already linked to a case.");
        }

        // Nieuw ticket met de gegevens van de alert.
        var ticket = new Ticket
        {
            Title = alert.Title,
            Description = $"Promoted from alert {alert.Id} ({alert.Source}).",
            Status = TicketStatuses.New,   // nog niemand is met de analyse begonnen
            Severity = alert.Severity,
            // Startwaarde: de ernst van de alert. De Security Coordinator kan dit later aanpassen.
            Priority = TicketPriorities.FromSeverity(alert.Severity).ToString(),
            CreatedAt = DateTime.UtcNow,
            CustomerId = alert.CustomerId  // zelfde klant als de alert
        };

        // Beide SLA-timers starten zodra het ticket wordt aangemaakt.
        await _slaService.StartAsync(ticket);

        // De alert aan het nieuwe ticket koppelen.
        // We zetten de navigation property, niet het Id: het ticket heeft
        // nog geen Id, want het is nog niet opgeslagen. EF regelt dat zelf.
        alert.Ticket = ticket;
        alert.Status = "Promoted";

        // Eerste regel in de geschiedenis van de nieuwe case, met wie hem aanmaakte.
        ticket.History.Add(new TicketHistory
        {
            Action = $"Case created from alert ALR-{alert.Id}",
            Timestamp = ticket.CreatedAt,
            UserId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!)
        });

        // Eén keer opslaan: EF slaat eerst het ticket op, krijgt het Id,
        // en vult dat daarna in bij alert.TicketId.
        _context.Tickets.Add(ticket);
        await AuditAsync(alert, "Alert promoted to case");
        await _context.SaveChangesAsync();

        var result = await _context.Alerts
            .Where(a => a.Id == alert.Id)
            .Select(ToDto)
            .FirstAsync();

        return Ok(result);
    }
        // PATCH api/alerts/5/link
    // Koppelt een alert aan een ticket dat al bestaat.
    // Handig als meerdere alerts bij dezelfde aanval horen.
    [HttpPatch("{id:int}/link")]
    [Authorize(Policy = Permissions.Alerts.Triage)]
    public async Task<ActionResult<AlertDto>> LinkToCase(int id, LinkAlertDto dto)
    {
        var alert = await _context.Alerts.FindAsync(id);

        // Bestaat niet, of hoort bij een klant waar je geen toegang toe hebt: allebei 404.
        if (alert == null || !await _customerScope.CanAccessAsync(User, alert.CustomerId))
        {
            return NotFound();
        }

        if (alert.TicketId != null)
        {
            return Conflict("Alert is already linked to a case.");
        }

        var ticket = await _context.Tickets.FindAsync(dto.TicketId);

        if (ticket == null)
        {
            return BadRequest("Ticket does not exist.");
        }

        // Belangrijk voor de scheiding tussen klanten:
        // een alert van klant A mag nooit aan een ticket van klant B hangen.
        if (ticket.CustomerId != alert.CustomerId)
        {
            return BadRequest("Alert and ticket belong to different customers.");
        }

        alert.TicketId = ticket.Id;
        alert.Status = "Linked";

        await AuditAsync(alert, $"Alert linked to CASE-{dto.TicketId:D4}");
        await _context.SaveChangesAsync();

        var result = await _context.Alerts
            .Where(a => a.Id == alert.Id)
            .Select(ToDto)
            .FirstAsync();

        return Ok(result);
    }

        // PATCH api/alerts/5/false-positive
    // Sluit een alert af als vals alarm. Er komt geen ticket.
    [HttpPatch("{id:int}/false-positive")]
    [Authorize(Policy = Permissions.Alerts.Triage)]
    public async Task<ActionResult<AlertDto>> CloseAsFalsePositive(int id)
    {
        var alert = await _context.Alerts.FindAsync(id);

        // Bestaat niet, of hoort bij een klant waar je geen toegang toe hebt: allebei 404.
        if (alert == null || !await _customerScope.CanAccessAsync(User, alert.CustomerId))
        {
            return NotFound();
        }

        // Hangt hij al aan een case? Dan is het geen vals alarm meer.
        if (alert.TicketId != null)
        {
            return Conflict("Alert is linked to a case and cannot be closed as false positive.");
        }

        alert.Status = "FalsePositive";

        await AuditAsync(alert, "Alert closed as false positive");
        await _context.SaveChangesAsync();

        var result = await _context.Alerts
            .Where(a => a.Id == alert.Id)
            .Select(ToDto)
            .FirstAsync();

        return Ok(result);
    }

    // PATCH api/alerts/5/assign
    // Wijst een alert toe aan een analist. Een nieuwe alert gaat dan naar "In triage".
    [HttpPatch("{id:int}/assign")]
    [Authorize(Policy = Permissions.Alerts.Triage)]
    public async Task<ActionResult<AlertDto>> AssignAlert(int id, AssignAlertDto dto)
    {
        var alert = await _context.Alerts.FindAsync(id);

        // Bestaat niet, of hoort bij een klant waar je geen toegang toe hebt: allebei 404.
        if (alert == null || !await _customerScope.CanAccessAsync(User, alert.CustomerId))
        {
            return NotFound();
        }

        if (dto.AssignedUserId.HasValue)
        {
            var userExists = await _context.Users.AnyAsync(u => u.Id == dto.AssignedUserId.Value);

            if (!userExists)
            {
                return BadRequest("Assigned user does not exist.");
            }
        }

        alert.AssignedUserId = dto.AssignedUserId;

        // Iemand pakt de alert op: van New naar In triage (precies zoals de frontend het noemt).
        if (dto.AssignedUserId.HasValue && alert.Status == "New")
        {
            alert.Status = "In triage";
        }

        await AuditAsync(alert, dto.AssignedUserId.HasValue ? "Alert assigned" : "Alert assignment removed");
        await _context.SaveChangesAsync();

        var result = await _context.Alerts
            .Where(a => a.Id == alert.Id)
            .Select(ToDto)
            .FirstAsync();

        return Ok(result);
    }
}
