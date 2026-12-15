using System.Linq.Expressions;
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
// Aanvragen mag elke SOC-medewerker (zie CanRequestAccess). Bekijken en beslissen hoort bij het
// beheren van klanttoegang, dus daar geldt per endpoint hetzelfde recht als UserCustomersController.
[ApiController]
[Authorize(AuthenticationSchemes = AuthSchemes.Session)]
[Route("api/access-requests")]
public class AccessRequestsController : ControllerBase
{
    // Zoveel eigen aanvragen tonen we maximaal.
    private const int MaxOwnRequests = 20;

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
    [Authorize(Policy = Permissions.Roles.Manage)]
    public async Task<ActionResult<List<AccessRequestDto>>> GetOpenRequests()
    {
        var requests = await _context.AccessRequests
            .Where(r => r.Status == AccessRequestStatus.Pending)
            .OrderBy(r => r.RequestedAt)
            .Select(ToDto)
            .ToListAsync();

        return Ok(requests);
    }

    // GET api/access-requests/mine
    // De laatste aanvragen van de ingelogde medewerker zelf, nieuwste eerst.
    [HttpGet("mine")]
    public async Task<ActionResult<List<AccessRequestDto>>> GetMyRequests()
    {
        if (!CanRequestAccess())
        {
            return Forbid();
        }

        var userId = CurrentUserId();
        var requests = await _context.AccessRequests
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.RequestedAt)
            .ThenByDescending(r => r.Id)
            .Take(MaxOwnRequests)
            .Select(ToDto)
            .ToListAsync();

        return Ok(requests);
    }

    // GET api/access-requests/my-customers
    // De klanten waar deze medewerker nu toegang toe heeft, met niveau en einddatum.
    // Alleen over jezelf, dus hiervoor is customer.read niet nodig.
    [HttpGet("my-customers")]
    public async Task<ActionResult<List<MyCustomerAccessDto>>> GetMyCustomers()
    {
        if (!CanRequestAccess())
        {
            return Forbid();
        }

        var userId = CurrentUserId();
        var now = DateTime.UtcNow;
        var customers = await _context.TenantAccesses
            .Where(t => t.UserId == userId && (t.ExpiresAt == null || t.ExpiresAt > now))
            .OrderBy(t => t.Customer.Name)
            .Select(t => new MyCustomerAccessDto
            {
                CustomerId = t.CustomerId,
                CustomerName = t.Customer.Name,
                AccessLevel = t.AccessLevel,
                ExpiresAt = t.ExpiresAt
            })
            .ToListAsync();

        return Ok(customers);
    }

    // GET api/access-requests/customers
    // De klanten die deze medewerker kan aanvragen, met alleen id en bedrijfsnaam.
    [HttpGet("customers")]
    public async Task<ActionResult<List<RequestableCustomerDto>>> GetRequestableCustomers()
    {
        if (!CanRequestAccess())
        {
            return Forbid();
        }

        var userId = CurrentUserId();
        var now = DateTime.UtcNow;
        var customers = await _context.Customers
            .Where(c => c.Status != CustomerStatus.Inactive)
            .Where(c => !_context.TenantAccesses.Any(t => t.UserId == userId && t.CustomerId == c.Id &&
                (t.ExpiresAt == null || t.ExpiresAt > now)))
            .Where(c => !_context.AccessRequests.Any(r => r.UserId == userId && r.CustomerId == c.Id &&
                r.Status == AccessRequestStatus.Pending))
            .OrderBy(c => c.Name)
            .Select(c => new RequestableCustomerDto { Id = c.Id, Name = c.Name })
            .ToListAsync();

        return Ok(customers);
    }

    // POST api/access-requests
    // Een medewerker vraagt voor zichzelf tijdelijk toegang tot een klant.
    [HttpPost]
    public async Task<ActionResult<AccessRequestDto>> CreateRequest(CreateAccessRequestDto dto)
    {
        if (!CanRequestAccess())
        {
            return Forbid();
        }

        var customer = await _context.Customers
            .Where(c => c.Id == dto.CustomerId && c.Status != CustomerStatus.Inactive)
            .Select(c => new { c.Id, c.Name })
            .FirstOrDefaultAsync();

        if (customer == null)
        {
            return NotFound(new { message = "This customer is not available. Choose another customer." });
        }

        var userId = CurrentUserId();
        var now = DateTime.UtcNow;

        // Wie al toegang heeft, kan niets aanvragen: goedkeuren zou de bestaande toegang overschrijven.
        if (await _context.TenantAccesses.AnyAsync(t => t.UserId == userId && t.CustomerId == customer.Id &&
                (t.ExpiresAt == null || t.ExpiresAt > now)))
        {
            return Conflict(new { message = "You already have access to this customer." });
        }

        if (await _context.AccessRequests.AnyAsync(r => r.UserId == userId && r.CustomerId == customer.Id &&
                r.Status == AccessRequestStatus.Pending))
        {
            return Conflict(new { message = "You already have an open request for this customer." });
        }

        var request = new AccessRequest
        {
            UserId = userId,
            CustomerId = customer.Id,
            Reason = dto.Reason.Trim(),
            DurationInHours = dto.DurationInHours,
            Status = AccessRequestStatus.Pending,
            RequestedAt = now
        };
        _context.AccessRequests.Add(request);

        var userName = await _context.Users.Where(u => u.Id == userId).Select(u => u.Name).FirstAsync();
        await _audit.AddAsync(new AuditEvent(AuditCategory.CustomerAccess, AuditActions.AccessRequestSubmitted)
        {
            TargetType = AuditTargets.User,
            TargetId = userId.ToString(),
            TargetName = $"{customer.Name} / {userName}",
            CustomerId = customer.Id,
            Details = $"Duration {dto.DurationInHours} hours"
        });
        await _context.SaveChangesAsync();

        var result = await _context.AccessRequests
            .Where(r => r.Id == request.Id)
            .Select(ToDto)
            .FirstAsync();

        return StatusCode(StatusCodes.Status201Created, result);
    }

    // POST api/access-requests/5/approve
    // Goedkeuren geeft de medewerker toegang tot de klant. Met een duur in uren verloopt die vanzelf.
    [HttpPost("{id:int}/approve")]
    [Authorize(Policy = Permissions.Roles.Manage)]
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
    [Authorize(Policy = Permissions.Roles.Manage)]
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

    // Klantgebruikers mogen nooit zien welke andere klanten er zijn.
    // Superusers hebben al toegang tot alle klanten en hoeven niets aan te vragen.
    private bool CanRequestAccess() =>
        !Permissions.IsSuperuser(User) &&
        !User.HasClaim(Permissions.RoleClaimType, nameof(UserRole.Customer));

    private static readonly Expression<Func<AccessRequest, AccessRequestDto>> ToDto = r => new AccessRequestDto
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
        RequestedAt = r.RequestedAt,
        DecidedAt = r.DecidedAt
    };

    private Guid CurrentUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
