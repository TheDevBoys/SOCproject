namespace SocManagement.Api.Auth;

public static class PasswordRules
{
    public const int MinimumLength = 12;
    public const int MaximumLength = 256;
    public const string LengthMessage = "Password must be between 12 and 256 characters long.";
    public const string ReusedMessage = "Your new password must be different from your current password.";

    public static bool IsValid(string? password) =>
        password is { Length: >= MinimumLength and <= MaximumLength } && !string.IsNullOrWhiteSpace(password);
}
