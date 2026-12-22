using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;
using Microsoft.AspNetCore.DataProtection;

namespace SocManagement.Api.Services;

public class AuthService : IAuthService
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    private static readonly string PlaceholderPasswordHash =
        new PasswordHasher<User>().HashPassword(new User(), NewSecurityStamp());

    private readonly SocDbContext _context;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IMfaService _mfaService;
    private readonly ISessionService _sessionService;
    private readonly IAuditService _audit;
    private readonly IEmailQueue _emailQueue;
    private readonly IDataProtector _protector;

    public AuthService(
        SocDbContext context,
        IPasswordHasher<User> passwordHasher,
        IMfaService mfaService,
        ISessionService sessionService,
        IAuditService audit,
        IEmailQueue emailQueue,
        IDataProtectionProvider dataProtectionProvider)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _mfaService = mfaService;
        _sessionService = sessionService;
        _audit = audit;
        _emailQueue = emailQueue;

        _protector = dataProtectionProvider.CreateProtector(
            "SocManagement.MfaSecrets.v1"
        );
    }

    public async Task<LoginResult> LoginAsync(LoginRequestDto request)
    {
        var email = request.Email.Trim();
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Email == email);

        if (user == null || user.Status != UserStatus.Active || IsLocked(user))
        {
            _passwordHasher.VerifyHashedPassword(user ?? new User(), PlaceholderPasswordHash, request.Password);
            await AuditFailureAsync(AuditActions.LoginFailed, user,
                user == null ? "Unknown account" : user.Status != UserStatus.Active ? "Account not active" : "Account locked");
            return Failed();
        }

        var result = _passwordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            request.Password
        );

        if (result == PasswordVerificationResult.Failed)
        {
            await RegisterFailedAttemptAsync(user, AuditActions.LoginFailed, "Invalid password");
            return Failed();
        }

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);
        }

        if (user.MfaEnabled)
        {
            await _context.SaveChangesAsync();

            return new LoginResult(new LoginResponseDto
            {
                Success = true,
                RequiresMfa = true,
                Message = "MFA verification required"
            }, user);
        }

        user.FailedLoginAttempts = 0;
        user.LockedUntil = null;
        user.LastSignIn = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        return new LoginResult(new LoginResponseDto
        {
            Success = true,
            RequiresMfa = false,
            Message = "Login successful"
        }, user);
    }

    public async Task<ChangePasswordResult> ChangePasswordAsync(Guid userId, Guid currentSessionId, ChangePasswordDto request)
    {
        var user = await _context.Users.FindAsync(userId);

        if (user == null || user.Status != UserStatus.Active || IsLocked(user))
        {
            return ChangePasswordResult.Failed();
        }

        var result = _passwordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            request.CurrentPassword
        );

        if (result == PasswordVerificationResult.Failed)
        {
            await RegisterFailedAttemptAsync(user, AuditActions.PasswordChangeFailed, "Current password incorrect");
            return ChangePasswordResult.Failed();
        }

        if (request.NewPassword != request.ConfirmNewPassword || !PasswordRules.IsValid(request.NewPassword))
        {
            return ChangePasswordResult.Invalid();
        }

        if (request.NewPassword == request.CurrentPassword)
        {
            return ChangePasswordResult.Reused();
        }

        var now = DateTime.UtcNow;
        user.PasswordHash = _passwordHasher.HashPassword(user, request.NewPassword);
        user.SecurityStamp = NewSecurityStamp();
        user.FailedLoginAttempts = 0;
        user.LockedUntil = null;

        try
        {
            await _audit.AddAsync(new AuditEvent(AuditCategory.Authentication, AuditActions.PasswordChanged)
            {
                TargetType = AuditTargets.User,
                TargetId = user.Id.ToString(),
                TargetName = user.Name
            });

            await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                await _context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
                await _sessionService.RevokeOthersAsync(userId, currentSessionId);
                await _context.PasswordResetTokens
                    .Where(t => t.UserId == userId && t.UsedAt == null && t.RevokedAt == null)
                    .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now));
                await transaction.CommitAsync();
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return ChangePasswordResult.Failed();
        }

        _context.ChangeTracker.AcceptAllChanges();

        _emailQueue.EnqueueSecurityNotification(user.Email, user.Name, SecurityNotification.PasswordChanged, now);

        return ChangePasswordResult.Changed(user.SecurityStamp);
    }

    public async Task<MfaSetupResponseDto?> GetMfaSetupAsync(Guid userId)
    {
        var user = await _context.Users.FindAsync(userId);

        if (user == null)
        {
            return null;
        }
        if (user.Status != UserStatus.Active || IsLocked(user))
        {
            return null;
        }

        if (user.MfaConfirmed)
        {
            return new MfaSetupResponseDto { SetupRequired = false };
        }

        var decryptedSecret = await ReadMfaSecretAsync(user);

        if (decryptedSecret == null)
        {
            decryptedSecret = _mfaService.GenerateSecret();
            user.MfaSecret = _protector.Protect(decryptedSecret);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return null;
            }
        }

        return new MfaSetupResponseDto
        {
            SetupRequired = true,
            Secret = decryptedSecret,
            QrCodeUri = _mfaService.GenerateQrCodeUri(
                user.Email,
                decryptedSecret
            )
        };
    }

    public async Task<User?> VerifyMfaAsync(Guid userId, string code)
    {
        var user = await _context.Users.FindAsync(userId);

        if (user == null ||
            user.Status != UserStatus.Active ||
            IsLocked(user) ||
            string.IsNullOrEmpty(user.MfaSecret))
        {
            return null;
        }

        if (!await TryVerifyTotpAsync(user, code))
        {
            await RegisterFailedAttemptAsync(user, AuditActions.MfaVerificationFailed, "Invalid or reused code");
            return null;
        }

        var firstConfirmation = !user.MfaConfirmed;
        user.MfaConfirmed = true;
        user.FailedLoginAttempts = 0;
        user.LockedUntil = null;
        user.LastSignIn = DateTime.UtcNow;

        if (firstConfirmation)
        {
            await _audit.AddAsync(new AuditEvent(AuditCategory.Authentication, AuditActions.MfaConfigured)
            {
                Actor = new AuditActor(user.Id, user.Name),
                TargetType = AuditTargets.User,
                TargetId = user.Id.ToString(),
                TargetName = user.Name
            });
        }

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
        }

        return user;
    }

    public async Task<StepUpResult> VerifyStepUpAsync(Guid userId, string code)
    {
        var user = await _context.Users.FindAsync(userId);

        if (user == null || user.Status != UserStatus.Active || IsLocked(user) ||
            !user.MfaConfirmed || string.IsNullOrEmpty(user.MfaSecret))
        {
            return StepUpResult.Unavailable;
        }

        if (!await TryVerifyTotpAsync(user, code))
        {
            await RegisterFailedAttemptAsync(user, AuditActions.MfaVerificationFailed, "Step-up verification failed");
            return StepUpResult.Failed;
        }

        user.FailedLoginAttempts = 0;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return StepUpResult.Failed;
        }

        return StepUpResult.Verified;
    }

    public async Task<User?> GetUserAsync(Guid userId)
    {
        return await _context.Users.AsNoTracking()
            .Include(user => user.AccessRole).ThenInclude(role => role.Permissions)
            .Include(user => user.DirectPermissions)
            .FirstOrDefaultAsync(user => user.Id == userId && user.Status == UserStatus.Active);
    }

    public Task<string?> GetSecurityStampAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _context.Users.AsNoTracking()
            .Where(user => user.Id == userId && user.Status == UserStatus.Active)
            .Select(user => user.SecurityStamp)
            .FirstOrDefaultAsync(cancellationToken);

    public Task AuditSignInAsync(User user) =>
        _audit.WriteAsync(new AuditEvent(AuditCategory.Authentication, AuditActions.LoginSuccessful)
        {
            Actor = new AuditActor(user.Id, user.Name),
            TargetType = AuditTargets.User,
            TargetId = user.Id.ToString(),
            TargetName = user.Name
        });

    public static string NewSecurityStamp() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    private async Task<bool> TryVerifyTotpAsync(User user, string code)
    {
        var secret = await ReadMfaSecretAsync(user);

        if (secret == null || !_mfaService.VerifyCode(secret, code, out var timeStep))
        {
            return false;
        }

        if (user.MfaLastTimeStep.HasValue && timeStep <= user.MfaLastTimeStep.Value)
        {
            return false;
        }

        var consumed = await _context.Users
            .Where(u => u.Id == user.Id && (u.MfaLastTimeStep == null || u.MfaLastTimeStep < timeStep))
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.MfaLastTimeStep, timeStep));

        if (consumed != 1)
        {
            return false;
        }

        var lastTimeStep = _context.Entry(user).Property(u => u.MfaLastTimeStep);
        lastTimeStep.CurrentValue = timeStep;
        lastTimeStep.OriginalValue = timeStep;
        lastTimeStep.IsModified = false;
        return true;
    }

    private async Task<string?> ReadMfaSecretAsync(User user)
    {
        if (string.IsNullOrEmpty(user.MfaSecret))
        {
            return null;
        }

        try
        {
            var secret = Unprotect(user.MfaSecret, out var olderKey);
            if (olderKey)
            {
                // Versleuteld met een oudere sleutel, bijvoorbeeld een van vóór de Key Vault: opnieuw versleutelen
                // met de huidige. Zo staat een geheim niet langer achter een sleutel die onbeschermd in de database ligt.
                user.MfaSecret = _protector.Protect(secret);
                await _context.SaveChangesAsync();
            }

            return secret;
        }
        catch (CryptographicException)
        {
            if (!IsPlainBase32Secret(user.MfaSecret))
            {
                return null;
            }

            var legacySecret = user.MfaSecret;
            user.MfaSecret = _protector.Protect(legacySecret);
            await _context.SaveChangesAsync();

            return legacySecret;
        }
    }

    // Zelfde als _protector.Unprotect, maar zegt er ook bij of de waarde met een oudere sleutel is versleuteld.
    // "Dangerous" slaat alleen op ignoreRevocationErrors; dat staat uit, dus een ingetrokken sleutel wordt nog steeds geweigerd.
    private string Unprotect(string protectedValue, out bool olderKey)
    {
        olderKey = false;
        if (_protector is not IPersistedDataProtector persisted)
        {
            return _protector.Unprotect(protectedValue);
        }

        byte[] bytes;
        try
        {
            bytes = WebEncoders.Base64UrlDecode(protectedValue);
        }
        catch (FormatException ex)
        {
            throw new CryptographicException("The MFA secret is not a protected value.", ex);
        }

        var plain = persisted.DangerousUnprotect(bytes, ignoreRevocationErrors: false, out olderKey, out _);
        return Encoding.UTF8.GetString(plain);
    }

    private static bool IsPlainBase32Secret(string value) =>
        value.Length <= 64 &&
        value.All(c => c is >= 'A' and <= 'Z' or >= '2' and <= '7' or '=');

    private static bool IsLocked(User user) =>
        user.LockedUntil.HasValue && user.LockedUntil.Value > DateTime.UtcNow;

    private async Task RegisterFailedAttemptAsync(User user, string action, string reason)
    {
        var now = DateTime.UtcNow;
        var lockedUntil = now.Add(LockoutDuration);

        await _context.Users
            .Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(set => set
                .SetProperty(u => u.FailedLoginAttempts,
                    u => u.LockedUntil != null && u.LockedUntil <= now ? 1 : u.FailedLoginAttempts + 1)
                .SetProperty(u => u.LockedUntil,
                    u => u.LockedUntil != null && u.LockedUntil <= now ? null
                        : u.FailedLoginAttempts + 1 >= MaxFailedAttempts ? lockedUntil : u.LockedUntil));

        var failedAttempts = await _context.Users.AsNoTracking()
            .Where(u => u.Id == user.Id)
            .Select(u => u.FailedLoginAttempts)
            .FirstOrDefaultAsync();

        await AuditFailureAsync(action, user, reason);

        if (failedAttempts >= MaxFailedAttempts)
        {
            await AuditFailureAsync(AuditActions.AccountLocked, user, $"Locked for {LockoutDuration.TotalMinutes:0} minutes after {MaxFailedAttempts} failed attempts");
        }
    }

    private Task AuditFailureAsync(string action, User? user, string reason) =>
        _audit.WriteAsync(new AuditEvent(AuditCategory.Authentication, action)
        {
            Actor = AuditActor.Anonymous,
            TargetType = AuditTargets.User,
            TargetId = user?.Id.ToString(),
            TargetName = user?.Name ?? "Unknown account",
            Success = false,
            Details = reason
        });

    private static LoginResult Failed() => new(new LoginResponseDto
    {
        Success = false,
        RequiresMfa = false,
        Message = "Invalid email or password"
    }, null);
}
