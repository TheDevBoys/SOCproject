using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class AuditService : IAuditService
{
    public const int ActionMaxLength = 100;
    public const int ActorNameMaxLength = 100;
    public const int TargetTypeMaxLength = 50;
    public const int TargetIdMaxLength = 64;
    public const int TargetNameMaxLength = 200;
    public const int IpAddressMaxLength = 45;
    public const int DetailsMaxLength = 1000;

    private readonly SocDbContext _context;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IServiceScopeFactory _scopeFactory;

    public AuditService(SocDbContext context, IHttpContextAccessor httpContextAccessor, IServiceScopeFactory scopeFactory)
    {
        _context = context;
        _httpContextAccessor = httpContextAccessor;
        _scopeFactory = scopeFactory;
    }

    public Task AddAsync(ClaimsPrincipal user, string? ipAddress, AuditCategory category,
        string action, string target, int? customerId = null) =>
        AddAsync(new AuditEvent(category, action)
        {
            TargetName = target,
            CustomerId = customerId
        });

    public async Task AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        _context.AuditLogs.Add(await BuildAsync(_context, auditEvent, cancellationToken));
    }

    public async Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SocDbContext>();
        context.AuditLogs.Add(await BuildAsync(context, auditEvent, cancellationToken));
        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task<AuditLog> BuildAsync(SocDbContext context, AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        var httpContext = _httpContextAccessor.HttpContext;
        var actor = auditEvent.Actor ?? await ResolveActorAsync(context, httpContext?.User, cancellationToken);

        return new AuditLog
        {
            OccurredAt = DateTime.UtcNow,
            ActorId = actor.Id,
            ActorName = Truncate(actor.Name, ActorNameMaxLength) ?? string.Empty,
            Category = auditEvent.Category,
            Action = Truncate(auditEvent.Action, ActionMaxLength) ?? string.Empty,
            TargetType = Truncate(auditEvent.TargetType, TargetTypeMaxLength),
            TargetId = Truncate(auditEvent.TargetId, TargetIdMaxLength),
            TargetName = Truncate(auditEvent.TargetName, TargetNameMaxLength),
            CustomerId = auditEvent.CustomerId,
            IpAddress = Truncate(httpContext?.Connection.RemoteIpAddress?.ToString(), IpAddressMaxLength),
            Success = auditEvent.Success,
            Details = Truncate(Sanitize(auditEvent.Details), DetailsMaxLength)
        };
    }

    private static async Task<AuditActor> ResolveActorAsync(SocDbContext context, ClaimsPrincipal? principal,
        CancellationToken cancellationToken)
    {
        if (principal?.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return principal is null ? AuditActor.System : AuditActor.Anonymous;
        }

        var name = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Name)
            .FirstOrDefaultAsync(cancellationToken);

        return new AuditActor(userId, name ?? "Unknown user");
    }

    private static string? Sanitize(string? value) =>
        value is null ? null : new string(value.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
