using SocManagement.Api.DTOs;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public interface IAuthService
{
    Task<LoginResult> LoginAsync(LoginRequestDto request);

    Task<MfaSetupResponseDto?> GetMfaSetupAsync(Guid userId);

    Task<User?> VerifyMfaAsync(Guid userId, string code);

    Task<StepUpResult> VerifyStepUpAsync(Guid userId, string code);

    Task<User?> GetUserAsync(Guid userId);

    Task<string?> GetSecurityStampAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<ChangePasswordResult> ChangePasswordAsync(Guid userId, Guid currentSessionId, ChangePasswordDto request);

    Task AuditSignInAsync(User user);
}

public record LoginResult(LoginResponseDto Response, User? User);

public enum StepUpResult
{
    Verified,
    Failed,
    Unavailable
}

public record ChangePasswordResult(bool Succeeded, bool InvalidRequest, string? SecurityStamp, bool PasswordReused = false)
{
    public static ChangePasswordResult Changed(string securityStamp) => new(true, false, securityStamp);
    public static ChangePasswordResult Failed() => new(false, false, null);
    public static ChangePasswordResult Invalid() => new(false, true, null);
    public static ChangePasswordResult Reused() => new(false, false, null, true);
}
