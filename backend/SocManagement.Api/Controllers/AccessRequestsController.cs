using System.Security.Claims;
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

// Toegangsaanvragen: een medewerker vraagt tijdelijk toegang tot een klant, een Superuser beslist.
// Beslissen hoort bij het beheren van klanttoegang, dus hetzelfde recht als UserCustomersController.
[ApiController]
[Authorize(Policy = Permissions.Roles.Manage)]
[Route("api/access-requests")]
public class AccessRequestsController : ControllerBase
{
    private readonly SocDbContext _context;
    private readonly IAuditService _audit;

    public AccessRequestsController(SocDbContext context, IAuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    // GET api/access-requests
    // De open aanvragen, oudste eerst: die wacht het langst.
    [HttpGet]
    public async Task<ActionResult<List<AccessRequestDto>>> GetOpenRequests()
    {
        var requests = await _context.AccessRequests
            .Where(r => r.Status == AccessRequestStatus.Pending)
            .OrderBy(r => r.RequestedAt)
            .Select(r => new AccessRequestDto
            {
                Id = r.Id,
                UserId = r.UserId,
                UserName = r.User.Name,
                UserRole = r.User.AccessRole.Key,
                CustomerId = r.CustomerId,
                CustomerName = r.Customer.Name,
                Reason = r.Reason,
                DurationInHours = r.DurationInHours,
                DurationNote = r.DurationNote,
                Status = r.Status,
                RequestedAt = r.RequestedAt
            })
            .ToListAsync();

        return Ok(requests);
    }

    // POST api/access-requests/5/approve
    // Goedkeuren geeft de medewerker toegang tot de klant. Met een duur in uren verloopt die vanzelf.
    [HttpPost("{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ApproveAccessRequestDto? dto = null)
    {
        var accessLevel = dto?.AccessLevel ?? AccessLevel.ReadOnly;
        if (accessLevel is not (AccessLevel.ReadOnly or AccessLevel.FullAccess))
        {
            return BadRequest(new { message = "Access level must be ReadOnly or FullAccess." });
        }
        var request = await _context.AccessRequests
            .Include(r => r.User)
            .Include(r => r.Customer)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (request == null)
        {
            return NotFound();
        }

        if (request.Status != AccessRequestStatus.Pending)
        {
            return Conflict("This request has already been decided.");
        }

        var now = DateTime.UtcNow;
        var expiresAt = request.DurationInHours is int hours ? now.AddHours(hours) : (DateTime?)null;

        // Heeft de medewerker al toegang, dan verlengen we die niet stilletjes korter:
        // een bestaande permanente toegang blijft permanent.
        var access = await _context.TenantAccesses
            .FirstOrDefaultAsync(t => t.UserId == request.UserId && t.CustomerId == request.CustomerId);

        if (access == null)
        {
            _context.TenantAccesses.Add(new TenantAccess
            {
                UserId = request.UserId,
                CustomerId = request.CustomerId,
                GrantedAt = now,
                AccessLevel = accessLevel,
                ExpiresAt = expiresAt,
                GrantedById = CurrentUserId()
            });
        }
        else if (access.ExpiresAt != null && (expiresAt == null || expiresAt > access.ExpiresAt))
        {
            access.ExpiresAt = expiresAt;
        }

        if (access != null)
        {
            access.AccessLevel = accessLevel;
            access.GrantedAt = now;
            access.GrantedById = CurrentUserId();
        }

        Decide(request, AccessRequestStatus.Approved, now);

        await _audit.AddAsync(new AuditEvent(AuditCategory.CustomerAccess, AuditActions.AccessRequestApproved)
        {
            TargetType = AuditTargets.User,
            TargetId = request.UserId.ToString(),
            TargetName = $"{request.Customer.Name} / {request.User.Name}",
            CustomerId = request.CustomerId,
            Details = $"Access level {accessLevel}"
        });
        await _context.SaveChangesAsync();

        return NoContent();
    }

    // POST api/access-requests/5/reject
    [HttpPost("{id:int}/reject")]
    public async Task<IActionResult> Reject(int id)
    {
        var request = await _context.AccessRequests
            .Include(r => r.User)
            .Include(r => r.Customer)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (request == null)
        {
            return NotFound();
        }

        if (request.Status != AccessRequestStatus.Pending)
        {
            return Conflict("This request has already been decided.");
        }

        Decide(request, AccessRequestStatus.Rejected, DateTime.UtcNow);

        await _audit.AddAsync(new AuditEvent(AuditCategory.CustomerAccess, AuditActions.AccessRequestRejected)
        {
            TargetType = AuditTargets.User,
            TargetId = request.UserId.ToString(),
            TargetName = $"{request.Customer.Name} / {request.User.Name}",
            CustomerId = request.CustomerId
        });
        await _context.SaveChangesAsync();

        return NoContent();
    }

    private void Decide(AccessRequest request, AccessRequestStatus status, DateTime at)
    {
        request.Status = status;
        request.DecidedAt = at;
        request.DecidedById = CurrentUserId();
    }

    private Guid CurrentUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
