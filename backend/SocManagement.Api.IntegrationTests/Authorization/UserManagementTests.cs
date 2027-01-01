using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Authorization;

public sealed class UserManagementTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string NewEmail = "new.user@devboyzTest.com";
    private const string NewPassword = "Fictief-Wachtwoord-123";

    [Fact]
    public async Task CreateUser_ValidatesRoleEmailAndCustomer()
    {
        var beta = await CustomerIdAsync("Test Care Beta");
        using var administrator = await SignInAsync(Erim);
        Task<HttpResponseMessage> CreateAsync(string email, string role, int? customerId = null) =>
            administrator.PostAsync("/api/users", new { name = "New user", email, password = NewPassword, role, customerId });

        using var unknownRole = await CreateAsync(NewEmail, "Unknown");
        using var takenEmail = await CreateAsync(Boran.Email, "Tier1");
        using var customerWithoutLink = await CreateAsync(NewEmail, "Customer");
        using var employeeWithLink = await CreateAsync(NewEmail, "Tier1", beta);
        using var created = await CreateAsync(NewEmail, "Customer", beta);

        Assert.Equal(HttpStatusCode.BadRequest, unknownRole.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, takenEmail.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, customerWithoutLink.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, employeeWithLink.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.DoesNotContain(NewPassword, await created.Content.ReadAsStringAsync());
        var user = await WithDatabaseAsync(context => context.Users.AsNoTracking().SingleAsync(u => u.Email == NewEmail));
        Assert.Equal((beta, true, UserStatus.Active), (user.CustomerId, user.MfaEnabled, user.Status));
        Assert.NotEqual(NewPassword, user.PasswordHash);
    }

    [Fact]
    public async Task ChangedEmail_EndsSessionsAndResetLinks()
    {
        var token = await RequestResetTokenAsync(Boran);
        using var analyst = await SignInAsync(Boran);
        using var administrator = await SignInAsync(Erim);
        var user = await UserAsync(Boran);

        using var changed = await administrator.PutAsync($"/api/users/{user.Id}", new { email = NewEmail, name = "  Renamed  " });
        using var session = await analyst.MeAsync();
        using var anonymous = Api.CreateApiClient();
        using var reset = await anonymous.PostAsync("/api/auth/reset-password", new { token, password = NewPassword });

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, session.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, reset.StatusCode);
        var stored = await WithDatabaseAsync(context => context.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id));
        Assert.Equal((NewEmail, "Renamed"), (stored.Email, stored.Name));
        Assert.Equal("Changed: email, name", Assert.Single(await AuditAsync(AuditActions.UserUpdated)).Details);
    }

    [Fact]
    public async Task InvalidUpdates_AreRejected()
    {
        var beta = await CustomerIdAsync("Test Care Beta");
        var boran = await UserAsync(Boran);
        var erim = await UserAsync(Erim);
        using var administrator = await SignInAsync(Erim);

        foreach (var (name, id, body, expected) in new (string, Guid, object, HttpStatusCode)[]
                 {
                     ("onbekende gebruiker", Guid.NewGuid(), new { email = NewEmail }, HttpStatusCode.NotFound),
                     ("bezet adres", boran.Id, new { email = Stijn.Email }, HttpStatusCode.Conflict),
                     ("onbekende rol", boran.Id, new { email = boran.Email, role = "Unknown" }, HttpStatusCode.BadRequest),
                     ("lege naam", boran.Id, new { email = boran.Email, name = "   " }, HttpStatusCode.BadRequest),
                     ("klant bij medewerker", boran.Id, new { email = boran.Email, role = "Tier2", customerId = beta }, HttpStatusCode.BadRequest),
                     ("klantrol met klanttoegang", boran.Id, new { email = boran.Email, role = "Customer", customerId = beta }, HttpStatusCode.Conflict),
                     ("eigen Superuser-rol weg", erim.Id, new { email = erim.Email, role = "Tier1" }, HttpStatusCode.Forbidden)
                 })
        {
            using var response = await administrator.PutAsync($"/api/users/{id}", body);
            Assert.Equal((name, expected), (name, response.StatusCode));
        }

        Assert.Equal((boran.RoleId, boran.Name, erim.RoleId), ((await UserAsync(Boran)).RoleId, (await UserAsync(Boran)).Name, (await UserAsync(Erim)).RoleId));
    }

    [Fact]
    public async Task DeleteUser_ProtectsOwnAccountSuperusersAndHistory()
    {
        var boran = await UserAsync(Boran);
        await WithDatabaseAsync(async context =>
        {
            context.Tickets.Add(new Ticket
            {
                Title = "Testticket", Description = "Testticket", Status = TicketStatuses.New, Priority = "Low", CreatedAt = DateTime.UtcNow,
                CustomerId = await context.Customers.Select(c => c.Id).FirstAsync(), AssignedUserId = boran.Id
            });
            return await context.SaveChangesAsync();
        });
        using var administrator = await SignInAsync(Erim);
        async Task<HttpStatusCode> DeleteAsync(Guid id)
        {
            using var response = await administrator.DeleteAsync($"/api/users/{id}");
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.BadRequest, await DeleteAsync((await UserAsync(Erim)).Id));
        Assert.Equal(HttpStatusCode.Forbidden, await DeleteAsync((await UserAsync(Nazih)).Id));
        Assert.Equal(HttpStatusCode.Conflict, await DeleteAsync(boran.Id));
        Assert.Equal(HttpStatusCode.NotFound, await DeleteAsync(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.NoContent, await DeleteAsync((await UserAsync(Yannick)).Id));
        Assert.Equal(TestData.TestDataSet.Current.Accounts.Count - 1, await WithDatabaseAsync(context => context.Users.CountAsync()));
        Assert.Single(await AuditAsync(AuditActions.UserDeleted));
    }

    [Fact]
    public async Task UserStatus_CanBeChangedExceptForProtectedAccounts()
    {
        var invited = await WithDatabaseAsync(async context =>
        {
            var user = new User
            {
                Id = Guid.NewGuid(), Name = "Invited", Email = NewEmail, PasswordHash = string.Empty, Status = UserStatus.Invited, MfaEnabled = true,
                AccessRole = await context.Roles.SingleAsync(r => r.Key == "Tier1")
            };
            context.Users.Add(user);
            await context.SaveChangesAsync();
            return user.Id;
        });
        var boran = (await UserAsync(Boran)).Id;
        using var analyst = await SignInAsync(Boran);
        using var administrator = await SignInAsync(Erim);
        async Task<HttpStatusCode> SetAsync(Guid id, string status)
        {
            using var response = await administrator.PutAsync($"/api/users/{id}/status", new { status });
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.BadRequest, await SetAsync((await UserAsync(Erim)).Id, "Inactive"));
        Assert.Equal(HttpStatusCode.Forbidden, await SetAsync((await UserAsync(Nazih)).Id, "Inactive"));
        Assert.Equal(HttpStatusCode.NotFound, await SetAsync(Guid.NewGuid(), "Inactive"));
        Assert.Equal(HttpStatusCode.Conflict, await SetAsync(invited, "Active"));
        Assert.Equal(HttpStatusCode.BadRequest, await SetAsync(boran, "Invited"));
        Assert.Equal(HttpStatusCode.NoContent, await SetAsync(boran, "Inactive"));
        using var ended = await analyst.MeAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, ended.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await SetAsync(boran, "Active"));
        Assert.Equal(HttpStatusCode.NoContent, await SetAsync(boran, "Active"));
        Assert.Single(await AuditAsync(AuditActions.UserActivated));
    }

    private Task<int> CustomerIdAsync(string name) =>
        WithDatabaseAsync(context => context.Customers.Where(c => c.Name == name).Select(c => c.Id).SingleAsync());
}
