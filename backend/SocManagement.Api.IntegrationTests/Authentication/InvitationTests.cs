using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class InvitationTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Email = "invited@devboyzTest.com";
    private const string Password = "Fictief-Wachtwoord-123";

    [Fact]
    public async Task Invitation_ActivatesAccountOnce()
    {
        using var administrator = await SignInAsync(Erim);
        using var invited = await InviteAsync(administrator);
        var token = Token();
        using var visitor = Api.CreateApiClient();
        using var earlyLogin = await visitor.LoginAsync(Email, Password);

        using var valid = await ValidateAsync(visitor, token);
        using var accepted = await AcceptAsync(visitor, token, Password);
        using var acceptedAgain = await AcceptAsync(visitor, token, "Ander-Wachtwoord-456");
        using var validAgain = await ValidateAsync(visitor, token);
        using var login = await visitor.LoginAsync(Email, Password);

        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        Assert.DoesNotContain(token, await invited.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, earlyLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.Equal(Email, (await ApiClient.JsonAsync(valid)).GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, acceptedAgain.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, validAgain.StatusCode);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.True(visitor.Cookies.ContainsKey(ApiClient.MfaCookie));
        Assert.False(visitor.Cookies.ContainsKey(ApiClient.SessionCookie));
        Assert.Single(await AuditAsync(AuditActions.UserInvited));
        Assert.Single(await AuditAsync(AuditActions.InvitationAccepted));
    }

    [Fact]
    public async Task InvitationToken_IsStoredAsHash()
    {
        using var administrator = await SignInAsync(Erim);
        using var invited = await InviteAsync(administrator);
        var token = Token();

        var stored = await WithDatabaseAsync(context => context.UserInvitations.AsNoTracking().SingleAsync());

        Assert.NotEqual(token, stored.TokenHash);
        Assert.InRange(stored.ExpiresAt - stored.CreatedAt, TimeSpan.FromHours(23.9), TimeSpan.FromHours(24.1));
    }

    [Fact]
    public async Task ExpiredInvitation_CannotBeUsed()
    {
        using var administrator = await SignInAsync(Erim);
        using var invited = await InviteAsync(administrator);
        await WithDatabaseAsync(context => context.UserInvitations.ExecuteUpdateAsync(set =>
            set.SetProperty(i => i.ExpiresAt, DateTime.UtcNow.AddMinutes(-1))));
        using var visitor = Api.CreateApiClient();

        using var valid = await ValidateAsync(visitor, Token());
        using var accepted = await AcceptAsync(visitor, Token(), Password);

        Assert.Equal(HttpStatusCode.BadRequest, valid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, accepted.StatusCode);
        Assert.Equal(UserStatus.Invited, await StatusAsync());
    }

    [Theory]
    [InlineData("kort")]
    [InlineData("            ")]
    [InlineData(null)]
    public async Task InvalidPassword_LeavesInvitationUsable(string? password)
    {
        using var administrator = await SignInAsync(Erim);
        using var invited = await InviteAsync(administrator);
        using var visitor = Api.CreateApiClient();

        using var rejected = await AcceptAsync(visitor, Token(), password ?? new string('a', PasswordRules.MaximumLength + 1));
        using var accepted = await AcceptAsync(visitor, Token(), Password);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    public async Task MissingOrUnknownToken_IsRejected(string token)
    {
        using var visitor = Api.CreateApiClient();

        using var valid = await ValidateAsync(visitor, token);
        using var accepted = await AcceptAsync(visitor, token, Password);

        Assert.Equal(HttpStatusCode.BadRequest, valid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, accepted.StatusCode);
    }

    [Fact]
    public async Task ConcurrentAcceptance_SucceedsOnce()
    {
        using var administrator = await SignInAsync(Erim);
        using var invited = await InviteAsync(administrator);
        var token = Token();
        var clients = Enumerable.Range(0, 5).Select(_ => Api.CreateApiClient()).ToArray();

        var responses = await Task.WhenAll(clients.Select((client, index) => AcceptAsync(client, token, $"{Password}-{index}")));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(4, responses.Count(response => response.StatusCode == HttpStatusCode.BadRequest));
        Assert.Single(await AuditAsync(AuditActions.InvitationAccepted));
    }

    [Fact]
    public async Task InvalidInvitations_AreRejected()
    {
        var beta = await WithDatabaseAsync(context => context.Customers.Where(c => c.Name == "Test Care Beta").Select(c => c.Id).SingleAsync());
        using var administrator = await SignInAsync(Erim);

        foreach (var (name, body, expected) in new (string, object, HttpStatusCode)[]
                 {
                     ("onbekende rol", new { name = "x", email = Email, role = "Unknown" }, HttpStatusCode.BadRequest),
                     ("bestaand adres", new { name = "x", email = Boran.Email, role = "Tier1" }, HttpStatusCode.Conflict),
                     ("klant zonder klant", new { name = "x", email = Email, role = "Customer" }, HttpStatusCode.BadRequest),
                     ("medewerker met klant", new { name = "x", email = Email, role = "Tier1", customerId = beta }, HttpStatusCode.BadRequest),
                     ("lege naam", new { name = "   ", email = Email, role = "Tier1" }, HttpStatusCode.BadRequest),
                     ("ongeldig adres", new { name = "x", email = "geen-adres", role = "Tier1" }, HttpStatusCode.BadRequest)
                 })
        {
            using var response = await administrator.PostAsync("/api/invitations", body);
            Assert.Equal((name, expected), (name, response.StatusCode));
        }

        Assert.Equal(0, await WithDatabaseAsync(context => context.UserInvitations.CountAsync()));
    }

    [Theory]
    [InlineData("Superuser")]
    [InlineData("Tier2")]
    [InlineData("AccountManager")]
    public async Task AccountManager_CannotInviteHigherRole(string role)
    {
        using var manager = await SignInAsync(Stijn);

        using var response = await manager.PostAsync("/api/invitations", new { name = "x", email = Email, role });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(await WithDatabaseAsync(context => context.Users.AnyAsync(u => u.Email == Email)));
    }

    private static Task<HttpResponseMessage> InviteAsync(ApiClient client) =>
        client.PostAsync("/api/invitations", new { name = "Invited", email = Email, role = "Tier1" });

    private static Task<HttpResponseMessage> ValidateAsync(ApiClient client, string token) =>
        client.GetAsync($"/api/invitations/validate?token={token}");

    private static Task<HttpResponseMessage> AcceptAsync(ApiClient client, string token, string password) =>
        client.PostAsync("/api/invitations/accept", new { token, password });

    private string Token() => Regex.Match(Assert.Single(Api.Emails.To(Email)).Html, @"/invite/accept\?token=([A-F0-9]+)").Groups[1].Value;

    private Task<UserStatus> StatusAsync() =>
        WithDatabaseAsync(context => context.Users.Where(u => u.Email == Email).Select(u => u.Status).SingleAsync());
}
