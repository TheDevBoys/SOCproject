using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocManagement.Api.Auth;
using SocManagement.Api.DTOs.Auth;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

[ApiController]
[Route("api/auth/sessions")]
[Authorize(AuthenticationSchemes = AuthSchemes.Session)]
public class SessionsController : ControllerBase
{
    private readonly ISessionService _sessionService;

    public SessionsController(ISessionService sessionService)
    {
        _sessionService = sessionService;
    }

    [HttpGet]
    public async Task<ActionResult<List<UserSessionDto>>> GetSessions(CancellationToken cancellationToken)
    {
        return Ok(await _sessionService.GetActiveSessionsAsync(CurrentUserId(), CurrentSessionId(), cancellationToken));
    }

    [HttpDelete("others")]
    public async Task<IActionResult> RevokeOtherSessions(CancellationToken cancellationToken)
    {
        await _sessionService.RevokeOthersAsync(CurrentUserId(), CurrentSessionId(), cancellationToken);

        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> RevokeSession(Guid id, CancellationToken cancellationToken)
    {
        if (!await _sessionService.RevokeAsync(CurrentUserId(), id, cancellationToken))
        {
            return NotFound(new { message = "Session not found." });
        }

        if (id == CurrentSessionId())
        {
            await HttpContext.SignOutAsync(AuthSchemes.Session);
        }

        return NoContent();
    }

    private Guid CurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    private Guid CurrentSessionId() =>
        Guid.TryParse(User.FindFirstValue(AuthSchemes.SessionIdClaim), out var id) ? id : Guid.Empty;
}
