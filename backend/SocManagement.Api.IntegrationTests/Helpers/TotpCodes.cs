using OtpNet;

namespace SocManagement.Api.IntegrationTests.Helpers;

public static class TotpCodes
{
    public static string At(string secret, DateTimeOffset time) =>
        new Totp(Base32Encoding.ToBytes(secret)).ComputeTotp(time.UtcDateTime);

    public static string Wrong(string secret, DateTimeOffset time)
    {
        var nearby = Enumerable.Range(-5, 11).Select(step => At(secret, time.AddSeconds(30 * step))).ToHashSet();
        return Enumerable.Range(0, 1_000_000).Select(value => value.ToString("D6")).First(code => !nearby.Contains(code));
    }
}
