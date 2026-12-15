using SocManagement.Api.DTOs.Retention;

namespace SocManagement.Api.Services;

public interface IRetentionService
{
    Task<RetentionDryRunDto> EvaluateAsync(IReadOnlyCollection<int>? customerIds, CancellationToken cancellationToken = default);

    Task<RetentionRunResult> RunAsync(CancellationToken cancellationToken = default);
}

public record RetentionRunResult(bool LockAcquired, int Cases, int FalsePositiveAlerts, int LinkedAlerts, int EvidenceFiles,
    IReadOnlyList<string> MissingPolicies)
{
    public int Total => Cases + FalsePositiveAlerts + LinkedAlerts + EvidenceFiles;
}
