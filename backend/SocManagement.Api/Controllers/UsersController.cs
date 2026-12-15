using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using SocManagement.Api.DTOs;
using SocManagement.Api.Services;
using SocManagement.Api.Auth;
using SocManagement.Api.DTOs.Users;
using Microsoft.AspNetCore.RateLimiting;

namespace SocManagement.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/users")]
public class UsersController : ControllerBase
{
    private readonly IUserService _userService;
    private readonly SocDbContext _context;
    private readonly IMfaResetService _mfaResetService;
    private readonly ILogger<UsersController> _logger;

    public UsersController(IUserService userService, SocDbContext context, IMfaResetService mfaResetService,
        ILogger<UsersController> logger)
    {
        _userService = userService;
        _context = context;
        _mfaResetService = mfaResetService;
        _logger = logger;
    }


    [HttpGet]
    [Authorize(Policy = Permissions.Users.Read)]
    public async Task<ActionResult<List<UserDto>>> GetUsers()
    {
        return Ok(await _userService.GetAllAsync());
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<UserDto>> GetUser(Guid id)
    {
        if (!User.HasClaim(Permissions.ClaimType, Permissions.Users.Read) && CurrentUserId() != id)
        {
            return Forbid();
        }

        var user = await _userService.GetByIdAsync(id);

        if (user == null)
        {
            return NotFound(new
            {
                message = "User not found."
            });
        }

        return Ok(user);
    }


    [HttpPost]
    [Authorize(Policy = Permissions.Users.Create)]
    public async Task<ActionResult<UserDto>> CreateUser(
        [FromBody] CreateUserDto request)
    {
        var role = await _context.Roles.Include(role => role.Permissions)
            .SingleOrDefaultAsync(role => role.Key == request.Role);
        if (role is null)
        {
            return BadRequest(new { message = "Select an existing role." });
        }

        if (!Permissions.CanAssignRole(User, role))
        {
            return Forbid();
        }

        request.Role = role.Key;
        var (result, user) = await _userService.CreateAsync(request);

        if (result == UserSaveResult.EmailTaken)
        {
            return Conflict(new
            {
                message = "A user with this email address already exists."
            });
        }

        if (result == UserSaveResult.InvalidCustomerLink)
        {
            return BadRequest(new
            {
                message = "Role Customer requires an existing customerId; other roles cannot have a customerId."
            });
        }

        return CreatedAtAction(
            nameof(GetUser),
            new { id = user!.Id },
            user
        );
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.Users.Update)]
    public async Task<IActionResult> UpdateUser(
        Guid id,
        [FromBody] UpdateUserDto request)
    {
        // Only the account owner may edit a user with role.manage (reserved for Superusers).
        if (CurrentUserId() != id && await IsSuperuserAsync(id))
        {
            return Forbid();
        }

        if (request.Role is not null || request.CustomerId is not null)
        {
            if (!Permissions.IsSuperuser(User))
            {
                return Forbid();
            }

            if (request.Role is not null)
            {
                var role = await _context.Roles.SingleOrDefaultAsync(role => role.Key == request.Role);
                if (role is null)
                {
                    return BadRequest(new { message = "Select an existing role." });
                }

                if (await IsSuperuserAsync(id) && !Permissions.IsSuperuser(role))
                {
                    return Forbid();
                }

                request.Role = role.Key;
            }
        }

        if (request.Name is not null && string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest(new { message = "Name cannot be blank." });
        }

        var result = await _userService.UpdateAsync(id, request);

        return result switch
        {
            UserSaveResult.NotFound => NotFound(new
            {
                message = "User not found."
            }),
            UserSaveResult.EmailTaken => Conflict(new
            {
                message = "A user with this email address already exists."
            }),
            UserSaveResult.InvalidCustomerLink => BadRequest(new
            {
                message = "Role Customer requires an existing customerId; other roles cannot have a customerId."
            }),
            UserSaveResult.HasTenantAccess => Conflict(new
            {
                message = "Remove this user's customer access before changing the role to Customer."
            }),
            _ => Ok(new
            {
                message = "User updated successfully."
            })
        };
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Permissions.Users.Delete)]
    public async Task<IActionResult> DeleteUser(Guid id)
    {
        if (CurrentUserId() == id)
        {
            return BadRequest(new
            {
                message = "You cannot delete your own account."
            });
        }

        return await _userService.DeleteAsync(id) switch
        {
            UserDeleteResult.Protected => Forbid(),
            UserDeleteResult.NotFound => NotFound(new { message = "User not found." }),
            UserDeleteResult.HasTicketRecords => Conflict(new
            {
                message = "This user has assigned tickets or ticket history and cannot be deleted."
            }),
            _ => NoContent()
        };
    }

    [HttpPut("{id:guid}/status")]
    [Authorize(Policy = Permissions.Users.Update)]
    public async Task<IActionResult> SetUserStatus(Guid id, [FromBody] UpdateUserStatusDto request)
    {
        if (request.Status is not (UserStatus.Active or UserStatus.Inactive))
        {
            return BadRequest(new { message = "Status must be Active or Inactive." });
        }

        if (CurrentUserId() == id)
        {
            return BadRequest(new { message = "You cannot change the status of your own account." });
        }

        if (await IsSuperuserAsync(id))
        {
            return Forbid();
        }

        var result = await _userService.SetStatusAsync(id, request.Status.Value);
        if (result == UserStatusResult.Saved)
        {
            _logger.LogInformation("User {ActorId} set the status of user {TargetId} to {Status}",
                CurrentUserId(), id, request.Status.Value);
        }

        return result switch
        {
            UserStatusResult.Protected => Forbid(),
            UserStatusResult.NotFound => NotFound(new { message = "User not found." }),
            UserStatusResult.NotActivated => Conflict(new
            {
                message = "This user has not accepted the invitation yet. Delete the user instead."
            }),
            _ => NoContent()
        };
    }

    [HttpPost("{id:guid}/reset-mfa")]
    [Authorize(Policy = Permissions.Users.ResetMfa)]
    [EnableRateLimiting(RateLimitPolicies.SensitiveAction)]
    public async Task<IActionResult> ResetMfa(Guid id, [FromBody] ResetMfaDto request, CancellationToken cancellationToken)
    {
        var administratorId = CurrentUserId();

        if (administratorId is null || !Permissions.IsSuperuser(User))
        {
            return Forbid();
        }

        if (administratorId == id)
        {
            return BadRequest(new { message = "You cannot reset your own MFA. Ask another Superuser." });
        }

        if (!request.IdentityVerified)
        {
            return BadRequest(new { message = "Confirm that you have verified the user's identity." });
        }

        var outcome = await _mfaResetService.ResetAsync(administratorId.Value, id, request.Reason.Trim(),
            request.AdministratorCode, cancellationToken);

        return outcome switch
        {
            MfaResetOutcome.Completed => Ok(new { message = "MFA has been reset. The user must set up MFA again at the next sign-in." }),
            MfaResetOutcome.NotFound => NotFound(new { message = "User not found." }),
            MfaResetOutcome.SelfReset => BadRequest(new { message = "You cannot reset your own MFA. Ask another Superuser." }),
            MfaResetOutcome.Conflict => Conflict(new { message = "This user has not accepted the invitation yet and has no MFA to reset." }),
            MfaResetOutcome.StepUpUnavailable => StatusCode(StatusCodes.Status403Forbidden,
                new { message = "Your own MFA must be set up and your account must not be locked before you can reset another user's MFA." }),
            MfaResetOutcome.StepUpFailed => StatusCode(StatusCodes.Status403Forbidden,
                new { message = "The verification code is invalid or was already used. Enter a new code from your authenticator app." }),
            _ => Forbid()
        };
    }

    private Task<bool> IsSuperuserAsync(Guid id) =>
        _context.Users.AnyAsync(user => user.Id == id && user.AccessRole.Key == Permissions.SuperuserRole);

    private Guid? CurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
