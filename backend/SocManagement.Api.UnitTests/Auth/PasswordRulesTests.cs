using SocManagement.Api.Auth;

namespace SocManagement.Api.UnitTests.Auth;

public class PasswordRulesTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(11, false)]
    [InlineData(12, true)]
    [InlineData(256, true)]
    [InlineData(257, false)]
    public void IsValid_EnforcesLengthBoundaries(int length, bool valid) =>
        Assert.Equal(valid, PasswordRules.IsValid(new string('a', length)));

    [Fact]
    public void IsValid_RejectsNullAndWhitespace()
    {
        Assert.False(PasswordRules.IsValid(null));
        Assert.False(PasswordRules.IsValid(new string(' ', 20)));
    }
}
