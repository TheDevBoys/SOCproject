using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SocManagement.Api.Auth;
using SocManagement.Api.DTOs;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ITenantService _tenantService;
    private readonly ISessionService _sessionService;
    private readonly IOptionsMonitor<CookieAuthenticationOptions> _cookieOptions;

    public AuthController(
        IAuthService authService,
        ITenantService tenantService,
        ISessionService sessionService,
        IOptionsMonitor<CookieAuthenticationOptions> cookieOptions)
    {
        _authService = authService;
        _tenantService = tenantService;
        _sessionService = sessionService;
        _cookieOptions = cookieOptions;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequestDto request)
    {
        var (response, user) = await _authService.LoginAsync(request);

        if (!response.Success || user == null)
        {
            return Unauthorized(response);
        }

        if (response.RequiresMfa)
        {
            var pending = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())],
                AuthSchemes.MfaPending));

            await HttpContext.SignInAsync(AuthSchemes.MfaPending, pending);
        }
        else
        {
            await SignInSessionAsync(user);
        }

        return Ok(response);
    }
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto request)
    {
        var result = await _authService.ChangePasswordAsync(CurrentUserId(), CurrentSessionId(User), request);

        return result ? Ok() : Unauthorized();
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
    public async Task<IActionResult> VerifyMfa([FromBody] VerifyMfaDto request)
    {
        var user = await _authService.VerifyMfaAsync(CurrentUserId(), request.Code);

        if (user == null)
        {
            return Unauthorized(new { message = "Invalid or expired code" });
        }

        await HttpContext.SignOutAsync(AuthSchemes.MfaPending);
        await SignInSessionAsync(user);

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
        var sessionId = CurrentSessionId(User);

        if (sessionId != Guid.Empty)
        {
            await _sessionService.RevokeAsync(CurrentUserId(), sessionId);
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
            issuedAt,
            expiresAt);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Email, user.Email),
            new(AuthSchemes.SessionIdClaim, session.Id.ToString())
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
