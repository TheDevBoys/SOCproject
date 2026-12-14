using Microsoft.AspNetCore.Authentication.Cookies;

namespace SocManagement.Api.Auth;

public static class AuthSchemes
{
    public const string Session = CookieAuthenticationDefaults.AuthenticationScheme;

    public const string MfaPending = "MfaPending";

    public const string SessionIdClaim = "session_id";

    public const string SecurityStampClaim = "security_stamp";
}
