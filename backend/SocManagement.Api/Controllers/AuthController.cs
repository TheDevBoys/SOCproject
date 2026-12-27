using System.Diagnostics;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using SocManagement.Api.Auth;
using SocManagement.Api.DTOs;
using SocManagement.Api.DTOs.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private const string GenericResetMessage =
        "If an account with this email address can reset its password, we have sent a reset link. The link expires in 15 minutes.";

    private readonly IAuthService _authService;
    private readonly ITenantService _tenantService;
    private readonly ISessionService _sessionService;
    private readonly IPasswordResetService _passwordResetService;
    private readonly IAuditService _audit;
    private readonly IOptionsMonitor<CookieAuthenticationOptions> _cookieOptions;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        IAuthService authService,
        ITenantService tenantService,
        ISessionService sessionService,
        IPasswordResetService passwordResetService,
        IAuditService audit,
        IOptionsMonitor<CookieAuthenticationOptions> cookieOptions,
        ILogger<AuthController> logger)
    {
        _authService = authService;
        _tenantService = tenantService;
        _sessionService = sessionService;
        _passwordResetService = passwordResetService;
        _audit = audit;
        _cookieOptions = cookieOptions;
        _logger = logger;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    public async Task<IActionResult> Login([FromBody] LoginRequestDto request)
    {
        var (response, user) = await _authService.LoginAsync(request);

        if (!response.Success || user == null)
        {
            return Unauthorized(response);
        }

        await HttpContext.SignOutAsync(AuthSchemes.MfaPending);

        if (response.RequiresMfa)
        {
            var pending = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new Claim(AuthSchemes.SecurityStampClaim, user.SecurityStamp)
                ],
                AuthSchemes.MfaPending));

            await HttpContext.SignInAsync(AuthSchemes.MfaPending, pending);
        }
        else
        {
            await SignInSessionAsync(user);
            await _authService.AuditSignInAsync(user);
        }

        return Ok(response);
    }

    [HttpPost("change-password")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.SensitiveAction)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto request)
    {
        var sessionId = CurrentSessionId(User);
        var result = await _authService.ChangePasswordAsync(CurrentUserId(), sessionId, request);

        if (result.InvalidRequest)
        {
            return BadRequest(new { message = $"The new passwords must match. {PasswordRules.LengthMessage}" });
        }

        if (result.PasswordReused)
        {
            return BadRequest(new { message = PasswordRules.ReusedMessage });
        }

        if (!result.Succeeded)
        {
            return Unauthorized();
        }

        var current = await HttpContext.AuthenticateAsync(AuthSchemes.Session);
        if (current.Succeeded && current.Principal?.Identity is ClaimsIdentity identity && current.Properties is not null)
        {
            var claims = identity.Claims
                .Where(claim => claim.Type != AuthSchemes.SecurityStampClaim)
                .Append(new Claim(AuthSchemes.SecurityStampClaim, result.SecurityStamp!));
            await HttpContext.SignInAsync(AuthSchemes.Session,
                new ClaimsPrincipal(new ClaimsIdentity(claims, AuthSchemes.Session)), current.Properties);
        }

        return Ok();
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PasswordReset)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto request, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var minimumDuration = TimeSpan.FromMilliseconds(750 + RandomNumberGenerator.GetInt32(0, 101));

        try
        {
            await _passwordResetService.RequestAsync(request.Email, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError("Password reset request failed: {ExceptionType}", exception.GetType().Name);
        }

        var remainingDelay = minimumDuration - stopwatch.Elapsed;
        if (remainingDelay > TimeSpan.Zero)
        {
            await Task.Delay(remainingDelay, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();

        return Ok(new { message = GenericResetMessage });
    }

    [HttpPost("reset-password/validate")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    public async Task<IActionResult> ValidateResetToken([FromBody] ValidateResetTokenDto request, CancellationToken cancellationToken)
    {
        var state = await _passwordResetService.ValidateAsync(request.Token, cancellationToken);

        return Ok(new { state = state.ToString() });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PasswordReset)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto request, CancellationToken cancellationToken)
    {
        var outcome = await _passwordResetService.CompleteAsync(request.Token, request.Password, request.ConfirmPassword, cancellationToken);

        return outcome switch
        {
            PasswordResetOutcome.Completed => Ok(new { message = "Your password has been reset. Sign in with your new password." }),
            PasswordResetOutcome.InvalidPassword => BadRequest(new { message = $"The passwords must match. {PasswordRules.LengthMessage}" }),
            PasswordResetOutcome.ReusedPassword => BadRequest(new { message = PasswordRules.ReusedMessage }),
            PasswordResetOutcome.ExpiredToken => BadRequest(new { message = "This reset link has expired. Request a new one.", state = "Expired" }),
            _ => BadRequest(new { message = "This reset link is invalid or has already been used.", state = "Invalid" })
        };
    }

    [HttpGet("mfa/setup")]
    [Authorize(AuthenticationSchemes = AuthSchemes.MfaPending)]
    public async Task<ActionResult<MfaSetupResponseDto>> GetMfaSetup()
    {
        var setup = await _authService.GetMfaSetupAsync(CurrentUserId());

        return setup == null ? Unauthorized() : Ok(setup);
    }

    [HttpPost("mfa/verify")]
    [Authorize(AuthenticationSchemes = AuthSchemes.MfaPending)]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    public async Task<IActionResult> VerifyMfa([FromBody] VerifyMfaDto request)
    {
        var user = await _authService.VerifyMfaAsync(CurrentUserId(), request.Code);

        if (user == null)
        {
            return Unauthorized(new { message = "Invalid or expired code" });
        }

        await HttpContext.SignOutAsync(AuthSchemes.MfaPending);
        await SignInSessionAsync(user);
        await _authService.AuditSignInAsync(user);

        return Ok(new { success = true });
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<CurrentUserDto>> Me()
    {
        var user = await _authService.GetUserAsync(CurrentUserId());

        if (user == null)
        {
            await HttpContext.SignOutAsync(AuthSchemes.Session);
            return Unauthorized();
        }

        return Ok(new CurrentUserDto
        {
            Id = user.Id,
            Name = user.Name,
            Email = user.Email,
            Role = user.AccessRole.Key,
            RoleId = user.RoleId,
            RoleName = user.AccessRole.Name,
            Permissions = Permissions.ForUser(user),
            CustomerAccessCount = user.CustomerId.HasValue
                ? 1
                : (await _tenantService.GetAllowedCustomerIdsAsync(user.Id)).Count,
            MfaEnabled = user.MfaEnabled
        });
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout()
    {
        var authenticated = await HttpContext.AuthenticateAsync(AuthSchemes.Session);
        var principal = authenticated.Succeeded ? authenticated.Principal : null;
        var sessionId = CurrentSessionId(principal);

        if (sessionId != Guid.Empty &&
            Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) &&
            await _sessionService.RevokeAsync(userId, sessionId))
        {
            HttpContext.User = principal!;
            await _audit.WriteAsync(new AuditEvent(AuditCategory.Authentication, AuditActions.Logout)
            {
                TargetType = AuditTargets.Session,
                TargetId = sessionId.ToString()
            });
        }

        await HttpContext.SignOutAsync(AuthSchemes.Session);
        await HttpContext.SignOutAsync(AuthSchemes.MfaPending);

        return NoContent();
    }

    private async Task SignInSessionAsync(User user)
    {
        var previous = await HttpContext.AuthenticateAsync(AuthSchemes.Session);
        var previousSessionId = CurrentSessionId(previous.Principal);

        if (previousSessionId != Guid.Empty &&
            Guid.TryParse(previous.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var previousUserId))
        {
            await _sessionService.RevokeAsync(previousUserId, previousSessionId);
        }

        var issuedAt = DateTime.UtcNow;
        var expiresAt = issuedAt.Add(_cookieOptions.Get(AuthSchemes.Session).ExpireTimeSpan);
        var session = await _sessionService.CreateAsync(
            user.Id,
            Request.Headers.UserAgent.ToString(),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            HttpContext.Items[NetlifyProxyMiddleware.CountryItem] as string,
            issuedAt,
            expiresAt);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Email, user.Email),
            new(AuthSchemes.SessionIdClaim, session.Id.ToString()),
            new(AuthSchemes.SecurityStampClaim, user.SecurityStamp)
        };

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, AuthSchemes.Session));

        await HttpContext.SignInAsync(AuthSchemes.Session, principal, new AuthenticationProperties
        {
            IssuedUtc = issuedAt,
            ExpiresUtc = expiresAt
        });
    }

    private Guid CurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    private static Guid CurrentSessionId(ClaimsPrincipal? principal) =>
        Guid.TryParse(principal?.FindFirstValue(AuthSchemes.SessionIdClaim), out var id) ? id : Guid.Empty;
}
