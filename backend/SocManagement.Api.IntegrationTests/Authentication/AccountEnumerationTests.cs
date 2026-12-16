using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class AccountEnumerationTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private readonly CountingPasswordHasher _hasher = new();

    protected override void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<IPasswordHasher<User>>(_hasher);

    [Fact]
    public async Task Login_PerformsEqualPasswordWorkForEveryAccountState()
    {
        await UpdateUserAsync(Boran, user => user.Status = UserStatus.Inactive);
        await UpdateUserAsync(Yannick, user =>
        {
            user.Status = UserStatus.Invited;
            user.PasswordHash = string.Empty;
        });
        await UpdateUserAsync(Mesto, user => user.LockedUntil = DateTime.UtcNow.AddMinutes(10));

        foreach (var email in new[] { Stijn.Email, "unknown@devboyzTest.com", Boran.Email, Yannick.Email, Mesto.Email })
        {
            using var client = Api.CreateApiClient();
            var before = _hasher.Verifications;
            using var response = await client.LoginAsync(email, "Wrong-password-123");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal((email, 1), (email, _hasher.Verifications - before));
        }
    }

    private sealed class CountingPasswordHasher : PasswordHasher<User>
    {
        public int Verifications { get; private set; }

        public override PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword)
        {
            Assert.NotEmpty(hashedPassword);
            Verifications++;
            return base.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
