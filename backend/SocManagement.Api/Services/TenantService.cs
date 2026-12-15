using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class TenantService : ITenantService
{
    private readonly SocDbContext _context;
    private readonly IAuditService _audit;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public TenantService(SocDbContext context, IAuditService audit, IHttpContextAccessor httpContextAccessor)
    {
        _context = context;
        _audit = audit;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task<List<int>> GetAllowedCustomerIdsAsync(Guid userId)
    {
        var now = DateTime.UtcNow;

        // Verlopen toegang telt niet mee (ExpiresAt null = permanent).
        return await _context.TenantAccesses
            .AsNoTracking()
            .Where(ta => ta.UserId == userId && (ta.AccessLevel == AccessLevel.ReadOnly || ta.AccessLevel == AccessLevel.FullAccess))
            .Where(ta => ta.ExpiresAt == null || ta.ExpiresAt > now)
            .Select(ta => ta.CustomerId)
            .ToListAsync();
    }

        // Klanten waartoe een gebruiker toegang heeft; null als de gebruiker niet bestaat.
    public async Task<List<CustomerDto>?> GetCustomersForUserAsync(Guid userId)
    {
        if (!await _context.Users.AnyAsync(u => u.Id == userId))
        {
            return null;
        }

        return await _context.TenantAccesses
            .AsNoTracking()
            .Where(ta => ta.UserId == userId && (ta.AccessLevel == AccessLevel.ReadOnly || ta.AccessLevel == AccessLevel.FullAccess))
            .Where(ta => ta.ExpiresAt == null || ta.ExpiresAt > DateTime.UtcNow)
            .OrderBy(ta => ta.Customer.Name)
            .Select(ta => new CustomerDto
            {
                Id = ta.Customer.Id,
                Name = ta.Customer.Name,
                Sector = ta.Customer.Sector,
                DataIsolation = ta.Customer.DataIsolation,
                RetentionDays = ta.Customer.RetentionDays,
                DataResidency = ta.Customer.DataResidency,
                ContactName = ta.Customer.ContactName,
                ContactEmail = ta.Customer.ContactEmail,
                Status = ta.Customer.Status,
                AccessLevel = ta.AccessLevel,
                ExpiresAt = ta.ExpiresAt,
                GrantedByName = ta.GrantedBy != null ? ta.GrantedBy.Name : null
            })
            .ToListAsync();
    }

    public async Task<TenantAccessResult> GrantAsync(Guid userId, int customerId, AccessLevel accessLevel = AccessLevel.ReadOnly)
    {
        var user = await _context.Users
            .AsNoTracking()
            .Include(u => u.AccessRole)
            .FirstOrDefaultAsync(u => u.Id == userId);

        if (user == null)
        {
            return TenantAccessResult.UserNotFound;
        }

        // RRM: alleen medewerkers krijgen KlantToegang.
        if (user.AccessRole.Key == nameof(UserRole.Customer))
        {
            return TenantAccessResult.NotAnEmployee;
        }

        var customerName = await _context.Customers
            .Where(c => c.Id == customerId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync();

        if (customerName == null)
        {
            return TenantAccessResult.CustomerNotFound;
        }

        if (accessLevel is not (AccessLevel.ReadOnly or AccessLevel.FullAccess))
        {
            throw new ArgumentOutOfRangeException(nameof(accessLevel));
        }

        var access = await _context.TenantAccesses
            .FirstOrDefaultAsync(ta => ta.UserId == userId && ta.CustomerId == customerId);
        var previousLevel = access?.AccessLevel;
        if (access == null)
        {
            access = new TenantAccess { UserId = userId, CustomerId = customerId };
            _context.TenantAccesses.Add(access);
        }
        else if (access.ExpiresAt <= DateTime.UtcNow)
        {
            access.ExpiresAt = null;
        }
        access.AccessLevel = accessLevel;
        access.GrantedAt = DateTime.UtcNow;
        access.GrantedById = Guid.TryParse(_httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)
            ? actorId : null;

        await _audit.AddAsync(new AuditEvent(AuditCategory.CustomerAccess, AuditActions.CustomerAccessGranted)
        {
            TargetType = AuditTargets.User,
            TargetId = userId.ToString(),
            TargetName = $"{customerName} / {user.Name}",
            CustomerId = customerId,
            Details = previousLevel.HasValue ? $"Access level {previousLevel} -> {accessLevel}" : $"Access level {accessLevel}"
        });

        await _context.SaveChangesAsync();

        return TenantAccessResult.Granted;
    }

    public async Task<bool> RevokeAsync(Guid userId, int customerId)
    {
        var access = await _context.TenantAccesses
            .Include(t => t.User)
            .Include(t => t.Customer)
            .FirstOrDefaultAsync(t => t.UserId == userId && t.CustomerId == customerId);

        if (access == null)
        {
            return false;
        }

        _context.TenantAccesses.Remove(access);
        await _audit.AddAsync(new AuditEvent(AuditCategory.CustomerAccess, AuditActions.CustomerAccessRevoked)
        {
            TargetType = AuditTargets.User,
            TargetId = userId.ToString(),
            TargetName = $"{access.Customer.Name} / {access.User.Name}",
            CustomerId = customerId
        });
        await _context.SaveChangesAsync();

        return true;
    }
}