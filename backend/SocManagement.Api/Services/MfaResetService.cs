using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;

namespace SocManagement.Api.Services;

public class MfaResetService : IMfaResetService
{
    private readonly SocDbContext _context;
    private readonly IAuthService _authService;
    private readonly ISessionService _sessionService;
    private readonly IAuditService _audit;
    private readonly IEmailQueue _emailQueue;

    public MfaResetService(SocDbContext context, IAuthService authService, ISessionService sessionService,
        IAuditService audit, IEmailQueue emailQueue)
    {
        _context = context;
        _authService = authService;
        _sessionService = sessionService;
        _audit = audit;
        _emailQueue = emailQueue;
    }

    public async Task<MfaResetOutcome> ResetAsync(Guid administratorId, Guid targetUserId, string reason,
        string administratorCode, CancellationToken cancellationToken = default)
    {
        if (administratorId == targetUserId)
        {
            await AuditDeniedAsync(targetUserId, null, "Self-service MFA reset is not allowed", cancellationToken);
            return MfaResetOutcome.SelfReset;
        }

        var administratorIsSuperuser = await _context.Users.AsNoTracking()
            .AnyAsync(u => u.Id == administratorId && u.Status == UserStatus.Active &&
                           u.AccessRole.Key == Permissions.SuperuserRole, cancellationToken);

        if (!administratorIsSuperuser)
        {
            await AuditDeniedAsync(targetUserId, null, "Administrator is not a Superuser", cancellationToken);
            return MfaResetOutcome.NotAllowed;
        }

        var target = await _context.Users.AsNoTracking()
            .Where(u => u.Id == targetUserId)
            .Select(u => new { u.Id, u.Name, u.Email, u.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (target == null)
        {
            return MfaResetOutcome.NotFound;
        }

        if (target.Status == UserStatus.Invited)
        {
            return MfaResetOutcome.Conflict;
        }

        var stepUp = await _authService.VerifyStepUpAsync(administratorId, administratorCode);
        if (stepUp != StepUpResult.Verified)
        {
            await AuditDeniedAsync(target.Id, target.Name, "Administrator step-up verification failed", cancellationToken);
            return stepUp == StepUpResult.Unavailable ? MfaResetOutcome.StepUpUnavailable : MfaResetOutcome.StepUpFailed;
        }

        var now = DateTime.UtcNow;
        var newStamp = AuthService.NewSecurityStamp();

        var updated = await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            var rows = await _context.Users
                .Where(u => u.Id == target.Id)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(u => u.MfaSecret, (string?)null)
                    .SetProperty(u => u.MfaConfirmed, false)
                    .SetProperty(u => u.MfaEnabled, true)
                    .SetProperty(u => u.MfaLastTimeStep, (long?)null)
                    .SetProperty(u => u.SecurityStamp, newStamp), cancellationToken);

            if (rows != 1)
            {
                return false;
            }

            await _sessionService.RevokeAllAsync(target.Id, cancellationToken);

            await _context.PasswordResetTokens
                .Where(t => t.UserId == target.Id && t.UsedAt == null && t.RevokedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now), cancellationToken);

            await _audit.AddAsync(new AuditEvent(AuditCategory.Authentication, AuditActions.MfaReset)
            {
                TargetType = AuditTargets.User,
                TargetId = target.Id.ToString(),
                TargetName = target.Name,
                Details = $"Identity verified by administrator. Reason: {reason}"
            }, cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        });

        if (!updated)
        {
            return MfaResetOutcome.NotFound;
        }

        _emailQueue.EnqueueSecurityNotification(target.Email, target.Name, SecurityNotification.MfaReset, now);

        return MfaResetOutcome.Completed;
    }

    private Task AuditDeniedAsync(Guid targetId, string? targetName, string reason, CancellationToken cancellationToken) =>
        _audit.WriteAsync(new AuditEvent(AuditCategory.Authentication, AuditActions.MfaResetDenied)
        {
            TargetType = AuditTargets.User,
            TargetId = targetId.ToString(),
            TargetName = targetName,
            Success = false,
            Details = reason
        }, cancellationToken);
}
