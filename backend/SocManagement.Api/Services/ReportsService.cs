using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.DTOs.Reports;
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
            Sla = await GetSlaStatisticsAsync(customerIds, customerNames, from, to, generatedAt, cancellationToken)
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

    private async Task<SlaStatisticsDto> GetSlaStatisticsAsync(
        List<int>? customerIds,
        Dictionary<int, string> customerNames,
        DateTime from,
        DateTime to,
        DateTime now,
        CancellationToken cancellationToken)
    {
        IQueryable<Ticket> tickets = _context.Tickets
            .AsNoTracking()
            .Where(t => t.CreatedAt >= from && t.CreatedAt < to);

        if (customerIds != null)
        {
            tickets = tickets.Where(t => customerIds.Contains(t.CustomerId));
        }

        var casesInPeriod = await tickets.CountAsync(cancellationToken);
        var records = await tickets
            .Where(t => t.Sla != null)
            .Select(t => new { t.CustomerId, Sla = t.Sla! })
            .ToListAsync(cancellationToken);

        var outcomes = records
            .Select(r => (r.CustomerId, Outcome: Evaluate(SlaTimers.Evaluate(r.Sla, now))))
            .ToList();

        var result = new SlaStatisticsDto
        {
            Available = true,
            CasesInPeriod = casesInPeriod,
            CasesWithoutSla = casesInPeriod - records.Count
        };

        if (casesInPeriod == 0)
        {
            result.UnavailableReason = "No cases were created in the selected period.";
        }
        else if (records.Count == 0)
        {
            result.Available = false;
            result.UnavailableReason = "None of the cases in the selected period have SLA timers.";
            return result;
        }

        var all = outcomes.Select(o => o.Outcome).ToList();
        var responseMeasured = all.Where(o => o.ResponseMet.HasValue).ToList();
        var resolutionMeasured = all.Where(o => o.ResolutionMet.HasValue).ToList();
        var measured = all.Where(o => o.OverallMet.HasValue).ToList();

        result.Measured = measured.Count;
        result.Pending = all.Count - measured.Count;
        result.ResponseMeasured = responseMeasured.Count;
        result.ResolutionMeasured = resolutionMeasured.Count;
        result.ResponseCompliancePercentage = Percentage(responseMeasured.Count(o => o.ResponseMet == true), responseMeasured.Count);
        result.ResolutionCompliancePercentage = Percentage(resolutionMeasured.Count(o => o.ResolutionMet == true), resolutionMeasured.Count);
        result.CompliancePercentage = Percentage(measured.Count(o => o.OverallMet == true), measured.Count);
        result.MetWithinTarget = measured.Count(o => o.OverallMet == true);
        result.Breached = measured.Count(o => o.OverallMet == false);
        result.ActiveBreaches = all.Count(o => o.OverallMet == false && !o.Completed);
        result.CompletedBreaches = all.Count(o => o.OverallMet == false && o.Completed);
        result.AverageFirstResponseMinutes = Average(all.Select(o => o.ResponseMinutes));
        result.AverageResolutionMinutes = Average(all.Select(o => o.ResolutionMinutes));

        result.PerCustomer = outcomes
            .GroupBy(o => o.CustomerId)
            .Where(g => customerNames.ContainsKey(g.Key))
            .Select(g =>
            {
                var customerMeasured = g.Where(o => o.Outcome.OverallMet.HasValue).ToList();
                var met = customerMeasured.Count(o => o.Outcome.OverallMet == true);
                return new SlaCustomerStatisticsDto
                {
                    CustomerId = g.Key,
                    CustomerName = customerNames[g.Key],
                    Cases = g.Count(),
                    Measured = customerMeasured.Count,
                    MetWithinTarget = met,
                    Breached = customerMeasured.Count - met,
                    CompliancePercentage = Percentage(met, customerMeasured.Count),
                    AverageResolutionMinutes = Average(g.Select(o => o.Outcome.ResolutionMinutes))
                };
            })
            .OrderBy(c => c.CompliancePercentage ?? double.MaxValue)
            .ThenBy(c => c.CustomerName)
            .ToList();

        return result;
    }

    private static SlaOutcome Evaluate(TicketSlaDto sla)
    {
        var responseMet = TimerOutcome(sla.Response);
        var resolutionMet = TimerOutcome(sla.Resolution);

        bool? overall = responseMet == false || resolutionMet == false
            ? false
            : responseMet == true && resolutionMet == true ? true : null;

        var activeBreach = (sla.Response.StoppedAt == null && sla.Response.Status == SlaStatus.Breached) ||
                           (sla.Resolution.StoppedAt == null && sla.Resolution.Status == SlaStatus.Breached);

        return new SlaOutcome(
            responseMet,
            resolutionMet,
            overall,
            activeBreach,
            sla.Response.StoppedAt != null && sla.Resolution.StoppedAt != null,
            sla.Response.StoppedAt != null ? sla.Response.ElapsedMinutes : null,
            sla.Resolution.StoppedAt != null ? sla.Resolution.ElapsedMinutes : null);
    }

    private static bool? TimerOutcome(SlaTimerDto timer) => timer.Status switch
    {
        SlaStatus.Met when timer.StoppedAt != null => true,
        SlaStatus.Breached => false,
        _ => null
    };

    private static double? Average(IEnumerable<double?> values)
    {
        var list = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return list.Count == 0 ? null : Math.Round(list.Average(), 1);
    }

    private sealed record SlaOutcome(bool? ResponseMet, bool? ResolutionMet, bool? OverallMet, bool ActiveBreach, bool Completed,
        double? ResponseMinutes, double? ResolutionMinutes);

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
