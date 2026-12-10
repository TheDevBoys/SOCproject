using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

// Cijfers voor het dashboard en de SOC-rapporten. Alles is gefilterd op de klanten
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

    // GET api/stats/report?days=30&customerId=1
    // De cijfers van de SOC-rapportpagina over de laatste {days} dagen.
    [HttpGet("report")]
    [Authorize(Policy = Permissions.Reports.Read)]
    public async Task<ActionResult<ReportDto>> GetReport([FromQuery] int days = 30, [FromQuery] int? customerId = null)
    {
        days = Math.Clamp(days, 1, 365);
        var now = DateTime.UtcNow;
        // De periode begint om middernacht (UTC), zodat elke dag een hele dag is.
        var from = now.Date.AddDays(-(days - 1));

        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);

        // Eén klant gekozen? Dan alleen die, maar alleen als de gebruiker erbij mag.
        if (customerId.HasValue)
        {
            if (!await _customerScope.CanAccessAsync(User, customerId.Value))
            {
                return NotFound();
            }
            allowed = new List<int> { customerId.Value };
        }

        IQueryable<Alert> alerts = _context.Alerts.Where(a => a.Timestamp >= from);
        IQueryable<Ticket> tickets = _context.Tickets;
        IQueryable<TicketHistory> history = _context.TicketHistories.Where(h => h.Timestamp >= from);
        if (allowed != null)
        {
            alerts = alerts.Where(a => allowed.Contains(a.CustomerId));
            tickets = tickets.Where(t => allowed.Contains(t.CustomerId));
            history = history.Where(h => allowed.Contains(h.Ticket.CustomerId));
        }

        var report = new ReportDto
        {
            Days = days,
            From = from,
            CustomerCount = allowed?.Count ?? await _context.Customers.CountAsync(),
            AlertsReceived = await alerts.CountAsync(),
            AlertsFalsePositive = await alerts.CountAsync(a => a.Status == "FalsePositive"),
            CasesCreated = await tickets.CountAsync(t => t.CreatedAt >= from),
            EscalatedToTier2 = await history.CountAsync(h => h.Action == "Escalated from tier 1 to tier 2"),
            EscalatedToTier3 = await history.CountAsync(h => h.Action == "Escalated from tier 2 to tier 3")
        };

        // Alerts per dag. DateDiffDay = hoeveel dagen na de eerste dag van de periode.
        var perDay = await alerts
            .GroupBy(a => EF.Functions.DateDiffDay(from, a.Timestamp))
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToListAsync();
        var alertsPerDay = new int[days];
        foreach (var row in perDay.Where(r => r.Day >= 0 && r.Day < days))
        {
            alertsPerDay[row.Day] += row.Count;
        }
        report.AlertsPerDay = alertsPerDay.ToList();

        // SLA-cijfers rekenen we in C# uit met dezelfde regels als de cases-pagina (SlaTimers).
        // Alleen tickets die in de periode zijn aangemaakt of afgehandeld.
        var slaTickets = await tickets
            .Where(t => t.Sla != null && (t.CreatedAt >= from || t.Sla.ResolutionStoppedAt >= from))
            .Select(t => new { t.CustomerId, CustomerName = t.Customer.Name, t.Severity, Sla = t.Sla! })
            .ToListAsync();

        var evaluated = slaTickets
            .Select(t => new { t.CustomerId, t.CustomerName, t.Severity, Sla = SlaTimers.Evaluate(t.Sla, now) })
            .ToList();

        var responded = evaluated
            .Where(t => t.Sla.Response.StoppedAt >= from)
            .ToList();
        if (responded.Count > 0)
        {
            report.AvgFirstResponseMinutes = Math.Round(responded.Average(t => (double)t.Sla.Response.ElapsedMinutes), 1);
        }

        var resolved = evaluated
            .Where(t => t.Sla.Resolution.StoppedAt >= from)
            .ToList();
        report.CasesResolved = resolved.Count;
        report.ResolvedWithinSla = resolved.Count(t => t.Sla.Resolution.ElapsedMinutes <= t.Sla.Resolution.TargetMinutes);
        if (resolved.Count > 0)
        {
            report.SlaCompliancePercent = Math.Round(100.0 * report.ResolvedWithinSla / resolved.Count, 1);
        }

        var critical = resolved.Where(t => t.Severity == Severity.Critical).ToList();
        if (critical.Count > 0)
        {
            report.AvgCriticalResolutionMinutes = Math.Round(critical.Average(t => (double)t.Sla.Resolution.ElapsedMinutes), 1);
        }

        report.PerCustomer = resolved
            .GroupBy(t => new { t.CustomerId, t.CustomerName })
            .Select(g =>
            {
                var within = g.Count(t => t.Sla.Resolution.ElapsedMinutes <= t.Sla.Resolution.TargetMinutes);
                return new CustomerSlaRowDto
                {
                    CustomerId = g.Key.CustomerId,
                    CustomerName = g.Key.CustomerName,
                    CasesResolved = g.Count(),
                    WithinSla = within,
                    CompliancePercent = Math.Round(100.0 * within / g.Count(), 1),
                    AvgResolutionMinutes = Math.Round(g.Average(t => (double)t.Sla.Resolution.ElapsedMinutes), 1)
                };
            })
            .OrderBy(r => r.CompliancePercent)
            .ThenBy(r => r.CustomerName)
            .ToList();

        return Ok(report);
    }
}
