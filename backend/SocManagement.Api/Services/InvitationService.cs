using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class InvitationService : IInvitationService
{
    private static readonly TimeSpan DefaultExpiration = TimeSpan.FromHours(24);

    private readonly SocDbContext _context;
    private readonly IEmailService _emailService;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IConfiguration _configuration;
    private readonly ILogger<InvitationService> _logger;
    private readonly IAuditService _audit;

    public InvitationService(
        SocDbContext context,
        IEmailService emailService,
        IPasswordHasher<User> passwordHasher,
        IConfiguration configuration,
        ILogger<InvitationService> logger,
        IAuditService audit)
    {
        _context = context;
        _emailService = emailService;
        _passwordHasher = passwordHasher;
        _configuration = configuration;
        _logger = logger;
        _audit = audit;
    }

    public async Task<UserInvitation> InviteUserAsync(
        string name,
        string email,
        string role,
        int? customerId = null,
        TimeSpan? expiration = null)
    {
        name = name.Trim();
        email = email.Trim();

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email))
        {
            throw new ArgumentException("Name and email are required.");
        }

        var selectedRole = await _context.Roles.SingleOrDefaultAsync(candidate => candidate.Key == role);
        if (selectedRole is null)
        {
            throw new ArgumentException("Invalid user role.", nameof(role));
        }

        if (selectedRole.Key == nameof(UserRole.Customer)
            ? !await _context.Customers.AnyAsync(customer => customer.Id == customerId)
            : customerId.HasValue)
        {
            throw new ArgumentException("Select an existing customer for a customer account only.");
        }

        var lifetime = expiration ?? DefaultExpiration;

        if (lifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(expiration),
                "Expiration must be positive."
            );
        }

        if (await _context.Users.AnyAsync(u => u.Email == email))
        {
            throw new UserAlreadyExistsException();
        }

        var frontendBaseUrl = _configuration["Frontend:BaseUrl"]?.TrimEnd('/');

        if (string.IsNullOrWhiteSpace(frontendBaseUrl))
        {
            throw new InvalidOperationException(
                "Frontend:BaseUrl is not configured."
            );
        }

        var token = Convert.ToHexString(
            RandomNumberGenerator.GetBytes(32)
        );

        var now = DateTime.UtcNow;

        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = name,
            Email = email,
            RoleId = selectedRole.Id,
            CustomerId = customerId,
            Status = UserStatus.Invited,
            MfaEnabled = true,
            PasswordHash = string.Empty
        };

        var invitation = new UserInvitation
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            User = user,
            TokenHash = HashToken(token),
            CreatedAt = now,
            ExpiresAt = now.Add(lifetime)
        };

        _context.Users.Add(user);
        _context.UserInvitations.Add(invitation);

        await _context.SaveChangesAsync();

        var invitationUrl =
            $"{frontendBaseUrl}/invite/accept?token={Uri.EscapeDataString(token)}";

        try
        {
            await _emailService.SendInvitationEmailAsync(
                email,
                name,
                invitationUrl
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Sending the invitation email failed; rolling back the invited user.");

            _context.Users.Remove(user);

            await _context.SaveChangesAsync();

            throw new EmailDeliveryException(ex);
        }

        await _audit.WriteAsync(new AuditEvent(AuditCategory.UserManagement, AuditActions.UserInvited)
        {
            TargetType = AuditTargets.User,
            TargetId = user.Id.ToString(),
            TargetName = user.Name,
            Details = $"Role: {selectedRole.Key}"
        });

        return invitation;
    }

    public async Task<UserInvitation?> ValidateInvitationAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var tokenHash = HashToken(token);
        var now = DateTime.UtcNow;

        return await _context.UserInvitations
            .AsNoTracking()
            .Include(i => i.User)
            .FirstOrDefaultAsync(i =>
                i.TokenHash == tokenHash &&
                i.AcceptedAt == null &&
                i.ExpiresAt > now &&
                i.User.Status == UserStatus.Invited
            );
    }

    public async Task AcceptInvitationAsync(AcceptInvitationDto request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Token))
        {
            throw new ArgumentException(
                "An invitation token is required.",
                nameof(request)
            );
        }

        if (!PasswordRules.IsValid(request.Password))
        {
            throw new ArgumentException(
                PasswordRules.LengthMessage,
                nameof(request)
            );
        }

        var tokenHash = HashToken(request.Token);

        var strategy = _context.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();

            var now = DateTime.UtcNow;

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            var invitation = await _context.UserInvitations
                .Include(i => i.User)
                .FirstOrDefaultAsync(i => i.TokenHash == tokenHash);

            if (invitation == null ||
                invitation.AcceptedAt != null ||
                invitation.ExpiresAt <= now ||
                invitation.User.Status != UserStatus.Invited)
            {
                throw new InvitationInvalidException();
            }

            var claimed = await _context.UserInvitations
                .Where(i =>
                    i.Id == invitation.Id &&
                    i.AcceptedAt == null &&
                    i.ExpiresAt > now
                )
                .ExecuteUpdateAsync(setters =>
                    setters.SetProperty(i => i.AcceptedAt, now)
                );

            if (claimed != 1)
            {
                throw new InvitationInvalidException();
            }

            invitation.User.PasswordHash =
                _passwordHasher.HashPassword(
                    invitation.User,
                    request.Password
                );

            invitation.User.Status = UserStatus.Active;

            await _audit.AddAsync(new AuditEvent(AuditCategory.UserManagement, AuditActions.InvitationAccepted)
            {
                Actor = new AuditActor(invitation.User.Id, invitation.User.Name),
                TargetType = AuditTargets.User,
                TargetId = invitation.User.Id.ToString(),
                TargetName = invitation.User.Name
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        });
    }

    private static string HashToken(string token)
    {
        return Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(token)
            )
        );
    }
}