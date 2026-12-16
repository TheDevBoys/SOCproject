using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class PasswordResetService : IPasswordResetService
{
    private static readonly TimeSpan DefaultLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan HourlyWindow = TimeSpan.FromHours(1);
    private const int MaxRequestsPerHour = 5;

    private readonly SocDbContext _context;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ISessionService _sessionService;
    private readonly IAuditService _audit;
    private readonly IEmailQueue _emailQueue;
    private readonly IConfiguration _configuration;
    private readonly ILogger<PasswordResetService> _logger;

    public PasswordResetService(
        SocDbContext context,
        IPasswordHasher<User> passwordHasher,
        ISessionService sessionService,
        IAuditService audit,
        IEmailQueue emailQueue,
        IConfiguration configuration,
        ILogger<PasswordResetService> logger)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _sessionService = sessionService;
        _audit = audit;
        _emailQueue = emailQueue;
        _configuration = configuration;
        _logger = logger;
    }

    private TimeSpan Lifetime =>
        _configuration.GetValue<int?>("PasswordReset:TokenLifetimeMinutes") is int minutes and > 0 and <= 60
            ? TimeSpan.FromMinutes(minutes)
            : DefaultLifetime;

    public async Task RequestAsync(string email, CancellationToken cancellationToken = default)
    {
        var frontendBaseUrl = _configuration["Frontend:BaseUrl"]?.TrimEnd('/');

        if (string.IsNullOrWhiteSpace(frontendBaseUrl) ||
            !Uri.TryCreate(frontendBaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && !baseUri.IsLoopback))
        {
            _logger.LogError("Password reset requested but Frontend:BaseUrl is not configured as an absolute HTTPS URL.");
            return;
        }

        var normalized = NormalizeEmail(email);
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var tokenHash = HashToken(token);

        if (normalized.Length == 0)
        {
            return;
        }

        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Email == normalized, cancellationToken);

        if (user == null || !IsEligible(user))
        {
            return;
        }

        var lifetime = Lifetime;
        var lockResource = $"PasswordReset:{user.Id:N}";

        var issued = await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            var lockResult = (await _context.Database
                .SqlQueryRaw<int>(
                    "DECLARE @result int; EXEC @result = sp_getapplock @Resource = {0}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0; SELECT @result AS [Value];",
                    lockResource)
                .ToListAsync(cancellationToken)).Single();

            if (lockResult < 0)
            {
                return false;
            }

            var now = DateTime.UtcNow;
            var recent = await _context.PasswordResetTokens
                .Where(t => t.UserId == user.Id && t.CreatedAt > now - HourlyWindow)
                .Select(t => t.CreatedAt)
                .ToListAsync(cancellationToken);

            if (recent.Count >= MaxRequestsPerHour || recent.Any(createdAt => createdAt > now - MinimumInterval))
            {
                return false;
            }

            await _context.PasswordResetTokens
                .Where(t => t.UserId == user.Id && t.UsedAt == null && t.RevokedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now), cancellationToken);

            _context.PasswordResetTokens.Add(new PasswordResetToken
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                TokenHash = tokenHash,
                CreatedAt = now,
                ExpiresAt = now.Add(lifetime)
            });

            await _audit.AddAsync(new AuditEvent(AuditCategory.Authentication, AuditActions.PasswordResetRequested)
            {
                Actor = AuditActor.Anonymous,
                TargetType = AuditTargets.User,
                TargetId = user.Id.ToString(),
                TargetName = user.Name
            }, cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        });

        if (issued)
        {
            _emailQueue.EnqueuePasswordReset(user.Email, user.Name, $"{frontendBaseUrl}/reset-password#token={token}", lifetime);
        }
    }

    public async Task<PasswordResetTokenState> ValidateAsync(string token, CancellationToken cancellationToken = default)
    {
        if (!LooksLikeToken(token))
        {
            return PasswordResetTokenState.Invalid;
        }

        var tokenHash = HashToken(token);
        var record = await _context.PasswordResetTokens
            .AsNoTracking()
            .Where(t => t.TokenHash == tokenHash)
            .Select(t => new { t.ExpiresAt, t.UsedAt, t.RevokedAt, t.User.Status, t.User.MfaEnabled, t.User.MfaConfirmed })
            .FirstOrDefaultAsync(cancellationToken);

        if (record == null || record.UsedAt != null || record.RevokedAt != null ||
            record.Status != UserStatus.Active || (record.MfaEnabled && !record.MfaConfirmed))
        {
            return PasswordResetTokenState.Invalid;
        }

        return record.ExpiresAt <= DateTime.UtcNow ? PasswordResetTokenState.Expired : PasswordResetTokenState.Valid;
    }

    public async Task<PasswordResetOutcome> CompleteAsync(string token, string password, string confirmPassword,
        CancellationToken cancellationToken = default)
    {
        if (password != confirmPassword || !PasswordRules.IsValid(password))
        {
            return PasswordResetOutcome.InvalidPassword;
        }

        if (!LooksLikeToken(token))
        {
            return PasswordResetOutcome.InvalidToken;
        }

        var tokenHash = HashToken(token);
        User? resetUser = null;
        var now = DateTime.UtcNow;

        var outcome = await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            var record = await _context.PasswordResetTokens
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

            if (record == null || record.UsedAt != null || record.RevokedAt != null)
            {
                return PasswordResetOutcome.InvalidToken;
            }

            if (record.ExpiresAt <= now)
            {
                return PasswordResetOutcome.ExpiredToken;
            }

            if (!IsEligible(record.User))
            {
                return PasswordResetOutcome.InvalidToken;
            }

            if (_passwordHasher.VerifyHashedPassword(record.User, record.User.PasswordHash, password) !=
                PasswordVerificationResult.Failed)
            {
                return PasswordResetOutcome.ReusedPassword;
            }

            var claimed = await _context.PasswordResetTokens
                .Where(t => t.Id == record.Id && t.UsedAt == null && t.RevokedAt == null && t.ExpiresAt > now)
                .ExecuteUpdateAsync(set => set.SetProperty(t => t.UsedAt, now), cancellationToken);

            if (claimed != 1)
            {
                return PasswordResetOutcome.InvalidToken;
            }

            var user = record.User;
            user.PasswordHash = _passwordHasher.HashPassword(user, password);
            user.SecurityStamp = AuthService.NewSecurityStamp();
            user.FailedLoginAttempts = 0;
            user.LockedUntil = null;

            await _context.PasswordResetTokens
                .Where(t => t.UserId == user.Id && t.Id != record.Id && t.UsedAt == null && t.RevokedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now), cancellationToken);

            await _sessionService.RevokeAllAsync(user.Id, cancellationToken);

            await _audit.AddAsync(new AuditEvent(AuditCategory.Authentication, AuditActions.PasswordResetCompleted)
            {
                Actor = AuditActor.Anonymous,
                TargetType = AuditTargets.User,
                TargetId = user.Id.ToString(),
                TargetName = user.Name
            }, cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            resetUser = user;
            return PasswordResetOutcome.Completed;
        });

        if (outcome == PasswordResetOutcome.Completed && resetUser != null)
        {
            _emailQueue.EnqueueSecurityNotification(resetUser.Email, resetUser.Name, SecurityNotification.PasswordReset, now);
        }
        else if (outcome is PasswordResetOutcome.InvalidToken or PasswordResetOutcome.ExpiredToken)
        {
            await _audit.WriteAsync(new AuditEvent(AuditCategory.Authentication, AuditActions.PasswordResetFailed)
            {
                Actor = AuditActor.Anonymous,
                Success = false,
                Details = outcome == PasswordResetOutcome.ExpiredToken ? "Expired reset link" : "Invalid or used reset link"
            }, cancellationToken);
        }

        return outcome;
    }

    private static bool IsEligible(User user) =>
        user.Status == UserStatus.Active &&
        !string.IsNullOrEmpty(user.PasswordHash) &&
        (!user.MfaEnabled || user.MfaConfirmed);

    private static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim();

    private static bool LooksLikeToken(string? token) =>
        !string.IsNullOrWhiteSpace(token) && token.Length is >= 40 and <= 64 &&
        token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
