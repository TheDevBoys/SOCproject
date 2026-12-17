using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocManagement.Api.Auth;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Models;
using SocManagement.Api.Services;
using System.Security.Claims; // nodig om de ingelogde gebruikers te lezen.
using System.Linq.Expressions; // nodig voor Expression

namespace SocManagement.Api.Controllers;

//verteld asp.net dat dit een api controller is.
[ApiController]
//authorisatie, niet ingelogd direct 401
[Authorize]
//route bepaalt de adres. alle methodes in de controller zijn bereikbaar via .../api/tickets
[Route("api/tickets")]


public class TicketsController : ControllerBase
{
    private const string CannotBeAssignedMessage =
        "This employee cannot handle this case. They need full access to the customer, permission to update cases and a high enough tier.";

    // verbinding met de database. private en readonly dit betekend dat dit alleen deze klasse er bij mag en na het instellen niet meer aangepast kan worden.
    private readonly SocDbContext _context;
    // De statussen van een case staan in Models/TicketStatuses.cs, precies zoals de standaard-SLA ze noemt.
    // Klantscheiding: welke klanten mag de ingelogde gebruiker zien.
    private readonly ICustomerScope _customerScope;
    // SLA: start de timers van nieuwe tickets.
    private readonly ISlaService _slaService;

    // Belangrijke acties op een case (aanmaken, status, escaleren) komen in de audit log.
    private readonly IAuditService _audit;

    public TicketsController(SocDbContext context, ICustomerScope customerScope, ISlaService slaService, IAuditService audit)// constructor dependency injection
    {
        _context = context;
        _customerScope = customerScope;
        _slaService = slaService;
        _audit = audit;
    }

    // Een regel in de audit log over deze case. Opslaan doet de aanroeper.
    private Task AuditAsync(Ticket ticket, string action, string? details = null) =>
        _audit.AddAsync(new AuditEvent(Enums.AuditCategory.Case, action)
        {
            TargetType = AuditTargets.Case,
            TargetId = ticket.Id.ToString(),
            TargetName = AuditTargets.CaseReference(ticket.Id),
            CustomerId = ticket.CustomerId,
            Details = details
        });

    [HttpGet]// dit is een get methode. deze methode wordt uitgevoerd als er een get request naar de route gestuurd wordt.
    [Authorize(Policy = Permissions.Tickets.Read)] // alleen gebruikers met het recht ticket.read
    public async Task<ActionResult<List<TicketDto>>> GetTickets([FromQuery] TicketFilterDto filter)
    {
        if (!string.IsNullOrWhiteSpace(filter.Status) && !TicketStatuses.All.Contains(filter.Status))
        {
            return BadRequest($"Status must be {string.Join(", ", TicketStatuses.All)}.");
        }

        if (filter.From > filter.To)
        {
            return BadRequest("From must be before to.");
        }

        // Welke klanten mag deze gebruiker zien? (null = alle)
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);

        // IQueryable = een query die nog niet is uitgevoerd. We kunnen er dus nog een filter aan toevoegen.
        IQueryable<Ticket> query = _context.Tickets.AsNoTracking();

        if (allowed != null)
        {
            // Contains wordt in SQL: WHERE CustomerId IN (1, 4, 7)
            query = query.Where(t => allowed.Contains(t.CustomerId));
        }

