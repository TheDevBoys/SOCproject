using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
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
}
