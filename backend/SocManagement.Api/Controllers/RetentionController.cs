using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

// Bewaarbeleid: hoe lang data blijft, wat er binnenkort verloopt en welke cases onder legal hold staan.
[ApiController]
[Authorize]
[Route("api/retention")]
public class RetentionController : ControllerBase
{
    // De verwijderronde kijkt een week vooruit.
    private const int LookAheadDays = 7;

    // Valse meldingen worden standaard 30 dagen bewaard (zie het beleid "Alerts, false positive").
    private const int FalsePositiveDays = 30;

    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;
    private readonly IAuditService _audit;

    public RetentionController(SocDbContext context, ICustomerScope customerScope, IAuditService audit)
    {
        _context = context;
        _customerScope = customerScope;
        _audit = audit;
    }

    // GET api/retention/policies
    // Het standaardbeleid per soort data.
    [HttpGet("policies")]
    [Authorize(Policy = Permissions.Retention.Read)]
    public async Task<ActionResult<List<RetentionPolicyDto>>> GetPolicies()
    {
        var policies = await _context.RetentionPolicies
            .OrderBy(p => p.Id)
            .Select(p => new RetentionPolicyDto
            {
                Id = p.Id,
                DataType = p.DataType,
                RetentionPeriodInDays = p.RetentionPeriodInDays,
                RetentionNote = p.RetentionNote,
                CountedFrom = p.CountedFrom,
                CanOverride = p.CanOverride,
                WhenExpired = p.WhenExpired
            })
            .ToListAsync();

        return Ok(policies);
    }

    // GET api/retention/dry-run
    // Telt wat de verwijderronde zou weghalen, zonder iets te verwijderen.
    // Alleen de klanten waar de gebruiker toegang toe heeft.
    [HttpGet("dry-run")]
    [Authorize(Policy = Permissions.Retention.Read)]
    public async Task<ActionResult<RetentionDryRunDto>> DryRun()
    {
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);
        var now = DateTime.UtcNow;
        var horizon = now.AddDays(LookAheadDays);

        // Valse meldingen: 30 dagen na de melding. De datums zijn vaste waarden, dus dit kan in SQL.
        var alerts = _context.Alerts.Where(a => a.Status == "FalsePositive");
        if (allowed != null)
        {
            alerts = alerts.Where(a => allowed.Contains(a.CustomerId));
        }
        var alertsExpired = await alerts.CountAsync(a => a.Timestamp <= now.AddDays(-FalsePositiveDays));
        var alertsSoon = await alerts.CountAsync(a => a.Timestamp > now.AddDays(-FalsePositiveDays)
            && a.Timestamp <= horizon.AddDays(-FalsePositiveDays));

        // Gesloten cases: de termijn van de klant, geteld vanaf het sluiten (de laatste regel in de geschiedenis).
        var tickets = _context.Tickets.Where(t => t.Status == TicketStatuses.Closed);
        if (allowed != null)
        {
            tickets = tickets.Where(t => allowed.Contains(t.CustomerId));
        }
        var closedCases = await tickets
            .Select(t => new
            {
                ClosedAt = t.History.Max(h => (DateTime?)h.Timestamp) ?? t.CreatedAt,
                t.Customer.RetentionDays,
                OnHold = t.LegalHoldSince != null
            })
            .ToListAsync();

        // Bewijsbestanden: het label per bestand, geteld vanaf het uploaden.
        var files = _context.EvidenceFiles.AsQueryable();
        if (allowed != null)
        {
            files = files.Where(e => allowed.Contains(e.Ticket.CustomerId));
        }
        var evidence = await files
            .Select(e => new { e.UploadedAt, e.RetentionDays, OnHold = e.Ticket.LegalHoldSince != null })
            .ToListAsync();

        var result = new RetentionDryRunDto
        {
            CheckedAt = now,
            ExpiredNow = alertsExpired,
            Label30Within7Days = alertsSoon
        };