        // De filters komen bovenop de klantscheiding: filteren op een klant zonder toegang geeft een lege lijst.
        if (filter.CustomerId.HasValue)
        {
            query = query.Where(t => t.CustomerId == filter.CustomerId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            query = query.Where(t => t.Status == filter.Status);
        }

        if (filter.Priority.HasValue)
        {
            var priority = filter.Priority.Value.ToString();
            query = query.Where(t => t.Priority == priority);
        }

        if (filter.From.HasValue)
        {
            query = query.Where(t => t.CreatedAt >= filter.From.Value);
        }

        if (filter.To.HasValue)
        {
            query = query.Where(t => t.CreatedAt <= filter.To.Value);
        }

        if (filter.AssignedToMe)
        {
            var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            query = query.Where(t => t.AssignedUserId == userId);
        }

        var tickets = await query // de gefilterde tickets uit de db
        .OrderByDescending(t =>
            t.Priority == nameof(TicketPriority.Critical) ? 3 :
            t.Priority == nameof(TicketPriority.High) ? 2 :
            t.Priority == nameof(TicketPriority.Medium) ? 1 : 0)
        .ThenByDescending(t => t.Severity)
        .ThenBy(t => t.CreatedAt)
        .ThenBy(t => t.Id)
        .Select(ToDto)
        .ToListAsync();// voert de query uit en zet het resultaat in een lijst.

        // SLA-stand en volgende statussen kan SQL niet uitrekenen: dat doen we hier in C#.
        var now = DateTime.UtcNow;
        var modifiable = await _customerScope.GetModifiableCustomerIdsAsync(User);
        var canDownload = Permissions.IsSuperuser(User) || User.HasClaim(Permissions.ClaimType, Permissions.Evidence.Download);
        tickets.ForEach(ticket =>
        {
            Complete(ticket, now);
            var canModifyCustomer = modifiable == null || modifiable.Contains(ticket.CustomerId);
            ticket.CanModify = canModifyCustomer && TicketTiers.CanModify(User, ticket.Tier);
            ticket.CanDownloadEvidence = canModifyCustomer && canDownload;
        });

        return Ok(tickets);// returnt de lijst met tickets in een ok response. dankzijn ActionResult<list..
    }
    [HttpGet("{id:int}")]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async  Task<ActionResult<TicketDto>> GetTicket(int id){
        var ticket = await _context.Tickets
            .Where(t => t.Id == id) // where zoekt naar de ticket waar id gelijk is aan id
            .Select(ToDto) // select zet de ticket om naar ticket dto
            .FirstOrDefaultAsync(); // geef het eerste resultaat of null als er geen ticket bestaat

        // Bestaat niet, of hoort bij een klant waar je geen toegang toe hebt: allebei 404.
        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return NotFound();
        }
    await SetCapabilitiesAsync(ticket);
    return Ok(Complete(ticket, DateTime.UtcNow));
    }

    // GET api/tickets/customers
    // De klanten waarvoor deze gebruiker een ticket mag aanmaken, voor de keuzelijst in het formulier.
    // Alleen id en naam: daarom is het recht customer.read hier niet nodig.
    [HttpGet("customers")]
    [Authorize(Policy = Permissions.Tickets.Create)]
    public async Task<ActionResult<List<RequestableCustomerDto>>> GetCustomersForNewTicket()
    {
        // null = alle klanten (Superuser).
        var modifiable = await _customerScope.GetModifiableCustomerIdsAsync(User);

        var customers = await _context.Customers
            .Where(c => modifiable == null || modifiable.Contains(c.Id))
            .OrderBy(c => c.Name)
            .Select(c => new RequestableCustomerDto { Id = c.Id, Name = c.Name })
            .ToListAsync();

        return Ok(customers);
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Tickets.Create)]
   public async Task<ActionResult<TicketDto>> CreateTicket(CreateTicketDto dto)
    {
        
        var customerExists = await _context.Customers
            .AnyAsync(c => c.Id == dto.CustomerId);// anyasync geeft true als er minstens 1 een klant met dit id is.

        if (!customerExists)
        {
            return NotFound("Customer does not exist.");
        }

        // Je mag alleen tickets aanmaken voor klanten waar je toegang toe hebt.
        if (!await _customerScope.CanAccessAsync(User, dto.CustomerId))
        {
            return NotFound("Customer does not exist.");
        }

        if (!await _customerScope.CanModifyAsync(User, dto.CustomerId))
        {
            return Forbid();
        }

        // Prioriteit: één van de vier uit de standaard-SLA. Leeg = de ernst als startwaarde.
        TicketPriority priority;
        if (string.IsNullOrWhiteSpace(dto.Priority))
        {
            priority = TicketPriorities.FromSeverity(dto.Severity);
        }
        else if (!TicketPriorities.TryParse(dto.Priority, out priority))
        {
            return BadRequest("Priority must be Low, Medium, High or Critical.");
        }

        var tier = TicketTiers.ForPriority(priority);

        // Is er een gebruiker meegegeven? Dan moet die echt bestaan.
        // HasValue = true als AssignedUserId niet null is.
        if (dto.AssignedUserId.HasValue)
        {
            // Mag deze medewerker een ticket van deze tier behandelen?
            // .Value haalt de echte Guid uit de Guid? (die mag null zijn).
            if (!await _customerScope.TicketAssignees(dto.CustomerId, tier).AnyAsync(u => u.Id == dto.AssignedUserId.Value))
            {
                return BadRequest(CannotBeAssignedMessage);
            }
        }

        // new ticket model van de data uit de dto
        var ticket = new Ticket
        {
            Title = dto.Title,
            Description = dto.Description,
            Status = TicketStatuses.New,  // een nieuwe case begint als New: nog niemand is begonnen
            Severity = dto.Severity,
            Priority = priority.ToString(),
            Tier = tier,
            CreatedAt = DateTime.UtcNow,
            CustomerId = dto.CustomerId,
            AssignedUserId = dto.AssignedUserId
        };

        // Beide SLA-timers starten zodra het ticket wordt aangemaakt.
        await _slaService.StartAsync(ticket);

        _context.Tickets.Add(ticket);// add zet klaar om op te slaan nog niet..

        await _context.SaveChangesAsync();// savechangesasync slaat het echt op in de database daarna heeft ticket.id de waarde die de database heeft gekozen.

        // Na het opslaan, want dan heeft het ticket een Id voor de audit-regel.
        await AuditAsync(ticket, AuditActions.CaseCreated);
        await _context.SaveChangesAsync();

        var result = await GetDtoAsync(ticket.Id);
        // CreatedAtAction = statuscode 201 (aangemaakt) en in de header
        // staat de URL van het nieuwe ticket (verwijst naar GetTicket).
        return CreatedAtAction(nameof(GetTicket), new { id = ticket.Id }, result);
    }

    [HttpPatch("{id:int}/status")]// patch dus deel van iets wijzigen.
    [Authorize(Policy = Permissions.Tickets.Update)] // recht ticket.update
    
    public async Task<ActionResult<TicketDto>> UpdateStatus(int id, UpdateTicketStatusDto dto)
    {
        if(!TicketStatuses.All.Contains(dto.Status))
        {
            return BadRequest($"Status must be {string.Join(", ", TicketStatuses.All)}.");
        }

        // Include(Sla): de SLA-timers hebben we nodig om ze te pauzeren of te stoppen.
        var ticket = await _context.Tickets
            .Include(t => t.Sla)
            .FirstOrDefaultAsync(t => t.Id == id); // model word gebruikt geen dto

        // Bestaat niet, of hoort bij een klant waar je geen toegang toe hebt: allebei 404.
        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier))
        {
            return Forbid();
        }

        if (ticket.Status == dto.Status)
        {
            return BadRequest($"Ticket is already {dto.Status}.");
        }

        // Alleen de stappen uit de standaard-SLA mogen, bijvoorbeeld niet van Closed terug naar Open.
        if (!TicketStatuses.CanChange(ticket.Status, dto.Status))
        {
            return Conflict($"Status cannot change from {ticket.Status} to {dto.Status}.");
        }

        var reason = string.IsNullOrWhiteSpace(dto.Reason) ? null : dto.Reason.Trim();

        // Wacht op klant pauzeert de SLA: daarom moet de reden erbij.
        if (dto.Status == TicketStatuses.WaitingOnCustomer && reason == null)
        {
            return BadRequest("Enter a reason when the ticket waits on the customer.");
        }

        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!); // id ophalen van de gebruiker om later te achterhalen wie het heeft aangepast.
        var now = DateTime.UtcNow;

        _context.TicketHistories.Add(new TicketHistory
        {
            TicketId = ticket.Id,
            UserId = userId,
            Action = reason == null
                ? $"Status changed from {ticket.Status} to {dto.Status}"
                : $"Status changed from {ticket.Status} to {dto.Status}: {reason}",
            Timestamp = now
        });// dit is de geschiedenis opslag die we maken van wat er gebeurd is om het later terug te kunnen vinden wie de status heeft aangepast.

        // SLA-timers starten, pauzeren of stoppen volgens de nieuwe status.
        if (ticket.Sla != null)
        {
            SlaTimers.ApplyStatusChange(ticket.Sla, ticket.Status, dto.Status, now);
        }

        await AuditAsync(ticket, dto.Status == TicketStatuses.Closed ? AuditActions.CaseClosed : AuditActions.CaseStatusChanged,
            $"{ticket.Status} -> {dto.Status}");
        ticket.Status = dto.Status;// past de status aan, ef core ziet zelf dat het ticket is veranderd.
        ticket.ClosedAt = dto.Status == TicketStatuses.Closed ? now : null;

        await _context.SaveChangesAsync();// slaat alles ineen keer op.

        // nu geven de aangepast dto terug dus de 2e ronden van de dto waar die na de database weer na de model word terug gestuurd.
        return Ok(await GetDtoAsync(ticket.Id));
    }

    // GET api/tickets/5/assignees
    // De collega's aan wie dit ticket kan worden toegewezen, voor de keuzelijst op het casescherm.
    [HttpGet("{id:int}/assignees")]
    [Authorize(Policy = Permissions.Tickets.Assign)]
    public async Task<ActionResult<List<TicketAssigneeDto>>> GetAssignees(int id)
    {
        var ticket = await _context.Tickets.FindAsync(id);

        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier))
        {
            return Forbid();
        }

        var assignees = await _customerScope.TicketAssignees(ticket.CustomerId, ticket.Tier)
            .OrderBy(u => u.Name)
            .Select(u => new TicketAssigneeDto { Id = u.Id, Name = u.Name, Role = u.AccessRole.Key })
            .ToListAsync();

        return Ok(assignees);
    }

    [HttpPatch("{id:int}/assign")]
    [Authorize(Policy = Permissions.Tickets.Assign)] // recht ticket.assign
    public async Task<ActionResult<TicketDto>> AssignTicket(int id, AssignTicketDto dto)
    {
        var ticket = await _context.Tickets.FindAsync(id);//  zoek ticket die we gaan wijzigen.

        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))// bestaat niet of geen toegang: 404
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier))
        {
            return Forbid();
        }

        // Naam van de nieuwe eigenaar, voor de geschiedenis. null = toewijzing weghalen.
        string? assigneeName = null;

        if (dto.AssignedUserId.HasValue) 
        {
            assigneeName = await _customerScope.TicketAssignees(ticket.CustomerId, ticket.Tier)
                .Where(u => u.Id == dto.AssignedUserId.Value)
                .Select(u => u.Name)
                .FirstOrDefaultAsync();

            if (assigneeName == null)
            {
                return BadRequest(CannotBeAssignedMessage);
            }
        }
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // Tekst voor de geschiedenis: toegewezen of toewijzing weggehaald.
        // Met de naam in plaats van het Id, zodat de timeline leesbaar is.
        var action = assigneeName != null
        ? $"Assigned to {assigneeName}"//? korte if else als de eerste niet waar is de dan : -> tweede.
        : "Assignment removed";

        // schrijven van geschiedenis wie wat heeft gedaan.
        _context.TicketHistories.Add(new TicketHistory
        {
            TicketId = ticket.Id,
            UserId = userId,
            Action = action,
            Timestamp = DateTime.UtcNow
        });
        // toewijzing aanpassen 
        ticket.AssignedUserId = dto.AssignedUserId;
        await AuditAsync(ticket, assigneeName != null ? AuditActions.CaseAssigned : AuditActions.CaseAssignmentRemoved,
            assigneeName != null ? $"Assigned to {assigneeName}" : null);

        //sla de wijziging van de geschiedenisregel samen op.
        await _context.SaveChangesAsync();

         // Geef het bijgewerkte ticket terug (200).
        return Ok(await GetDtoAsync(ticket.Id));
    }

    // Omschrijving hoe je van een Ticket een TicketDto maakt.
    // Expression = EF kan dit vertalen naar SQL, met de JOINs erbij.
    // Daarom kunnen we hier ook velden uit andere tabellen gebruiken.
    // Moet er later een veld bij? Dan pas je alleen dit aan.
    private static readonly Expression<Func<Ticket, TicketDto>> ToDto = t => new TicketDto
    {
        Id = t.Id,
        Title = t.Title,
        Description = t.Description,
        Status = t.Status,
        Severity = t.Severity,
        Priority = t.Priority,
        CreatedAt = t.CreatedAt,
        CustomerId = t.CustomerId,
        AssignedUserId = t.AssignedUserId,

        // Via de navigation property naar de tabel Customers.
        CustomerName = t.Customer.Name,

        // Niet toegewezen? Dan null, anders de naam van de gebruiker.
        AssignedUserName = t.AssignedUser != null ? t.AssignedUser.Name : null,

        // De SLA-timers uit de database. Complete() rekent hier de actuele SLA-stand mee uit.
        SlaRecord = t.Sla,

        // Count = tel hoeveel alerts er in de lijst zitten.
        AlertCount = t.Alerts.Count,

        // Max = de nieuwste tijd uit de geschiedenis.
        // (DateTime?) zorgt dat het null mag zijn als er geen geschiedenis is.
        // ?? = "als links null is, gebruik dan rechts".
        LastUpdated = t.History.Max(h => (DateTime?)h.Timestamp) ?? t.CreatedAt,

        Tier = t.Tier,

        // Niet geëscaleerd? Dan null, anders de naam van wie het deed.
        EscalatedByName = t.EscalatedBy != null ? t.EscalatedBy.Name : null
    };

    // Haalt één ticket op als TicketDto, met alle velden uit de andere tabellen.
    // Dit gebruiken we na het opslaan in Create, UpdateStatus en AssignTicket.
    // Niet static, want hij heeft _context nodig.
    // PATCH api/tickets/5/escalate  (body: { "reason": "..." })
    // Escaleert een case naar het volgende niveau (tier 1 -> 2 -> 3). Een reden is verplicht (#127).
    // De case komt dan zonder eigenaar terug, zodat iemand van het hogere niveau hem oppakt.
    [HttpPatch("{id:int}/escalate")]
    [Authorize(Policy = Permissions.Tickets.Update)]
    public async Task<ActionResult<TicketDto>> EscalateTicket(int id, EscalateTicketDto dto)
    {
        var ticket = await _context.Tickets.FindAsync(id);

        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier))
        {
            return Forbid();
        }

        // Tier 3 is het hoogste niveau: hoger kan niet.
        if (ticket.Tier >= 3)
        {
            return Conflict("Ticket is already at the highest tier.");
        }

        if (TicketStatuses.IsFinished(ticket.Status))
        {
            return Conflict("A resolved or closed ticket cannot be escalated.");
        }

        // [Required] weigert al een lege reden of alleen spaties; hier halen we de spaties eromheen weg.
        var reason = dto.Reason.Trim();
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // Zelfde notatie als een statuswijziging met reden. Naam en tijdstip staan in UserId en Timestamp.
        _context.TicketHistories.Add(new TicketHistory
        {
            TicketId = ticket.Id,
            UserId = userId,
            Action = $"Escalated from tier {ticket.Tier} to tier {ticket.Tier + 1}: {reason}",
            Timestamp = DateTime.UtcNow
        });

        await AuditAsync(ticket, AuditActions.CaseEscalated, $"Tier {ticket.Tier} -> tier {ticket.Tier + 1}: {reason}");
        ticket.Tier++;                     // ++ = één omhoog
        // De status blijft gelijk: escalatie is een ander tier, geen status,
        // en volgens de standaard-SLA pauzeert escalatie de timer niet.
        ticket.EscalatedByUserId = userId;
        ticket.AssignedUserId = null;      // eigenaar weg: het hogere niveau pakt hem op

        await _context.SaveChangesAsync();

        return Ok(await GetDtoAsync(ticket.Id));
    }

    // PATCH api/tickets/5/handover  (body: { "toUserId": "...", "explanation": "...", "attentionPoints": "..." })
    // Draagt een case over aan een collega (#80). Alleen de eigenaar kan dat, met een verplichte
    // toelichting. Vastgelegd wordt wie overdraagt, aan wie en wanneer; de ontvanger wordt eigenaar,
    // dus de case staat meteen bij zijn eigen cases.
    [HttpPatch("{id:int}/handover")]
    [Authorize(Policy = Permissions.Tickets.Assign)]
    public async Task<ActionResult<TicketDto>> HandoverTicket(int id, HandoverTicketDto dto)
    {
        var ticket = await _context.Tickets.FindAsync(id);

        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier))
        {
            return Forbid();
        }

        if (TicketStatuses.IsFinished(ticket.Status))
        {
            return Conflict("A resolved or closed ticket cannot be handed over.");
        }

        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // Overdragen doe je met je eigen case. Anderen gebruiken "Assign to".
        if (ticket.AssignedUserId != userId)
        {
            return Conflict("Only the owner of this case can hand it over.");
        }

        // [Required] heeft al gecontroleerd dat er een ontvanger is.
        var toUserId = dto.ToUserId!.Value;

        if (toUserId == userId)
        {
            return BadRequest("Choose a colleague, not yourself.");
        }

        // Dezelfde regels als bij toewijzen: volledige toegang tot de klant, ticket.update en een hoog genoeg tier.
        var toUserName = await _customerScope.TicketAssignees(ticket.CustomerId, ticket.Tier)
            .Where(u => u.Id == toUserId)
            .Select(u => u.Name)
            .FirstOrDefaultAsync();

        if (toUserName == null)
        {
            return BadRequest(CannotBeAssignedMessage);
        }

        var fromUserName = await _context.Users
            .Where(u => u.Id == userId)
            .Select(u => u.Name)
            .FirstAsync();

        // [Required] weigert al een lege toelichting; lege aandachtspunten slaan we op als null.
        var explanation = dto.Explanation.Trim();
        var attentionPoints = string.IsNullOrWhiteSpace(dto.AttentionPoints) ? null : dto.AttentionPoints.Trim();
        var now = DateTime.UtcNow;

        var handover = new TicketHandover
        {
            TicketId = ticket.Id,
            FromUserId = userId,
            ToUserId = toUserId,
            Explanation = explanation,
            AttentionPoints = attentionPoints,
            HandedOverAt = now
        };

        // De tijdlijnregel noemt alleen de ontvanger; de klant ziet niet meer dan dat.
        _context.TicketHistories.Add(new TicketHistory
        {
            TicketId = ticket.Id,
            UserId = userId,
            Action = $"Handed over to {toUserName}",
            Timestamp = now,
            Handover = handover
        });

        ticket.AssignedUserId = toUserId;
        await AuditAsync(ticket, AuditActions.CaseHandedOver, $"From {fromUserName} to {toUserName}: {explanation}");

        await _context.SaveChangesAsync();

        return Ok(await GetDtoAsync(ticket.Id));
    }

    private async Task<TicketDto> GetDtoAsync(int id)
    {
        var ticket = await _context.Tickets
            .Where(t => t.Id == id)
            .Select(ToDto)
            .FirstAsync(); // First = het ticket bestaat zeker, want we hebben het net opgeslagen

        await SetCapabilitiesAsync(ticket);
        return Complete(ticket, DateTime.UtcNow);
    }

    private async Task SetCapabilitiesAsync(TicketDto ticket)
    {
        // Bewijs downloaden is lezen: daarvoor telt de tier van het ticket niet.
        var canModifyCustomer = await _customerScope.CanModifyAsync(User, ticket.CustomerId);
        ticket.CanModify = canModifyCustomer && TicketTiers.CanModify(User, ticket.Tier);
        ticket.CanDownloadEvidence = canModifyCustomer &&
            (Permissions.IsSuperuser(User) || User.HasClaim(Permissions.ClaimType, Permissions.Evidence.Download));
    }

    // Vult de velden die SQL niet kan uitrekenen: de actuele SLA-stand en de toegestane volgende statussen.
    private static TicketDto Complete(TicketDto ticket, DateTime now)
    {
        ticket.Sla = ticket.SlaRecord == null ? null : SlaTimers.Evaluate(ticket.SlaRecord, now);
        ticket.NextStatuses = TicketStatuses.NextFrom(ticket.Status);
        return ticket;
    }
    [HttpGet("{id:int}/history")]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async Task<ActionResult<List<TicketHistoryDto>>> GetTicketHistory(int id)// <list< gebruiken als we meerdere objecten willen terug zien.
    {
        // We hebben de klant van het ticket nodig om de toegang te controleren.
        var customerId = await _context.Tickets
            .Where(t => t.Id == id)
            .Select(t => (int?)t.CustomerId)   // int? = null als het ticket niet bestaat
            .FirstOrDefaultAsync();

        if (customerId == null || !await _customerScope.CanAccessAsync(User, customerId.Value))
        {
            return NotFound();
        }

        var isCustomer = User.HasClaim(Permissions.RoleClaimType, nameof(Enums.UserRole.Customer));

         var history = await _context.TicketHistories
            // Alleen de regels van dit ticket.
            .Where(h => h.TicketId == id)
            .Where(h => !isCustomer || h.Action != "Internal message posted")
            // Nieuwste bovenaan. Descending = van groot naar klein.
            .OrderByDescending(h => h.Timestamp)
            // Hier koppel je de DTO aan de data (links DTO, rechts model).
            .Select(h => new TicketHistoryDto
            {
                Id = h.Id,
                Action = h.Action,
                Timestamp = h.Timestamp,
                UserId = h.UserId,
                // Via de navigation property User naar de tabel Users.
                // EF maakt hier zelf een JOIN van.
                UserName = h.User.Name,
                // Toelichting en aandachtspunten van een overdracht zijn intern: klanten krijgen null.
                Handover = !isCustomer && h.Handover != null
                    ? new TicketHandoverNotesDto
                    {
                        ToUserName = h.Handover.ToUser.Name,
                        Explanation = h.Handover.Explanation,
                        AttentionPoints = h.Handover.AttentionPoints
                    }
                    : null
            })
            // Voer de query uit en zet het resultaat in een lijst.
            .ToListAsync();

        // 200 met de lijst als JSON.
        return Ok(history);
    }
}
