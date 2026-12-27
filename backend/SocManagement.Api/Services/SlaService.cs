using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class SlaService : ISlaService
{
    private readonly SocDbContext _context;

    public SlaService(SocDbContext context)
    {
        _context = context;
    }

    public async Task<CustomerSlaSettings> GetSettingsAsync(int customerId)
    {
        var settings = await _context.CustomerSlaSettings
            .Include(s => s.Targets)
            .FirstOrDefaultAsync(s => s.CustomerId == customerId);

        return settings ?? SlaDefaults.For(customerId);
    }

    public async Task StartAsync(Ticket ticket)
    {
        var settings = await GetSettingsAsync(ticket.CustomerId);
        var priority = TicketPriorities.ForTicket(ticket.Priority, ticket.Severity);

        ticket.Sla = SlaTimers.Start(ticket.CreatedAt, priority, settings);
    }

    public async Task EvaluateAsync(IReadOnlyCollection<AlertDto> alerts)
    {
        var customerIds = alerts.Select(a => a.CustomerId).Distinct().ToList();
        var settings = await _context.CustomerSlaSettings
            .AsNoTracking()
            .Include(s => s.Targets)
            .Where(s => customerIds.Contains(s.CustomerId))
            .ToDictionaryAsync(s => s.CustomerId);
        var now = DateTime.UtcNow;

        foreach (var alert in alerts)
        {
            var isOpen = alert.Status is "New" or "In triage";
            if (!isOpen && alert.ClosedAt == null)
            {
                continue;
            }

            alert.Sla = SlaTimers.EvaluateAlert(alert.Timestamp, isOpen ? null : alert.ClosedAt, alert.Severity,
                settings.GetValueOrDefault(alert.CustomerId) ?? SlaDefaults.For(alert.CustomerId), now);
        }
    }
}
