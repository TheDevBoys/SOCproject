using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class ReportsService : IReportsService
{
    private const string FalsePositiveStatus = "FalsePositive";
    private const string PromotedStatus = "Promoted";
    private const string LinkedStatus = "Linked";
    private const string ClosedStatus = "Closed";
    private const string EscalatedToTier2Action = "Escalated from tier 1 to tier 2";
    private const string EscalatedToTier3Action = "Escalated from tier 2 to tier 3";
    private static readonly int[] Tiers = [1, 2, 3];

    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;

    public ReportsService(SocDbContext context, ICustomerScope customerScope)
    {
        _context = context;
        _customerScope = customerScope;
    }

    public async Task<ReportsDto?> GetReportAsync(ClaimsPrincipal user, ReportFilterDto filter, CancellationToken cancellationToken = default)
    {
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(user);

        IQueryable<Customer> customerQuery = _context.Customers.AsNoTracking();

        if (allowed != null)
        {
            customerQuery = customerQuery.Where(c => allowed.Contains(c.Id));
        }

        var customers = await customerQuery
            .OrderBy(c => c.Name)
            .Select(c => new ReportCustomerDto { Id = c.Id, Name = c.Name })
            .ToListAsync(cancellationToken);

        if (filter.CustomerId.HasValue && customers.All(c => c.Id != filter.CustomerId.Value))
        {
            return null;
        }

        var customerIds = filter.CustomerId.HasValue
            ? new List<int> { filter.CustomerId.Value }
            : allowed;

        var generatedAt = DateTime.UtcNow;
        var to = generatedAt.Date.AddDays(1);
        var from = to.AddDays(-filter.Period);
        var customerNames = customers.ToDictionary(c => c.Id, c => c.Name);

        return new ReportsDto
        {
            Period = filter.Period,
            From = from,
            To = to,
            GeneratedAt = generatedAt,
            CustomerId = filter.CustomerId,
            Customers = customers,
            Alerts = await GetAlertStatisticsAsync(customerIds, customerNames, from, to, cancellationToken),
            Cases = await GetCaseStatisticsAsync(customerIds, customerNames, from, to, cancellationToken),
            Sla = GetSlaStatistics()
        };
    }

    private async Task<AlertStatisticsDto> GetAlertStatisticsAsync(
        List<int>? customerIds,
        Dictionary<int, string> customerNames,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
    {
        IQueryable<Alert> alerts = _context.Alerts
            .AsNoTracking()
            .Where(a => a.Timestamp >= from && a.Timestamp < to);

        if (customerIds != null)
        {
            alerts = alerts.Where(a => customerIds.Contains(a.CustomerId));
        }

        var summary = await alerts
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                FalsePositives = g.Count(a => a.Status == FalsePositiveStatus),
                Promoted = g.Count(a => a.Status == PromotedStatus),
                Linked = g.Count(a => a.Status == LinkedStatus)
            })
            .SingleOrDefaultAsync(cancellationToken);

        var perDay = await alerts
            .GroupBy(a => a.Timestamp.Date)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var perCustomer = await alerts
            .GroupBy(a => a.CustomerId)
            .Select(g => new { CustomerId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var perSeverity = await alerts
            .GroupBy(a => a.Severity)
            .Select(g => new { Severity = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var perSource = await alerts
            .GroupBy(a => a.Source)
            .Select(g => new AlertSourceCountDto { Source = g.Key, Count = g.Count() })
            .OrderByDescending(s => s.Count)
            .ThenBy(s => s.Source)
            .ToListAsync(cancellationToken);

        var total = summary?.Total ?? 0;
        var falsePositives = summary?.FalsePositives ?? 0;
        var countsPerDay = perDay.ToDictionary(d => DateOnly.FromDateTime(d.Date), d => d.Count);

        return new AlertStatisticsDto
        {
            Total = total,
            PerDay = EachDay(from, to)
                .Select(date => new ReportDailyCountDto { Date = date, Count = countsPerDay.GetValueOrDefault(date) })
                .ToList(),
            PerCustomer = ToCustomerCounts(perCustomer.Select(c => (c.CustomerId, c.Count)), customerNames),
            PerSeverity = ToSeverityCounts(perSeverity.Select(s => (s.Severity, s.Count))),
            PerSource = perSource,
            CurrentFalsePositives = falsePositives,
            CurrentFalsePositivePercentage = Percentage(falsePositives, total),
            CurrentPromotedToCase = summary?.Promoted ?? 0,
            CurrentLinkedToExistingCase = summary?.Linked ?? 0
        };
    }

    private async Task<CaseStatisticsDto> GetCaseStatisticsAsync(
        List<int>? customerIds,
        Dictionary<int, string> customerNames,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
    {
        IQueryable<Ticket> tickets = _context.Tickets
            .AsNoTracking()
            .Where(t => t.CreatedAt >= from && t.CreatedAt < to);

        IQueryable<TicketHistory> history = _context.TicketHistories
            .AsNoTracking()
            .Where(h => h.Timestamp >= from && h.Timestamp < to);

        if (customerIds != null)
        {
            tickets = tickets.Where(t => customerIds.Contains(t.CustomerId));
            history = history.Where(h => customerIds.Contains(h.Ticket.CustomerId));
        }

        var summary = await tickets
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Closed = g.Count(t => t.Status == ClosedStatus)
            })
            .SingleOrDefaultAsync(cancellationToken);

        var perCustomer = await tickets
            .GroupBy(t => t.CustomerId)
            .Select(g => new { CustomerId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var perSeverity = await tickets
            .GroupBy(t => t.Severity)
            .Select(g => new { Severity = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var perTier = await tickets
            .GroupBy(t => t.Tier)
            .Select(g => new { Tier = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var escalations = await history
            .Where(h => h.Action == EscalatedToTier2Action || h.Action == EscalatedToTier3Action)
            .GroupBy(h => h.Action)
            .Select(g => new { Action = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var total = summary?.Total ?? 0;
        var closed = summary?.Closed ?? 0;
        var countsPerTier = perTier.ToDictionary(t => t.Tier, t => t.Count);

        return new CaseStatisticsDto
        {
            Created = total,
            CurrentlyOpen = total - closed,
            CurrentlyClosed = closed,
            PerCustomer = ToCustomerCounts(perCustomer.Select(c => (c.CustomerId, c.Count)), customerNames),
            PerSeverity = ToSeverityCounts(perSeverity.Select(s => (s.Severity, s.Count))),
            PerTier = Tiers.Union(countsPerTier.Keys)
                .Order()
                .Select(tier => new CaseTierCountDto { Tier = tier, Count = countsPerTier.GetValueOrDefault(tier) })
                .ToList(),
            EscalationsToTier2 = escalations.FirstOrDefault(e => e.Action == EscalatedToTier2Action)?.Count ?? 0,
            EscalationsToTier3 = escalations.FirstOrDefault(e => e.Action == EscalatedToTier3Action)?.Count ?? 0
        };
    }

    private static SlaStatisticsDto GetSlaStatistics() => new()
    {
        Available = false,
        UnavailableReason = "SLA tracking does not yet record response and resolution times, so SLA statistics cannot be calculated."
    };

    private static IEnumerable<DateOnly> EachDay(DateTime from, DateTime to)
    {
        for (var day = from; day < to; day = day.AddDays(1))
        {
            yield return DateOnly.FromDateTime(day);
        }
    }

    private static List<ReportCustomerCountDto> ToCustomerCounts(
        IEnumerable<(int CustomerId, int Count)> counts,
        Dictionary<int, string> customerNames) =>
        counts
            .Where(c => customerNames.ContainsKey(c.CustomerId))
            .Select(c => new ReportCustomerCountDto
            {
                CustomerId = c.CustomerId,
                CustomerName = customerNames[c.CustomerId],
                Count = c.Count
            })
            .OrderByDescending(c => c.Count)
            .ThenBy(c => c.CustomerName)
            .ToList();

    private static List<ReportSeverityCountDto> ToSeverityCounts(IEnumerable<(Severity Severity, int Count)> counts)
    {
        var countsPerSeverity = counts.ToDictionary(s => s.Severity, s => s.Count);

        return Enum.GetValues<Severity>()
            .Reverse()
            .Select(severity => new ReportSeverityCountDto { Severity = severity, Count = countsPerSeverity.GetValueOrDefault(severity) })
            .ToList();
    }

    private static double? Percentage(int part, int total) =>
        total == 0 ? null : Math.Round(part * 100.0 / total, 1);
}
