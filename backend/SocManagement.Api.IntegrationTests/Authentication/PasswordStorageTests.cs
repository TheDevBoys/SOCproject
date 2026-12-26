using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authentication;

// Gevoelige gegevens versleuteld opslaan (#79), scenario "wachtwoorden zijn gehasht":
// op elke plek waar een wachtwoord wordt opgeslagen, staat in de database alleen een hash met salt.
// Het scenario voor 2FA-geheimen staat in MfaTests.
public sealed class PasswordStorageTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Password = "Fictief-Opslag-Wachtwoord-1";

    [Fact]
    public async Task CreatedUser_HasOnlyAHash()
    {
        using var administrator = await SignInAsync(Erim);

        using var response = await administrator.PostAsync("/api/users",
            new { name = "Nieuwe Analist", email = "nieuw@devboyzTest.com", password = Password, role = "Tier1" });

        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}");
        await AssertOnlyHashStoredAsync("nieuw@devboyzTest.com");
    }

    [Fact]
    public async Task AcceptedInvitation_HasOnlyAHash()
    {
        using var administrator = await SignInAsync(Erim);
        using var invited = await administrator.PostAsync("/api/invitations",
            new { name = "Uitgenodigd", email = "uitgenodigd@devboyzTest.com", role = "Tier1" });
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        var email = Assert.Single(Api.Emails.To("uitgenodigd@devboyzTest.com"));
        var token = Regex.Match(email.Html, "invite/accept\\?token=([0-9A-Fa-f]+)").Groups[1].Value;

        using var accepted = await Api.CreateApiClient().PostAsync("/api/invitations/accept", new { token, password = Password });

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await AssertOnlyHashStoredAsync("uitgenodigd@devboyzTest.com");
    }

    [Fact]
    public async Task ChangedPassword_HasOnlyAHash()
    {
        using var client = await SignInAsync(Stijn);

        using var response = await client.PostAsync("/api/auth/change-password",
            new { currentPassword = Stijn.Password, newPassword = Password, confirmNewPassword = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertOnlyHashStoredAsync(Stijn.Email);
    }

    [Fact]
    public async Task ResetPassword_HasOnlyAHash()
    {
        var token = await RequestResetTokenAsync(Stijn);

        using var response = await Api.CreateApiClient().PostAsync("/api/auth/reset-password",
            new { token, password = Password, confirmPassword = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertOnlyHashStoredAsync(Stijn.Email);
    }

    // Met salt: hetzelfde wachtwoord geeft per gebruiker een andere hash, dus een gelekte hash verraadt niets over anderen.
    [Fact]
    public async Task SamePassword_GivesADifferentHashPerUser()
    {
        using var administrator = await SignInAsync(Erim);
        foreach (var email in new[] { "een@devboyzTest.com", "twee@devboyzTest.com" })
        {
            using var response = await administrator.PostAsync("/api/users",
                new { name = "Analist", email, password = Password, role = "Tier1" });
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}");
        }

        var hashes = await WithDatabaseAsync(context => context.Users
            .Where(user => user.Email == "een@devboyzTest.com" || user.Email == "twee@devboyzTest.com")
            .Select(user => user.PasswordHash).ToListAsync());

        Assert.Equal(2, hashes.Distinct().Count());
    }

    private async Task AssertOnlyHashStoredAsync(string email)
    {
        var user = await WithDatabaseAsync(context => context.Users.AsNoTracking().SingleAsync(user => user.Email == email));
        using var scope = Api.Services.CreateScope();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

        Assert.DoesNotContain(Password, user.PasswordHash);
        // Versie 3 van ASP.NET Core Identity: PBKDF2 met een eigen salt per wachtwoord.
        Assert.Equal(0x01, Convert.FromBase64String(user.PasswordHash)[0]);
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(user, user.PasswordHash, Password));
    }
}
