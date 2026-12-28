using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class UserService : IUserService
{
    private readonly SocDbContext _context;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ISessionService _sessionService;
    private readonly IAuditService _audit;

    public UserService(SocDbContext context, IPasswordHasher<User> passwordHasher, ISessionService sessionService,
        IAuditService audit)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _sessionService = sessionService;
        _audit = audit;
    }

        public async Task<List<UserDto>> GetAllAsync()
    {
        var users = await _context.Users
            .AsNoTracking()
            .Include(user => user.AccessRole)
            .OrderBy(u => u.Name)
            .Select(u => new
            {
                User = u,
                CustomerCount = u.TenantAccesses.Count
            })
            .ToListAsync();

        return users.Select(x => ToDto(x.User, x.CustomerCount)).ToList();
    }

        public async Task<UserDto?> GetByIdAsync(Guid id)
    {
        var result = await _context.Users
            .AsNoTracking()
            .Include(user => user.AccessRole)
            .Where(u => u.Id == id)
            .Select(u => new
            {
                User = u,
                CustomerCount = u.TenantAccesses.Count
            })
            .FirstOrDefaultAsync();

        return result == null ? null : ToDto(result.User, result.CustomerCount);
    }

    public async Task<(UserSaveResult Result, UserDto? User)> CreateAsync(CreateUserDto request)
    {
        var email = request.Email.Trim();

        if (await EmailInUseAsync(email))
        {
            return (UserSaveResult.EmailTaken, null);
        }

        if (!await IsValidCustomerLinkAsync(request.Role, request.CustomerId))
        {
            return (UserSaveResult.InvalidCustomerLink, null);
        }

        var role = await _context.Roles.SingleAsync(role => role.Key == request.Role);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = request.Name.Trim(),
            Email = email,
            AccessRole = role,
            CustomerId = request.CustomerId,
            MfaEnabled = true,
            Status = UserStatus.Active
        };

        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        _context.Users.Add(user);
        await _audit.AddAsync(UserEvent(AuditActions.UserCreated, user, $"Role: {role.Key}"));
        await _context.SaveChangesAsync();

        return (UserSaveResult.Saved, ToDto(user, 0));
    }

    public async Task<UserSaveResult> UpdateAsync(Guid id, UpdateUserDto request)
    {
        var user = await _context.Users.Include(user => user.AccessRole).SingleOrDefaultAsync(user => user.Id == id);

        if (user == null)
        {
            return UserSaveResult.NotFound;
        }

        var email = request.Email.Trim();

        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase) &&
            await EmailInUseAsync(email))
        {
            return UserSaveResult.EmailTaken;
        }

        var newRole = request.Role ?? user.AccessRole.Key;

        // Klantgebruiker houdt zijn klant als er geen nieuwe wordt meegestuurd;
        // bij een medewerkersrol wordt CustomerId leeg (tenzij er foutief een is meegestuurd).
        var newCustomerId = newRole == nameof(UserRole.Customer)
            ? request.CustomerId ?? user.CustomerId
            : request.CustomerId;

        if (!await IsValidCustomerLinkAsync(newRole, newCustomerId))
        {
            return UserSaveResult.InvalidCustomerLink;
        }

        // RRM: klantgebruikers krijgen geen KlantToegang.
        if (newRole == nameof(UserRole.Customer) &&
            await _context.TenantAccesses.AnyAsync(t => t.UserId == id))
        {
            return UserSaveResult.HasTenantAccess;
        }

        var changes = new List<string>();
        var emailChanged = !string.Equals(user.Email, email, StringComparison.Ordinal);
        if (emailChanged) changes.Add("email");
        if (request.Name is not null && user.Name != request.Name.Trim()) changes.Add("name");
        if (user.CustomerId != newCustomerId) changes.Add("customer");
        var previousRole = user.AccessRole.Key;

        user.Email = email;
        if (emailChanged)
        {
            user.SecurityStamp = AuthService.NewSecurityStamp();
        }
        if (newRole != user.AccessRole.Key)
        {
            user.AccessRole = await _context.Roles.SingleAsync(role => role.Key == newRole);
        }
        user.CustomerId = newCustomerId;
        if (request.Name is not null)
        {
            user.Name = request.Name.Trim();
        }

        if (changes.Count > 0)
        {
            await _audit.AddAsync(UserEvent(AuditActions.UserUpdated, user, $"Changed: {string.Join(", ", changes)}"));
        }

        if (previousRole != newRole)
        {
            await _audit.AddAsync(UserEvent(AuditActions.RoleAssigned, user, $"{previousRole} -> {newRole}") with
            {
                Category = AuditCategory.RoleManagement
            });
        }

        var now = DateTime.UtcNow;
        await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            await _context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
            if (emailChanged)
            {
                await _context.PasswordResetTokens
                    .Where(t => t.UserId == user.Id && t.UsedAt == null && t.RevokedAt == null)
                    .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now));
            }
            await transaction.CommitAsync();
        });
        _context.ChangeTracker.AcceptAllChanges();

        return UserSaveResult.Saved;
    }

    public Task<UserDeleteResult> DeleteAsync(Guid id) =>
        _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction =
                await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            var user = await _context.Users.Include(user => user.AccessRole).SingleOrDefaultAsync(user => user.Id == id);
            if (user is null)
            {
                return UserDeleteResult.NotFound;
            }

            if (Permissions.IsSuperuser(user.AccessRole))
            {
                return UserDeleteResult.Protected;
            }

            if (await _context.Tickets.AnyAsync(ticket => ticket.AssignedUserId == id) ||
                await _context.Communications.AnyAsync(message => message.UserId == id) ||
                await _context.TicketHistories.AnyAsync(history => history.UserId == id) ||
                await _context.TicketHandovers.AnyAsync(handover => handover.FromUserId == id || handover.ToUserId == id) ||
                await _context.IncidentReports.AnyAsync(report => report.CreatedById == id) ||
                // Werk in een case (taken, sporen, bewijs) blokkeert verwijderen ook.
                await _context.CaseTasks.AnyAsync(task => task.AssignedUserId == id || task.CompletedById == id) ||
                await _context.Observables.AnyAsync(observable => observable.CreatedById == id) ||
                await _context.EvidenceFiles.AnyAsync(file => file.UploadedById == id))
            {
                return UserDeleteResult.HasTicketRecords;
            }

            _context.Users.Remove(user);
            await _audit.AddAsync(UserEvent(AuditActions.UserDeleted, user, null));
            await _context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
            await transaction.CommitAsync();
            _context.ChangeTracker.AcceptAllChanges();
            return UserDeleteResult.Deleted;
        });

    public async Task<UserStatusResult> SetStatusAsync(Guid id, UserStatus status)
    {
        var user = await _context.Users.Include(user => user.AccessRole).SingleOrDefaultAsync(user => user.Id == id);
        if (user is null)
        {
            return UserStatusResult.NotFound;
        }

        if (status == UserStatus.Inactive && Permissions.IsSuperuser(user.AccessRole))
        {
            return UserStatusResult.Protected;
        }

        if (user.Status == UserStatus.Invited)
        {
            return UserStatusResult.NotActivated;
        }

        if (user.Status == status)
        {
            return UserStatusResult.Saved;
        }

        user.Status = status;
        await _audit.AddAsync(UserEvent(status == UserStatus.Inactive ? AuditActions.UserDeactivated : AuditActions.UserActivated, user, null));

        await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            await _context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
            if (status == UserStatus.Inactive)
            {
                await _sessionService.RevokeAllAsync(id);
            }
            await transaction.CommitAsync();
        });
        _context.ChangeTracker.AcceptAllChanges();
        return UserStatusResult.Saved;
    }

    private static AuditEvent UserEvent(string action, User user, string? details) =>
        new(AuditCategory.UserManagement, action)
        {
            TargetType = AuditTargets.User,
            TargetId = user.Id.ToString(),
            TargetName = user.Name,
            Details = details
        };

    private Task<bool> EmailInUseAsync(string email) =>
        _context.Users.AnyAsync(u => u.Email == email);

    // Rol Customer => moet bij een bestaande klant horen; andere rollen => geen klant.
    private async Task<bool> IsValidCustomerLinkAsync(string role, int? customerId)
    {
        if (role == nameof(UserRole.Customer))
        {
            return customerId.HasValue &&
                   await _context.Customers.AnyAsync(c => c.Id == customerId.Value);
        }

        return customerId == null;
    }

        private static UserDto ToDto(User user, int customerCount) => new()
    {
        Id = user.Id,
        Name = user.Name,
        Email = user.Email,
        Role = user.AccessRole.Key,
        RoleId = user.RoleId,
        RoleName = user.AccessRole.Name,
        CustomerAccess = customerCount == 1 ? "1 customer" : $"{customerCount} customers",
        CustomerId = user.CustomerId,
        TwoFactor = user.MfaEnabled,
        LastSignIn = user.LastSignIn,
        Status = user.Status
    };
}
