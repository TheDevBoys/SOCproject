namespace SocManagement.Api.Auth;

public static class RateLimitPolicies
{
    public const string Authentication = "authentication";
    public const string PasswordReset = "password-reset";
    public const string SensitiveAction = "sensitive-action";
    public const string Ingestion = "ingestion";
}
