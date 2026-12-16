using System.Security.Claims;
using SocManagement.Api.Enums;

namespace SocManagement.Api.Services;

// Schrijft regels in de audit log: wie deed wat, wanneer en vanaf welk IP-adres.
public interface IAuditService
{
    // Zet een audit-regel klaar. De controller slaat hem op met zijn eigen SaveChangesAsync,
    // zodat de actie en de audit-regel samen worden opgeslagen (of allebei niet).
    Task AddAsync(ClaimsPrincipal user, string? ipAddress, AuditCategory category,
        string action, string target, int? customerId = null);

    Task AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default);

    Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default);
}

public sealed record AuditEvent(AuditCategory Category, string Action)
{
    public AuditActor? Actor { get; init; }
    public string? TargetType { get; init; }
    public string? TargetId { get; init; }
    public string? TargetName { get; init; }
    public int? CustomerId { get; init; }
    public bool? Success { get; init; } = true;
    public string? Details { get; init; }
}

public sealed record AuditActor(Guid? Id, string Name)
{
    public static AuditActor Anonymous { get; } = new(null, "Anonymous");
    public static AuditActor System { get; } = new(null, "System");
}

public static class AuditTargets
{
    public const string User = "User";
    public const string Role = "Role";
    public const string Customer = "Customer";
    public const string Case = "Case";
    public const string Alert = "Alert";
    public const string Evidence = "Evidence";
    public const string Session = "Session";
    public const string AuditLog = "AuditLog";
    public const string Retention = "Retention";

    public static string CaseReference(int ticketId) => $"CASE-{ticketId:D4}";

    public static string AlertReference(int alertId) => $"ALR-{alertId}";
}
