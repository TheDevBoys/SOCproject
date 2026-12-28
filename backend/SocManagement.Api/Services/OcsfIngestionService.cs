using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs.Alerts;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class OcsfIngestionService : IOcsfIngestionService
{
    public const int MaxEventsPerRequest = 500;
    public const long MaxRequestBytes = 2 * 1024 * 1024;
    public const int MaxObservablesPerAlert = 50;
    public const int DetectionFindingClassUid = 2004;
    public static readonly string[] SupportedVersions = ["1.1.0", "1.2.0", "1.3.0", "1.4.0", "1.5.0"];

    private static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MaxEventAge = TimeSpan.FromDays(365);

    private readonly SocDbContext _context;
    private readonly IAuditService _audit;

    public OcsfIngestionService(SocDbContext context, IAuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    public async Task<OcsfIngestionResultDto> IngestAsync(int customerId, JsonElement payload, CancellationToken cancellationToken = default)
    {
        var result = new OcsfIngestionResultDto();
        var events = payload.ValueKind switch
        {
            JsonValueKind.Array => payload.EnumerateArray().ToList(),
            JsonValueKind.Object => [payload],
            _ => null
        };

        if (events == null || events.Count == 0)
        {
            result.Rejected.Add(new OcsfRejectionDto { Index = 0, Error = "The body must be one OCSF event object or an array of events." });
            return result;
        }

        if (events.Count > MaxEventsPerRequest)
        {
            result.Rejected.Add(new OcsfRejectionDto { Index = 0, Error = $"A request may contain at most {MaxEventsPerRequest} events." });
            return result;
        }

        var customerName = await _context.Customers.Where(c => c.Id == customerId).Select(c => c.Name).SingleAsync(cancellationToken);
        var skipped = 0;
        var now = DateTime.UtcNow;
        var candidates = new List<(int Index, Alert Alert)>();

        for (var index = 0; index < events.Count; index++)
        {
            if (BelongsToOtherCustomer(events[index], customerName))
            {
                skipped++;
                result.Rejected.Add(new OcsfRejectionDto { Index = index, Error = "metadata.tenant_uid does not match the selected customer." });
                continue;
            }

            var (alert, error) = Map(events[index], customerId, now);
            if (alert == null)
            {
                result.Rejected.Add(new OcsfRejectionDto { Index = index, Error = error! });
            }
            else
            {
                candidates.Add((index, alert));
            }
        }

        var externalIds = candidates.Select(c => c.Alert.ExternalId!).Distinct().ToList();
        var existing = externalIds.Count == 0
            ? new HashSet<string>()
            : (await _context.Alerts.AsNoTracking()
                .Where(a => a.CustomerId == customerId && a.ExternalId != null && externalIds.Contains(a.ExternalId))
                .Select(a => a.ExternalId!)
                .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);

        var accepted = new List<Alert>();
        foreach (var (_, alert) in candidates)
        {
            if (!existing.Add(alert.ExternalId!))
            {
                result.Duplicates++;
                continue;
            }

            accepted.Add(alert);
        }

        if (accepted.Count == 0 && skipped == 0)
        {
            return result;
        }

        _context.Alerts.AddRange(accepted);
        await _audit.AddAsync(new AuditEvent(AuditCategory.Alert, AuditActions.AlertsIngested)
        {
            TargetType = AuditTargets.Alert,
            TargetName = "OCSF Detection Finding",
            CustomerId = customerId,
            Success = accepted.Count > 0,
            Details = $"{accepted.Count} accepted, {result.Duplicates} duplicates, {result.Rejected.Count} rejected, {skipped} of another or unknown customer"
        }, cancellationToken);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            _context.ChangeTracker.Clear();
            throw new OcsfConflictException();
        }

        result.Accepted = accepted.Count;
        result.AlertIds = accepted.Select(a => a.Id).ToList();
        return result;
    }

    private static bool BelongsToOtherCustomer(JsonElement item, string customerName) =>
        item.ValueKind == JsonValueKind.Object &&
        item.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object &&
        metadata.TryGetProperty("tenant_uid", out var tenant) && tenant.ValueKind != JsonValueKind.Null &&
        !string.Equals(GetString(metadata, "tenant_uid")?.Trim(), customerName.Trim(), StringComparison.OrdinalIgnoreCase);

    private static (Alert? Alert, string? Error) Map(JsonElement item, int customerId, DateTime now)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return (null, "Each event must be a JSON object.");
        }

        if (!TryGetInt(item, "class_uid", out var classUid) || classUid != DetectionFindingClassUid)
        {
            return (null, $"Only OCSF Detection Finding events (class_uid {DetectionFindingClassUid}) are supported.");
        }

        if (!item.TryGetProperty("metadata", out var metadata) || metadata.ValueKind != JsonValueKind.Object)
        {
            return (null, "metadata is required.");
        }

        var version = GetString(metadata, "version");
        if (version == null || !SupportedVersions.Contains(version))
        {
            return (null, $"metadata.version must be one of {string.Join(", ", SupportedVersions)}.");
        }

        var product = metadata.TryGetProperty("product", out var productElement) && productElement.ValueKind == JsonValueKind.Object
            ? GetString(productElement, "name")
            : null;
        if (string.IsNullOrWhiteSpace(product))
        {
            return (null, "metadata.product.name is required.");
        }

        if (!item.TryGetProperty("finding_info", out var finding) || finding.ValueKind != JsonValueKind.Object)
        {
            return (null, "finding_info is required.");
        }

        var uid = GetString(finding, "uid");
        var title = GetString(finding, "title");
        if (string.IsNullOrWhiteSpace(uid) || uid.Length > 256)
        {
            return (null, "finding_info.uid is required and may contain at most 256 characters.");
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return (null, "finding_info.title is required.");
        }

        if (!TryGetInt(item, "severity_id", out var severityId) || MapSeverity(severityId) is not Severity severity)
        {
            return (null, "severity_id must be 1 (Informational) to 6 (Fatal).");
        }

        if (!TryGetLong(item, "time", out var epochMilliseconds))
        {
            return (null, "time (epoch milliseconds) is required.");
        }

        DateTime timestamp;
        try
        {
            timestamp = DateTimeOffset.FromUnixTimeMilliseconds(epochMilliseconds).UtcDateTime;
        }
        catch (ArgumentOutOfRangeException)
        {
            return (null, "time is outside the supported range.");
        }

        if (timestamp > now + MaxClockSkew || timestamp < now - MaxEventAge)
        {
            return (null, "time must not be in the future or more than one year in the past.");
        }

        var score = TryGetInt(item, "risk_score", out var riskScore) && riskScore is >= 0 and <= 100
            ? riskScore
            : DefaultScore(severity);

        var device = item.TryGetProperty("device", out var deviceElement) && deviceElement.ValueKind == JsonValueKind.Object
            ? deviceElement
            : (JsonElement?)null;
        var sourceDetail = device is { } d
            ? GetString(d, "hostname") ?? GetString(d, "name") ?? GetString(d, "ip") ?? string.Empty
            : string.Empty;

        return (new Alert
        {
            Title = Limit(title.Trim(), 300),
            Description = GetString(finding, "desc") is { } description ? Limit(description.Trim(), 2000) : null,
            Source = Limit(product.Trim(), 100),
            SourceDetail = Limit(sourceDetail.Trim(), 200),
            Severity = severity,
            Score = score,
            Status = "New",
            Timestamp = timestamp,
            CustomerId = customerId,
            ExternalId = ExternalKey(product.Trim(), uid.Trim()),
            Observables = MapObservables(item, now)
        }, null);
    }

    private static List<Observable> MapObservables(JsonElement item, DateTime now)
    {
        if (!item.TryGetProperty("observables", out var observables) || observables.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return observables.EnumerateArray()
            .Where(o => o.ValueKind == JsonValueKind.Object)
            .Select(o => (Type: MapObservableType(o), Value: GetString(o, "value")?.Trim()))
            .Where(o => o.Type != null && o.Value is { Length: > 0 and <= ObservableTypes.MaxValueLength })
            .DistinctBy(o => (o.Type, o.Value!.ToUpperInvariant()))
            .Take(MaxObservablesPerAlert)
            .Select(o => new Observable { Type = o.Type!, Value = o.Value!, Verdict = ObservableVerdicts.Unknown, CreatedAt = now })
            .ToList();
    }

    private static string? MapObservableType(JsonElement observable)
    {
        if (!TryGetInt(observable, "type_id", out var typeId))
        {
            return null;
        }

        return typeId switch
        {
            1 => GetString(observable, "name")?.Contains("dst_endpoint", StringComparison.OrdinalIgnoreCase) == true ? "Domain" : "Host",
            2 => "IP address",
            4 => "User",
            5 => "Email address",
            6 => "URL",
            8 => "File hash",
            _ => null
        };
    }

    private static Severity? MapSeverity(int severityId) => severityId switch
    {
        1 or 2 => Severity.Low,
        3 => Severity.Medium,
        4 => Severity.High,
        5 or 6 => Severity.Critical,
        _ => null
    };

    private static int DefaultScore(Severity severity) => severity switch
    {
        Severity.Critical => 90,
        Severity.High => 70,
        Severity.Medium => 50,
        _ => 25
    };

    private static string ExternalKey(string product, string uid) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{product}\n{uid}")));

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool TryGetInt(JsonElement element, string name, out int value)
    {
        value = 0;
        return element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number &&
               property.TryGetInt32(out value);
    }

    private static bool TryGetLong(JsonElement element, string name, out long value)
    {
        value = 0;
        return element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number &&
               property.TryGetInt64(out value);
    }

    private static string Limit(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
