using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

// Cijfers voor het dashboard (de SOC-rapporten staan in ReportsController). Alles is gefilterd op de klanten
// waar de gebruiker toegang toe heeft (klantscheiding).
[ApiController]
[Authorize]
[Route("api/stats")]
public class StatsController : ControllerBase
{
    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;

    public StatsController(SocDbContext context, ICustomerScope customerScope)
    {
        _context = context;
        _customerScope = customerScope;
    }

    // GET api/stats/alerts
    // Open alerts, alerts per uur (laatste 24 uur) en open alerts per bron.
    [HttpGet("alerts")]
    [Authorize(Policy = Permissions.Alerts.Read)]
    public async Task<ActionResult<AlertStatsDto>> GetAlertStats()
    {
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);
        IQueryable<Alert> alerts = _context.Alerts;
        if (allowed != null)
        {
            alerts = alerts.Where(a => allowed.Contains(a.CustomerId));
        }

        var now = DateTime.UtcNow;
        var dayAgo = now.AddHours(-24);
        var hourAgo = now.AddHours(-1);

        var open = alerts.Where(a => a.Status == "New" || a.Status == "In triage");

        // Per uur tellen in de database: DateDiffHour = hoeveel uur geleden.
        var perHourAgo = await alerts
            .Where(a => a.Timestamp > dayAgo && a.Timestamp <= now)
            .GroupBy(a => EF.Functions.DateDiffHour(a.Timestamp, now))
            .Select(g => new { HoursAgo = g.Key, Count = g.Count() })
            .ToListAsync();

        // Plek 0 = 23 uur geleden, plek 23 = het huidige uur.
        var perHour = new int[24];
        foreach (var row in perHourAgo.Where(r => r.HoursAgo >= 0 && r.HoursAgo < 24))
        {
            perHour[23 - row.HoursAgo] += row.Count;
        }

        var bySource = await open
            .GroupBy(a => a.Source)
            .Select(g => new SourceCountDto { Source = g.Key, Count = g.Count() })
            .OrderByDescending(s => s.Count)
            .ToListAsync();

        return Ok(new AlertStatsDto
        {
            OpenCount = await open.CountAsync(),
            ReceivedLastHour = await alerts.CountAsync(a => a.Timestamp > hourAgo && a.Timestamp <= now),
            PerHour = perHour.ToList(),
            OpenBySource = bySource
        });
    }
}
