using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class AuditService : IAuditService
{
    private readonly SocDbContext _context;

    public AuditService(SocDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(ClaimsPrincipal user, string? ipAddress, AuditCategory category,
        string action, string target, int? customerId = null)
    {
        var userId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // De naam bewaren we als tekst: de regel moet leesbaar blijven als de gebruiker later weg is.
        var userName = await _context.Users
            .Where(u => u.Id == userId)
            .Select(u => u.Name)
            .FirstOrDefaultAsync() ?? "Unknown user";

        _context.AuditLogs.Add(new AuditLog
        {
            OccurredAt = DateTime.UtcNow,
            UserId = userId,
            UserName = userName,
            Category = category,
            // Kappen op de maximale lengtes uit SocDbContext, zodat opslaan nooit faalt.
            Action = Truncate(action, 100),
            Target = Truncate(target, 200),
            CustomerId = customerId,
            IpAddress = Truncate(ipAddress ?? "unknown", 45)
        });
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
