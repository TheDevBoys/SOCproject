using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs.Retention;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class RetentionService : IRetentionService
{
    public const int LookAheadDays = 7;
    private const string FalsePositiveStatus = "FalsePositive";
    private const string LockResource = "SocManagement.RetentionCleanup";

    private readonly SocDbContext _context;
    private readonly IAuditService _audit;
    private readonly IOptionsMonitor<RetentionOptions> _options;
    private readonly ILogger<RetentionService> _logger;

    public RetentionService(SocDbContext context, IAuditService audit, IOptionsMonitor<RetentionOptions> options,
        ILogger<RetentionService> logger)
    {
        _context = context;
        _audit = audit;
        _options = options;
        _logger = logger;
    }

    public async Task<RetentionDryRunDto> EvaluateAsync(IReadOnlyCollection<int>? customerIds, CancellationToken cancellationToken = default)
    {
        var rules = await LoadRulesAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var horizon = now.AddDays(LookAheadDays);
        var result = new RetentionDryRunDto
        {
            CheckedAt = now,
            LookAheadDays = LookAheadDays,
            MissingPolicies = rules.MissingPolicies.ToList()
        };

        if (rules.FalsePositiveDays is int falsePositiveDays)
        {
            var alerts = Scoped(_context.Alerts.AsNoTracking(), customerIds, a => a.CustomerId)
                .Where(a => a.Status == FalsePositiveStatus && a.TicketId == null);

            var expired = await alerts.CountAsync(a => a.ClosedAt != null && a.ClosedAt <= now.AddDays(-falsePositiveDays), cancellationToken);
            var soon = await alerts.CountAsync(a => a.ClosedAt != null && a.ClosedAt > now.AddDays(-falsePositiveDays)
                && a.ClosedAt <= horizon.AddDays(-falsePositiveDays), cancellationToken);
            var unknown = await alerts.CountAsync(a => a.ClosedAt == null, cancellationToken);

            AddCategory(result, RetentionDataTypes.FalsePositiveAlerts, expired, soon, unknown, 0);
            AddToLabel(result, falsePositiveDays, soon);
        }

        if (rules.CasesEnabled)
        {
            var closed = Scoped(_context.Tickets.AsNoTracking(), customerIds, t => t.CustomerId)
                .Where(t => t.Status == TicketStatuses.Closed);

            var unknown = await closed.CountAsync(t => t.ClosedAt == null, cancellationToken);
            var known = closed.Where(t => t.ClosedAt != null);

            var counts = await (rules.CaseDaysOverridable
                    ? known.Select(t => new { Expires = t.ClosedAt!.Value.AddDays(t.Customer.RetentionDays), Short = t.Customer.RetentionDays <= 30, OnHold = t.LegalHoldSince != null })
                    : known.Select(t => new { Expires = t.ClosedAt!.Value.AddDays(rules.ClosedCaseDays!.Value), Short = rules.ClosedCaseDays!.Value <= 30, OnHold = t.LegalHoldSince != null }))
                .Where(t => t.Expires <= horizon)
                .GroupBy(t => new { Expired = t.Expires <= now, t.Short, t.OnHold })
                .Select(g => new { g.Key.Expired, g.Key.Short, g.Key.OnHold, Count = g.Count() })
                .ToListAsync(cancellationToken);

            var expired = counts.Where(c => c.Expired && !c.OnHold).Sum(c => c.Count);
            var held = counts.Where(c => c.OnHold).Sum(c => c.Count);
            var soonShort = counts.Where(c => !c.Expired && !c.OnHold && c.Short).Sum(c => c.Count);
            var soonLong = counts.Where(c => !c.Expired && !c.OnHold && !c.Short).Sum(c => c.Count);

            AddCategory(result, RetentionDataTypes.ClosedCases, expired, soonShort + soonLong, unknown, held);
            result.Label30Within7Days += soonShort;
            result.Label90Within7Days += soonLong;
        }

        if (rules.EvidenceEnabled)
        {
            var files = Scoped(_context.EvidenceFiles.AsNoTracking(), customerIds, e => e.Ticket.CustomerId)
                .Where(e => e.Ticket.Status == TicketStatuses.Closed);

            var unknown = await files.CountAsync(e => e.Ticket.ClosedAt == null, cancellationToken);
            var known = files.Where(e => e.Ticket.ClosedAt != null);

            if (rules.CasesEnabled)
            {
                known = rules.CaseDaysOverridable
                    ? known.Where(e => e.Ticket.LegalHoldSince != null || e.Ticket.ClosedAt!.Value.AddDays(e.Ticket.Customer.RetentionDays) > now)
                    : known.Where(e => e.Ticket.LegalHoldSince != null || e.Ticket.ClosedAt!.Value.AddDays(rules.ClosedCaseDays!.Value) > now);
            }

            var counts = await known
                .Select(e => new { Expires = e.Ticket.ClosedAt!.Value.AddDays(e.RetentionDays), Short = e.RetentionDays <= 30, OnHold = e.Ticket.LegalHoldSince != null })
                .Where(e => e.Expires <= horizon)
                .GroupBy(e => new { Expired = e.Expires <= now, e.Short, e.OnHold })
                .Select(g => new { g.Key.Expired, g.Key.Short, g.Key.OnHold, Count = g.Count() })
                .ToListAsync(cancellationToken);

            var expired = counts.Where(c => c.Expired && !c.OnHold).Sum(c => c.Count);
            var held = counts.Where(c => c.OnHold).Sum(c => c.Count);
            var soonShort = counts.Where(c => !c.Expired && !c.OnHold && c.Short).Sum(c => c.Count);
            var soonLong = counts.Where(c => !c.Expired && !c.OnHold && !c.Short).Sum(c => c.Count);

            AddCategory(result, RetentionDataTypes.EvidenceAttachments, expired, soonShort + soonLong, unknown, held);
            result.Label30Within7Days += soonShort;
            result.Label90Within7Days += soonLong;
        }

        return result;
    }

    public async Task<RetentionRunResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var rules = await LoadRulesAsync(cancellationToken);
        var options = _options.CurrentValue;
        int cases = 0, falsePositives = 0, linked = 0, evidence = 0;
        var lockAcquired = false;

        for (var batch = 0; batch < options.NormalizedMaxBatches; batch++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var outcome = await RunBatchAsync(rules, options.NormalizedBatchSize, cancellationToken);
            if (outcome is null)
            {
                if (!lockAcquired)
                {
                    return new RetentionRunResult(false, cases, falsePositives, linked, evidence, rules.MissingPolicies);
                }

                break;
            }

            lockAcquired = true;
            cases += outcome.Cases;
            falsePositives += outcome.FalsePositiveAlerts;
            linked += outcome.LinkedAlerts;
            evidence += outcome.EvidenceFiles;

            if (outcome.Total == 0)
            {
                break;
            }
        }

        await _audit.WriteAsync(new AuditEvent(AuditCategory.Retention, AuditActions.RetentionCleanupCompleted)
        {
            Actor = AuditActor.System,
            CustomerId = null,
            TargetType = AuditTargets.Retention,
            TargetName = "Automatic retention cleanup run",
            Success = true,
            Details = $"Deleted {cases} closed cases, {falsePositives} false-positive alerts, {linked} case alerts and {evidence} evidence files."
        }, cancellationToken);

        return new RetentionRunResult(true, cases, falsePositives, linked, evidence, rules.MissingPolicies);
    }

    private async Task<RetentionRunResult?> RunBatchAsync(RetentionRules rules, int batchSize, CancellationToken cancellationToken)
    {
        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);

            var lockResult = (await _context.Database
                .SqlQueryRaw<int>(
                    "DECLARE @result int; EXEC @result = sp_getapplock @Resource = {0}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0; SELECT @result AS [Value];",
                    LockResource)
                .ToListAsync(cancellationToken)).Single();

            if (lockResult < 0)
            {
                return null;
            }

            var now = DateTime.UtcNow;
            var perCustomer = new Dictionary<int, int[]>();

            void Count(int customerId, int index, int amount)
            {
                if (amount == 0) return;
                if (!perCustomer.TryGetValue(customerId, out var counts))
                {
                    perCustomer[customerId] = counts = new int[4];
                }
                counts[index] += amount;
            }

            var caseRows = new List<(int Id, int CustomerId)>();
            if (rules.CasesEnabled)
            {
                var eligible = _context.Tickets
                    .Where(t => t.Status == TicketStatuses.Closed && t.ClosedAt != null && t.LegalHoldSince == null);
                eligible = rules.CaseDaysOverridable
                    ? eligible.Where(t => t.ClosedAt!.Value.AddDays(t.Customer.RetentionDays) <= now)
                    : eligible.Where(t => t.ClosedAt!.Value.AddDays(rules.ClosedCaseDays!.Value) <= now);

                caseRows = (await eligible
                        .OrderBy(t => t.ClosedAt)
                        .ThenBy(t => t.Id)
                        .Select(t => new { t.Id, t.CustomerId })
                        .Take(batchSize)
                        .ToListAsync(cancellationToken))
                    .Select(t => (t.Id, t.CustomerId))
                    .ToList();
            }

            if (caseRows.Count > 0)
            {
                var ids = caseRows.Select(t => t.Id).ToList();

                var linkedPerCustomer = await _context.Alerts
                    .Where(a => a.TicketId != null && ids.Contains(a.TicketId.Value))
                    .GroupBy(a => a.CustomerId)
                    .Select(g => new { CustomerId = g.Key, Count = g.Count() })
                    .ToListAsync(cancellationToken);
                var evidencePerCustomer = await _context.EvidenceFiles
                    .Where(e => ids.Contains(e.TicketId))
                    .GroupBy(e => e.Ticket.CustomerId)
                    .Select(g => new { CustomerId = g.Key, Count = g.Count() })
                    .ToListAsync(cancellationToken);

                await _context.Observables
                    .Where(o => (o.TicketId != null && ids.Contains(o.TicketId.Value)) ||
                                (o.Alert!.TicketId != null && ids.Contains(o.Alert.TicketId.Value)))
                    .ExecuteDeleteAsync(cancellationToken);
                await _context.Alerts.Where(a => a.TicketId != null && ids.Contains(a.TicketId.Value)).ExecuteDeleteAsync(cancellationToken);
                await _context.EvidenceFiles.Where(e => ids.Contains(e.TicketId)).ExecuteDeleteAsync(cancellationToken);
                await _context.Communications.Where(c => ids.Contains(c.TicketId)).ExecuteDeleteAsync(cancellationToken);
                await _context.CaseTasks.Where(t => ids.Contains(t.TicketId)).ExecuteDeleteAsync(cancellationToken);
                await _context.TicketHistories.Where(h => ids.Contains(h.TicketId)).ExecuteDeleteAsync(cancellationToken);
                // Na de tijdlijn, want een tijdlijnregel kan naar een overdracht wijzen.
                await _context.TicketHandovers.Where(h => ids.Contains(h.TicketId)).ExecuteDeleteAsync(cancellationToken);
                await _context.Slas.Where(s => ids.Contains(s.TicketId)).ExecuteDeleteAsync(cancellationToken);
                await _context.IncidentReports.Where(r => ids.Contains(r.TicketId)).ExecuteDeleteAsync(cancellationToken);
                var deletedCases = await _context.Tickets
                    .Where(t => ids.Contains(t.Id) && t.Status == TicketStatuses.Closed && t.LegalHoldSince == null)
                    .ExecuteDeleteAsync(cancellationToken);

                if (deletedCases != ids.Count)
                {
                    throw new InvalidOperationException("Retention cleanup found cases that changed during deletion.");
                }

                foreach (var row in caseRows) Count(row.CustomerId, 0, 1);
                foreach (var row in linkedPerCustomer) Count(row.CustomerId, 2, row.Count);
                foreach (var row in evidencePerCustomer) Count(row.CustomerId, 3, row.Count);
            }

            if (rules.FalsePositiveDays is int falsePositiveDays)
            {
                var cutoff = now.AddDays(-falsePositiveDays);
                var alertRows = await _context.Alerts
                    .Where(a => a.Status == FalsePositiveStatus && a.TicketId == null && a.ClosedAt != null && a.ClosedAt <= cutoff)
                    .OrderBy(a => a.ClosedAt)
                    .ThenBy(a => a.Id)
                    .Select(a => new { a.Id, a.CustomerId })
                    .Take(batchSize)
                    .ToListAsync(cancellationToken);

                if (alertRows.Count > 0)
                {
                    var ids = alertRows.Select(a => a.Id).ToList();
                    await _context.Observables
                        .Where(o => o.AlertId != null && ids.Contains(o.AlertId.Value) && o.Alert!.Status == FalsePositiveStatus && o.Alert.TicketId == null)
                        .ExecuteDeleteAsync(cancellationToken);
                    await _context.Alerts
                        .Where(a => ids.Contains(a.Id) && a.Status == FalsePositiveStatus && a.TicketId == null)
                        .ExecuteDeleteAsync(cancellationToken);

                    foreach (var row in alertRows) Count(row.CustomerId, 1, 1);
                }
            }

            if (rules.EvidenceEnabled)
            {
                var fileRows = await _context.EvidenceFiles
                    .Where(e => e.Ticket.Status == TicketStatuses.Closed && e.Ticket.ClosedAt != null &&
                                e.Ticket.LegalHoldSince == null &&
                                e.Ticket.ClosedAt.Value.AddDays(e.RetentionDays) <= now)
                    .OrderBy(e => e.Id)
                    .Select(e => new { e.Id, e.Ticket.CustomerId })
                    .Take(batchSize)
                    .ToListAsync(cancellationToken);

                if (fileRows.Count > 0)
                {
                    var ids = fileRows.Select(e => e.Id).ToList();
                    await _context.EvidenceFiles.Where(e => ids.Contains(e.Id)).ExecuteDeleteAsync(cancellationToken);

                    foreach (var row in fileRows) Count(row.CustomerId, 3, 1);
                }
            }

            foreach (var (customerId, counts) in perCustomer)
            {
                await _audit.AddAsync(new AuditEvent(AuditCategory.Retention, AuditActions.RetentionCleanupCompleted)
                {
                    Actor = AuditActor.System,
                    TargetType = AuditTargets.Retention,
                    TargetName = "Automatic retention cleanup",
                    CustomerId = customerId,
                    Details = $"Deleted {counts[0]} closed cases, {counts[1]} false-positive alerts, {counts[2]} case alerts and {counts[3]} evidence files."
                }, cancellationToken);
            }

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new RetentionRunResult(true,
                perCustomer.Values.Sum(c => c[0]),
                perCustomer.Values.Sum(c => c[1]),
                perCustomer.Values.Sum(c => c[2]),
                perCustomer.Values.Sum(c => c[3]),
                rules.MissingPolicies);
        });
    }

    private async Task<RetentionRules> LoadRulesAsync(CancellationToken cancellationToken)
    {
        var policies = await _context.RetentionPolicies.AsNoTracking()
            .Where(p => p.DataType == RetentionDataTypes.FalsePositiveAlerts ||
                        p.DataType == RetentionDataTypes.PromotedAlerts ||
                        p.DataType == RetentionDataTypes.ClosedCases ||
                        p.DataType == RetentionDataTypes.EvidenceAttachments)
            .ToDictionaryAsync(p => p.DataType, cancellationToken);

        var missing = new List<string>();

        int? falsePositiveDays = null;
        if (policies.TryGetValue(RetentionDataTypes.FalsePositiveAlerts, out var falsePositive) &&
            falsePositive.WhenExpired == ExpiryAction.Delete && falsePositive.RetentionPeriodInDays is > 0)
        {
            falsePositiveDays = falsePositive.RetentionPeriodInDays;
        }
        else
        {
            missing.Add(RetentionDataTypes.FalsePositiveAlerts);
        }

        var alertsFollowCase = policies.TryGetValue(RetentionDataTypes.PromotedAlerts, out var promoted) &&
                               promoted.WhenExpired == ExpiryAction.DeleteWithCase;
        if (!alertsFollowCase)
        {
            missing.Add(RetentionDataTypes.PromotedAlerts);
        }

        int? caseDays = null;
        var caseOverridable = false;
        if (policies.TryGetValue(RetentionDataTypes.ClosedCases, out var closedCases) &&
            closedCases.WhenExpired == ExpiryAction.Delete && closedCases.RetentionPeriodInDays is > 0)
        {
            caseDays = closedCases.RetentionPeriodInDays;
            caseOverridable = closedCases.CanOverride;
        }
        else
        {
            missing.Add(RetentionDataTypes.ClosedCases);
        }

        var evidenceEnabled = policies.TryGetValue(RetentionDataTypes.EvidenceAttachments, out var evidencePolicy) &&
                              evidencePolicy.WhenExpired == ExpiryAction.Delete;
        if (!evidenceEnabled)
        {
            missing.Add(RetentionDataTypes.EvidenceAttachments);
        }

        if (missing.Count > 0)
        {
            _logger.LogInformation("Retention rules skipped for data types without a usable policy: {DataTypes}", string.Join(", ", missing));
        }

        return new RetentionRules(falsePositiveDays, caseDays is not null && alertsFollowCase, caseDays, caseOverridable,
            evidenceEnabled, missing);
    }

    private static IQueryable<T> Scoped<T>(IQueryable<T> query, IReadOnlyCollection<int>? customerIds,
        System.Linq.Expressions.Expression<Func<T, int>> customerId)
    {
        if (customerIds == null)
        {
            return query;
        }

        var ids = customerIds.ToList();
        var parameter = customerId.Parameters[0];
        var contains = System.Linq.Expressions.Expression.Call(
            typeof(Enumerable), nameof(Enumerable.Contains), [typeof(int)],
            System.Linq.Expressions.Expression.Constant(ids), customerId.Body);
        return query.Where(System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(contains, parameter));
    }

    private static void AddCategory(RetentionDryRunDto result, string dataType, int expired, int soon, int unknown, int held)
    {
        result.Categories.Add(new RetentionCategoryCountDto
        {
            DataType = dataType,
            ExpiredNow = expired,
            ExpiringSoon = soon,
            UnknownClosureDate = unknown,
            SkippedLegalHold = held
        });
        result.ExpiredNow += expired;
        result.UnknownClosureDate += unknown;
        result.SkippedLegalHold += held;
    }

    private static void AddToLabel(RetentionDryRunDto result, int days, int count)
    {
        if (days <= 30)
        {
            result.Label30Within7Days += count;
        }
        else
        {
            result.Label90Within7Days += count;
        }
    }

    private sealed record RetentionRules(int? FalsePositiveDays, bool CasesEnabled, int? ClosedCaseDays,
        bool CaseDaysOverridable, bool EvidenceEnabled, IReadOnlyList<string> MissingPolicies);
}
