namespace SocManagement.Api.Services;

public interface IMfaService
{
    string GenerateSecret();

    bool VerifyCode(string secret, string code);

    bool VerifyCode(string secret, string code, out long timeStep);

    string GenerateQrCodeUri(string email, string secret);
}