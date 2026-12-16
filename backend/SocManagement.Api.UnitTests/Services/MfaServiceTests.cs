using OtpNet;
using SocManagement.Api.Services;
using SocManagement.Api.UnitTests.Helpers;
using SocManagement.Api.UnitTests.TestData;

namespace SocManagement.Api.UnitTests.Services;

public class MfaServiceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private readonly MfaService _service = ServiceAt(Now);

    [Theory]
    [MemberData(nameof(Rfc6238Vectors.Sha1), MemberType = typeof(Rfc6238Vectors))]
    public void VerifyCode_AcceptsIndependentRfc6238Vectors(long unixTime, string eightDigitCode)
    {
        var service = ServiceAt(DateTimeOffset.FromUnixTimeSeconds(unixTime));

        Assert.True(service.VerifyCode(Rfc6238Vectors.Secret, eightDigitCode[2..], out var timeStep));
        Assert.Equal(unixTime / 30, timeStep);
    }

    [Theory]
    [MemberData(nameof(Rfc6238Vectors.Sha1), MemberType = typeof(Rfc6238Vectors))]
    public void OtpNet_GeneratesIndependentRfc6238Vectors(long unixTime, string eightDigitCode)
    {
        var totp = new Totp(Base32Encoding.ToBytes(Rfc6238Vectors.Secret), totpSize: 8);

        Assert.Equal(eightDigitCode, totp.ComputeTotp(DateTimeOffset.FromUnixTimeSeconds(unixTime).UtcDateTime));
    }

    [Theory]
    [InlineData(-2, false)]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void VerifyCode_AllowsOnlyOneStepOfClockDrift(int stepOffset, bool accepted)
    {
        var secret = _service.GenerateSecret();
        var code = new Totp(Base32Encoding.ToBytes(secret)).ComputeTotp(Now.AddSeconds(30 * stepOffset).UtcDateTime);

        Assert.Equal(accepted, _service.VerifyCode(secret, code));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("abcdef")]
    public void VerifyCode_RejectsMalformedCodes(string code) =>
        Assert.False(_service.VerifyCode(Rfc6238Vectors.Secret, code));

    [Fact]
    public void VerifyCode_RejectsCodeOfAnotherSecret()
    {
        var code = new Totp(Base32Encoding.ToBytes(Rfc6238Vectors.Secret)).ComputeTotp(Now.UtcDateTime);

        Assert.False(_service.VerifyCode("JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP", code));
    }

    [Fact]
    public void GenerateSecret_ReturnsUnique160BitSecrets()
    {
        var secrets = Enumerable.Range(0, 50).Select(_ => _service.GenerateSecret()).ToList();

        Assert.Equal(50, secrets.Distinct().Count());
        Assert.All(secrets, secret => Assert.Equal(20, Base32Encoding.ToBytes(secret).Length));
    }

    [Fact]
    public void GenerateQrCodeUri_EscapesAccountAndDescribesAlgorithm()
    {
        var uri = _service.GenerateQrCodeUri("a+b&c@devboyzTest.com", "SECRET");

        Assert.Equal("otpauth://totp/SOC%20Management%20System:a%2Bb%26c%40devboyzTest.com?secret=SECRET" +
                     "&issuer=SOC%20Management%20System&algorithm=SHA1&digits=6&period=30", uri);
    }

    private static MfaService ServiceAt(DateTimeOffset time) => new(new FixedTimeProvider(time));
}
