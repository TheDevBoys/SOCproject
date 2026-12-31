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
using System.Text.Json;
using Microsoft.AspNetCore.RateLimiting;
using SocManagement.Api.DTOs.Alerts;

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
    private readonly IOcsfIngestionService _ocsf;

    public AlertController(SocDbContext context, ICustomerScope customerScope, ISlaService slaService, IAuditService audit,
        IOcsfIngestionService ocsf)
    {
        _context = context;
        _customerScope = customerScope;
        _slaService = slaService;
        _audit = audit;
        _ocsf = ocsf;
    }

    // Een regel in de audit log voor een triage-actie op deze alert. Opslaan doet de aanroeper.
    private Task AuditAsync(Alert alert, string action, string? details = null) =>
        _audit.AddAsync(new AuditEvent(Enums.AuditCategory.Alert, action)
        {
            TargetType = AuditTargets.Alert,
            TargetId = alert.Id.ToString(),
            TargetName = AuditTargets.AlertReference(alert.Id),
            CustomerId = alert.CustomerId,
            Details = details
        });

    // get api alerts
    // Sorteert zoals een alert queue: hoogste score bovenaan.
    [HttpGet]
    [Authorize(Policy = Permissions.Alerts.Read)]
    public async Task<ActionResult<AlertPageDto>> GetAlerts([FromQuery] AlertFilterDto filter)
    {
        // Welke klanten mag deze gebruiker zien? (null = alle)
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);

        IQueryable<Alert> query = _context.Alerts.AsNoTracking();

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
            // Zoeken op alert id kan als "515" en als "ALR-515", zoals het in de lijst staat.
            // int.TryParse kijkt of de rest van de zoektekst een getal is.
            var idText = search.StartsWith("ALR-", StringComparison.OrdinalIgnoreCase) ? search[4..] : search;
            var isNumber = int.TryParse(idText, out var searchId);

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
            query = query.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id);
        }
        else
        {
            query = query
                .OrderByDescending(a => a.Severity)
                .ThenByDescending(a => a.Score)
                .ThenBy(a => a.Timestamp)
                .ThenBy(a => a.Id);
        }

        // Skip slaat de alerts van de vorige pagina's over en Take pakt alleen de alerts van deze pagina
        var alerts = await query
            .Skip((int)Math.Min((page - 1L) * pageSize, int.MaxValue))
            .Take(pageSize)
            .Select(ToDto)
            .ToListAsync();

        var modifiable = await _customerScope.GetModifiableCustomerIdsAsync(User);
        foreach (var alert in alerts)
        {
            alert.CanModify = modifiable == null || modifiable.Contains(alert.CustomerId);
        }

        await _slaService.EvaluateAsync(alerts);

        return Ok(new AlertPageDto
        {
            Items = alerts,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        });
    }

    [HttpGet("sources")]
    [Authorize(Policy = Permissions.Alerts.Read)]
    public async Task<ActionResult<List<string>>> GetSources()
    {
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);

        IQueryable<Alert> query = _context.Alerts;

        if (allowed != null)
        {
            query = query.Where(a => allowed.Contains(a.CustomerId));
        }

        return Ok(await query
            .Where(a => a.Source != string.Empty)
            .Select(a => a.Source)
            .Distinct()
            .OrderBy(source => source)
            .ToListAsync());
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

        alert.CanModify = await _customerScope.CanModifyAsync(User, alert.CustomerId);
        await _slaService.EvaluateAsync([alert]);
        return Ok(alert);
    }

    [HttpGet("{id:int}/observables")]
    [Authorize(Policy = Permissions.Alerts.Read)]
    public async Task<ActionResult<List<ObservableDto>>> GetObservables(int id)
    {
        var customerId = await _context.Alerts.Where(a => a.Id == id).Select(a => (int?)a.CustomerId).FirstOrDefaultAsync();

        if (customerId == null || !await _customerScope.CanAccessAsync(User, customerId.Value))
        {
            return NotFound();
        }

        return Ok(await _context.Observables
            .Where(o => o.AlertId == id)
            .OrderBy(o => o.Id)
            .Select(o => new ObservableDto
            {
                Id = o.Id,
                Type = o.Type,
                Value = o.Value,
                Verdict = o.Verdict,
                Context = o.Context,
                CreatedAt = o.CreatedAt
            })
            .ToListAsync());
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
            return NotFound("Customer does not exist.");
        }

        // Je mag alleen alerts aanmaken voor klanten waar je toegang toe hebt.
        if (!await _customerScope.CanAccessAsync(User, dto.CustomerId))
        {
            return NotFound("Customer does not exist.");
        }

        if (!await _customerScope.CanModifyAsync(User, dto.CustomerId))
        {
            return Forbid();
        }

        if (dto.Observables.Any(o => !ObservableTypes.All.Contains(o.Type)))
        {
            return BadRequest($"Type must be {string.Join(", ", ObservableTypes.All)}.");
        }

        var now = DateTime.UtcNow;
        var alert = new Alert
        {
            Title = dto.Title,
            Source = dto.Source,
            Severity = dto.Severity,
            Score = dto.Score,
            SourceDetail = dto.SourceDetail,
            CustomerId = dto.CustomerId,
            Status = "New",               // een nieuwe alert begint altijd als New
            Observables = dto.Observables
                .Select(o => (o.Type, Value: o.Value.Trim()))
                .DistinctBy(o => (o.Type, o.Value.ToUpperInvariant()))
                .Select(o => new Observable { Type = o.Type, Value = o.Value, Verdict = ObservableVerdicts.Unknown, CreatedAt = now })
                .ToList(),
            Timestamp = now
            // TicketId blijft leeg: de alert hangt nog nergens aan
        };

        _context.Alerts.Add(alert);
        await _context.SaveChangesAsync();

        var result = await GetDtoAsync(alert.Id);
        result.CanModify = true;
        return CreatedAtAction(nameof(GetAlert), new { id = alert.Id }, result);
    }
    [HttpPost("ingest/ocsf")]
    [Authorize(Policy = Permissions.Alerts.Create)]
    [EnableRateLimiting(RateLimitPolicies.Ingestion)]
    [RequestSizeLimit(OcsfIngestionService.MaxRequestBytes)]
    public async Task<ActionResult<OcsfIngestionResultDto>> IngestOcsf([FromQuery] int customerId, CancellationToken cancellationToken)
    {
        if (customerId <= 0 ||
            !await _context.Customers.AnyAsync(c => c.Id == customerId, cancellationToken) ||
            !await _customerScope.CanAccessAsync(User, customerId))
        {
            return NotFound("Customer does not exist.");
        }

        if (!await _customerScope.CanModifyAsync(User, customerId))
        {
            return Forbid();
        }

        if (Request.ContentLength is > OcsfIngestionService.MaxRequestBytes)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, "The request body is too large.");
        }

        if (Request.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) != true)
        {
            return StatusCode(StatusCodes.Status415UnsupportedMediaType, "Send the events as application/json.");
        }

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(Request.Body, new JsonDocumentOptions { MaxDepth = 32 }, cancellationToken);
        }
        catch (JsonException)
        {
            return BadRequest("The body is not valid JSON.");
        }

        using (document)
        {
            try
            {
                var result = await _ocsf.IngestAsync(customerId, document.RootElement, cancellationToken);

                if (result.Accepted == 0 && result.Duplicates == 0 && result.Rejected.Count > 0)
                {
                    return UnprocessableEntity(result);
                }

                return Ok(result);
            }
            catch (OcsfConflictException ex)
            {
                return Conflict(ex.Message);
            }
        }
    }

     private static readonly Expression<Func<Alert, AlertDto>> ToDto = a => new AlertDto
    {
        Id = a.Id,
        Title = a.Title,
        Source = a.Source,
        Severity = a.Severity,
        Status = a.Status,
        Timestamp = a.Timestamp,
        ClosedAt = a.ClosedAt,
        Description = a.Description,
        CustomerId = a.CustomerId,
        CustomerName = a.Customer.Name,
        TicketId = a.TicketId,
        Score = a.Score,
        SourceDetail = a.SourceDetail,
        AssignedUserId = a.AssignedUserId,
        AssignedUserName = a.AssignedUser != null ? a.AssignedUser.Name : null
    };

    private async Task<AlertDto> GetDtoAsync(int id)
    {
        var alert = await _context.Alerts.Where(a => a.Id == id).Select(ToDto).FirstAsync();
        await _slaService.EvaluateAsync([alert]);
        return alert;
    }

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

        if (!await _customerScope.CanModifyAsync(User, alert.CustomerId))
        {
            return Forbid();
        }

        // Hangt de alert al aan een ticket? Dan niet nog een keer promoten.
        // 409 Conflict = het verzoek botst met de huidige toestand.
        if (alert.TicketId != null)
        {
            return Conflict("Alert is already linked to a case.");
        }

        var priority = TicketPriorities.FromSeverity(alert.Severity);

        // Nieuw ticket met de gegevens van de alert.
        var ticket = new Ticket
        {
            Title = alert.Title,
            Description = $"Promoted from alert {alert.Id} ({alert.Source}).",
            Status = TicketStatuses.New,   // nog niemand is met de analyse begonnen
            Severity = alert.Severity,
            // Startwaarde: de ernst van de alert. De Security Coordinator kan dit later aanpassen.
            Priority = priority.ToString(),
            Tier = TicketTiers.ForPriority(priority),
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
        alert.ClosedAt = ticket.CreatedAt;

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
        await AuditAsync(alert, AuditActions.AlertPromoted);
        await _context.SaveChangesAsync();

        await _audit.AddAsync(new AuditEvent(Enums.AuditCategory.Case, AuditActions.CaseCreated)
        {
            TargetType = AuditTargets.Case,
            TargetId = ticket.Id.ToString(),
            TargetName = AuditTargets.CaseReference(ticket.Id),
            CustomerId = ticket.CustomerId,
            Details = $"Promoted from {AuditTargets.AlertReference(alert.Id)}"
        });
        await _context.SaveChangesAsync();

        var result = await GetDtoAsync(alert.Id);
        result.CanModify = await _customerScope.CanModifyAsync(User, result.CustomerId);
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

        if (!await _customerScope.CanModifyAsync(User, alert.CustomerId))
        {
            return Forbid();
        }

        if (alert.TicketId != null)
        {
            return Conflict("Alert is already linked to a case.");
        }

        var ticket = await _context.Tickets.FindAsync(dto.TicketId);

        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return BadRequest("Ticket does not exist.");
        }

        if (ticket.Status == TicketStatuses.Closed)
        {
            return Conflict("Alerts cannot be linked to a closed case.");
        }

        // Belangrijk voor de scheiding tussen klanten:
        // een alert van klant A mag nooit aan een ticket van klant B hangen.
        if (ticket.CustomerId != alert.CustomerId)
        {
            return BadRequest("Alert and ticket belong to different customers.");
        }

        alert.TicketId = ticket.Id;
        alert.Status = "Linked";
        alert.ClosedAt = DateTime.UtcNow;

        await AuditAsync(alert, AuditActions.AlertLinked, $"Linked to {AuditTargets.CaseReference(ticket.Id)}");
        await _context.SaveChangesAsync();

        var result = await GetDtoAsync(alert.Id);
        result.CanModify = await _customerScope.CanModifyAsync(User, result.CustomerId);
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

        if (!await _customerScope.CanModifyAsync(User, alert.CustomerId))
        {
            return Forbid();
        }

        // Hangt hij al aan een case? Dan is het geen vals alarm meer.
        if (alert.TicketId != null)
        {
            return Conflict("Alert is linked to a case and cannot be closed as false positive.");
        }

        if (alert.Status == "FalsePositive")
        {
            return Conflict("Alert is already closed as false positive.");
        }

        alert.Status = "FalsePositive";
        alert.ClosedAt = DateTime.UtcNow;

        await AuditAsync(alert, AuditActions.AlertFalsePositive);
        await _context.SaveChangesAsync();

        var result = await GetDtoAsync(alert.Id);
        result.CanModify = await _customerScope.CanModifyAsync(User, result.CustomerId);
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

        if (!await _customerScope.CanModifyAsync(User, alert.CustomerId))
        {
            return Forbid();
        }

        if (dto.AssignedUserId.HasValue && !await _customerScope.CanBeAssignedAsync(dto.AssignedUserId.Value, alert.CustomerId))
        {
            return BadRequest("Assign the alert to an active SOC employee with full access to this customer.");
        }

        alert.AssignedUserId = dto.AssignedUserId;

        // Iemand pakt de alert op: van New naar In triage (precies zoals de frontend het noemt).
        if (dto.AssignedUserId.HasValue && alert.Status == "New")
        {
            alert.Status = "In triage";
        }

        await AuditAsync(alert, dto.AssignedUserId.HasValue ? AuditActions.AlertAssigned : AuditActions.AlertAssignmentRemoved);
        await _context.SaveChangesAsync();

        var result = await GetDtoAsync(alert.Id);
        result.CanModify = await _customerScope.CanModifyAsync(User, result.CustomerId);
        return Ok(result);
    }
}
