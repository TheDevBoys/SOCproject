namespace SocManagement.Api.Services;

public interface IPasswordResetService
{
    Task RequestAsync(string email, CancellationToken cancellationToken = default);

    Task<PasswordResetTokenState> ValidateAsync(string token, CancellationToken cancellationToken = default);

    Task<PasswordResetOutcome> CompleteAsync(string token, string password, string confirmPassword,
        CancellationToken cancellationToken = default);
}

public enum PasswordResetTokenState
{
    Valid,
    Invalid,
    Expired
}

public enum PasswordResetOutcome
{
    Completed,
    InvalidToken,
    ExpiredToken,
    InvalidPassword,
    ReusedPassword
}
