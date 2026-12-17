using OtpNet;

namespace SocManagement.Api.Services;

public class MfaService : IMfaService
{
    private readonly TimeProvider _timeProvider;

    public MfaService(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public string GenerateSecret()
    {
        var secret = KeyGeneration.GenerateRandomKey(20);

        return Base32Encoding.ToString(secret);
    }

    public bool VerifyCode(string secret, string code) => VerifyCode(secret, code, out _);

    public bool VerifyCode(string secret, string code, out long timeStep)
    {
        var secretBytes = Base32Encoding.ToBytes(secret);

        var totp = new Totp(secretBytes);

        return totp.VerifyTotp(
            _timeProvider.GetUtcNow().UtcDateTime,
            code,
            out timeStep,
            new VerificationWindow(
                previous: 1,
                future: 1
            )
        );
    }

    public string GenerateQrCodeUri(
        string email,
        string secret)
    {
        var issuer = "SOC Management System";

        return $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(email)}" +
               $"?secret={Uri.EscapeDataString(secret)}" +
               $"&issuer={Uri.EscapeDataString(issuer)}" +
               "&algorithm=SHA1&digits=6&period=30";
    }
}