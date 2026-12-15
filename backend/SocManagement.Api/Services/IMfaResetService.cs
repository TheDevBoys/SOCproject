namespace SocManagement.Api.Services;

public interface IMfaResetService
{
    Task<MfaResetOutcome> ResetAsync(Guid administratorId, Guid targetUserId, string reason, string administratorCode,
        CancellationToken cancellationToken = default);
}

public enum MfaResetOutcome
{
    Completed,
    NotFound,
    SelfReset,
    NotAllowed,
    StepUpFailed,
    StepUpUnavailable,
    Conflict
}