        // Records in het geheugen tellen: (verloopdatum, label, legal hold).
        var records = closedCases
            .Select(c => (ExpiresAt: c.ClosedAt.AddDays(c.RetentionDays), Label: c.RetentionDays, c.OnHold))
            .Concat(evidence.Select(e => (ExpiresAt: e.UploadedAt.AddDays(e.RetentionDays), Label: e.RetentionDays, e.OnHold)));

        foreach (var record in records)
        {
            if (record.ExpiresAt > horizon)
            {
                continue;
            }

            if (record.OnHold)
            {
                result.SkippedLegalHold++;
            }
            else if (record.ExpiresAt <= now)
            {
                result.ExpiredNow++;
            }
            else if (record.Label <= 30)
            {
                result.Label30Within7Days++;
            }
            else
            {
                result.Label90Within7Days++;
            }
        }

        return Ok(result);
    }

    // GET api/retention/legal-holds
    [HttpGet("legal-holds")]
    [Authorize(Policy = Permissions.Retention.Read)]
    public async Task<ActionResult<List<LegalHoldDto>>> GetLegalHolds()
    {
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);

        var query = _context.Tickets.Where(t => t.LegalHoldSince != null);
        if (allowed != null)
        {
            query = query.Where(t => allowed.Contains(t.CustomerId));
        }

        var holds = await query
            .OrderByDescending(t => t.LegalHoldSince)
            .Select(t => new LegalHoldDto
            {
                TicketId = t.Id,
                Title = t.Title,
                CustomerName = t.Customer.Name,
                Reason = t.LegalHoldReason ?? string.Empty,
                Since = t.LegalHoldSince!.Value
            })
            .ToListAsync();

        return Ok(holds);
    }

    // POST api/retention/legal-holds
    // Zet een legal hold op een case. Staat er al een, dan wordt de reden bijgewerkt.
    [HttpPost("legal-holds")]
    [Authorize(Policy = Permissions.Retention.Manage)]
    public async Task<ActionResult<LegalHoldDto>> SetLegalHold(SetLegalHoldDto dto)
    {
        var ticket = await _context.Tickets
            .Include(t => t.Customer)
            .FirstOrDefaultAsync(t => t.Id == dto.TicketId);

        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return NotFound("Case does not exist.");
        }

        var reason = dto.Reason.Trim();
        if (reason == string.Empty)
        {
            return BadRequest("Enter a reason for the legal hold.");
        }

        ticket.LegalHoldReason = reason;
        ticket.LegalHoldSince ??= DateTime.UtcNow;

        await _audit.AddAsync(User, HttpContext.Connection.RemoteIpAddress?.ToString(), AuditCategory.Case,
            "Legal hold set", $"CASE-{ticket.Id:D4}", ticket.CustomerId);
        await _context.SaveChangesAsync();

        return Ok(new LegalHoldDto
        {
            TicketId = ticket.Id,
            Title = ticket.Title,
            CustomerName = ticket.Customer.Name,
            Reason = reason,
            Since = ticket.LegalHoldSince.Value
        });
    }

    // DELETE api/retention/legal-holds/5
    // Heft de legal hold op: daarna geldt de gewone bewaartermijn weer.
    [HttpDelete("legal-holds/{ticketId:int}")]
    [Authorize(Policy = Permissions.Retention.Manage)]
    public async Task<IActionResult> LiftLegalHold(int ticketId)
    {
        var ticket = await _context.Tickets.FindAsync(ticketId);

        if (ticket == null || ticket.LegalHoldSince == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return NotFound();
        }

        ticket.LegalHoldReason = null;
        ticket.LegalHoldSince = null;

        await _audit.AddAsync(User, HttpContext.Connection.RemoteIpAddress?.ToString(), AuditCategory.Case,
            "Legal hold lifted", $"CASE-{ticket.Id:D4}", ticket.CustomerId);
        await _context.SaveChangesAsync();

        // 204: gelukt, er is niets om terug te geven.
        return NoContent();
    }
}
