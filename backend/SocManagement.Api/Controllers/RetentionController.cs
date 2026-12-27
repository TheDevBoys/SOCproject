using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using Microsoft.Extensions.Options;
using SocManagement.Api.DTOs.Retention;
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
    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;
    private readonly IAuditService _audit;
    private readonly IRetentionService _retention;
    private readonly IOptionsMonitor<RetentionOptions> _options;

    public RetentionController(SocDbContext context, ICustomerScope customerScope, IAuditService audit,
        IRetentionService retention, IOptionsMonitor<RetentionOptions> options)
    {
        _context = context;
        _customerScope = customerScope;
        _audit = audit;
        _retention = retention;
        _options = options;
    }

    // GET api/retention/policies
    // Het standaardbeleid per soort data.
    [HttpGet("policies")]
    [Authorize(Policy = Permissions.Retention.Read)]
    public async Task<ActionResult<List<RetentionPolicyDto>>> GetPolicies()
    {
        var policies = await _context.RetentionPolicies
            .AsNoTracking()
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
    public async Task<ActionResult<RetentionDryRunDto>> DryRun(CancellationToken cancellationToken)
    {
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);

        return Ok(await _retention.EvaluateAsync(allowed, cancellationToken));
    }

    [HttpGet("status")]
    [Authorize(Policy = Permissions.Retention.Read)]
    public async Task<ActionResult<RetentionStatusDto>> GetStatus(CancellationToken cancellationToken)
    {
        var options = _options.CurrentValue;

        var runs = _context.AuditLogs.AsNoTracking()
            .Where(a => a.CustomerId == null && a.Category == AuditCategory.Retention &&
                        (a.Action == AuditActions.RetentionCleanupCompleted || a.Action == AuditActions.RetentionCleanupFailed));

        var last = await runs
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Select(a => new { a.OccurredAt, a.Details, a.Success })
            .FirstOrDefaultAsync(cancellationToken);

        return Ok(new RetentionStatusDto
        {
            AutomaticCleanupEnabled = options.AutomaticCleanupEnabled,
            IntervalMinutes = options.NormalizedIntervalMinutes,
            BatchSize = options.NormalizedBatchSize,
            LastCleanupAt = last?.OccurredAt,
            LastCleanupDetails = Permissions.IsSuperuser(User) ? last?.Details : null,
            LastCleanupSucceeded = last?.Success
        });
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

        var modifiable = await _customerScope.GetModifiableCustomerIdsAsync(User);
        var canModifyAll = modifiable == null;
        var modifiableIds = modifiable ?? [];

        var holds = await query
            .OrderByDescending(t => t.LegalHoldSince)
            .Select(t => new LegalHoldDto
            {
                TicketId = t.Id,
                Title = t.Title,
                CustomerName = t.Customer.Name,
                Reason = t.LegalHoldReason ?? string.Empty,
                Since = t.LegalHoldSince!.Value,
                CanModify = canModifyAll || modifiableIds.Contains(t.CustomerId)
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

        if (!await _customerScope.CanModifyAsync(User, ticket.CustomerId))
        {
            return Forbid();
        }

        var reason = dto.Reason.Trim();
        if (reason == string.Empty)
        {
            return BadRequest("Enter a reason for the legal hold.");
        }

        ticket.LegalHoldReason = reason;
        ticket.LegalHoldSince ??= DateTime.UtcNow;

        await _audit.AddAsync(new AuditEvent(AuditCategory.Retention, AuditActions.LegalHoldSet)
        {
            TargetType = AuditTargets.Case,
            TargetId = ticket.Id.ToString(),
            TargetName = AuditTargets.CaseReference(ticket.Id),
            CustomerId = ticket.CustomerId
        });
        await _context.SaveChangesAsync();

        return Ok(new LegalHoldDto
        {
            TicketId = ticket.Id,
            Title = ticket.Title,
            CustomerName = ticket.Customer.Name,
            Reason = reason,
            Since = ticket.LegalHoldSince.Value,
            CanModify = true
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

        if (!await _customerScope.CanModifyAsync(User, ticket.CustomerId))
        {
            return Forbid();
        }

        ticket.LegalHoldReason = null;
        ticket.LegalHoldSince = null;

        await _audit.AddAsync(new AuditEvent(AuditCategory.Retention, AuditActions.LegalHoldLifted)
        {
            TargetType = AuditTargets.Case,
            TargetId = ticket.Id.ToString(),
            TargetName = AuditTargets.CaseReference(ticket.Id),
            CustomerId = ticket.CustomerId
        });
        await _context.SaveChangesAsync();

        // 204: gelukt, er is niets om terug te geven.
        return NoContent();
    }
}
