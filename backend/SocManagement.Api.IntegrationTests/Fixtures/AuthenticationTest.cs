using System.Net;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.Data;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.IntegrationTests.Fixtures;

[Collection(ApiCollection.Name)]
public abstract class AuthenticationTest(SqlServerFixture database) : IAsyncLifetime
{
    private const string EmailMarker = "marker@devboyzTest.com";

    protected AuthApiFactory Api { get; private set; } = null!;

    protected static TestAccount Erim => TestDataSet.Account("Erim");
    protected static TestAccount Nazih => TestDataSet.Account("Nazih");
    protected static TestAccount Yannick => TestDataSet.Account("Yannick");
    protected static TestAccount Boran => TestDataSet.Account("Boran");
    protected static TestAccount Stijn => TestDataSet.Account("Stijn");
    protected static TestAccount Mesto => TestDataSet.Account("Mesto");

    public async Task InitializeAsync()
    {
        await using (var context = database.CreateContext())
        {
            await DatabaseCleaner.CleanAsync(context);
        }

        Api = new AuthApiFactory(database.ConnectionString, ConfigureServices);
        await WithDatabaseAsync(async context =>
        {
            var expected = new SqlConnectionStringBuilder(database.ConnectionString);
            var actual = new SqlConnectionStringBuilder(context.Database.GetConnectionString());
            Assert.Equal((expected.DataSource, expected.InitialCatalog), (actual.DataSource, actual.InitialCatalog));
            await TestDataSeeder.SeedAsync(context, Api.Services);
            return true;
        });
    }

    public async Task DisposeAsync() => await Api.DisposeAsync();

    protected virtual void ConfigureServices(IServiceCollection services)
    {
    }

    protected string CodeFor(TestAccount account) => TotpCodes.At(account.MfaSecret!, Api.Clock.GetUtcNow());

    protected string NextCodeFor(TestAccount account)
    {
        Api.Clock.Advance(TimeSpan.FromSeconds(30));
        return CodeFor(account);
    }

    protected string WrongCodeFor(TestAccount account) => TotpCodes.Wrong(account.MfaSecret!, Api.Clock.GetUtcNow());

    protected async Task<ApiClient> StartMfaAsync(TestAccount account)
    {
        var client = Api.CreateApiClient();
        using var response = await client.LoginAsync(account);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(client.Cookies.ContainsKey(ApiClient.MfaCookie));
        return client;
    }

    protected async Task<ApiClient> SignInAsync(TestAccount account)
    {
        if (account.MfaEnabled)
        {
            var pending = await StartMfaAsync(account);
            using var verified = await pending.VerifyMfaAsync(NextCodeFor(account));
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
            return pending;
        }

        var client = Api.CreateApiClient();
        using var response = await client.LoginAsync(account);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(client.Cookies.ContainsKey(ApiClient.SessionCookie));
        return client;
    }

    protected async Task<string> RequestResetTokenAsync(TestAccount account)
    {
        using var client = Api.CreateApiClient();
        using var response = await client.PostAsync("/api/auth/forgot-password", new { email = account.Email });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await DeliverEmailsAsync();
        return Api.Emails.To(account.Email).Last(email => email.Subject.StartsWith("Reset your")).ResetToken();
    }

    protected async Task DeliverEmailsAsync()
    {
        var delivered = Api.Emails.To(EmailMarker).Count;
        Api.Services.GetRequiredService<IEmailQueue>()
            .EnqueueSecurityNotification(EmailMarker, "Marker", SecurityNotification.MfaReset, DateTime.UtcNow);
        await Api.Emails.WaitForAsync(EmailMarker, delivered + 1);
    }

    protected async Task<T> WithDatabaseAsync<T>(Func<SocDbContext, Task<T>> action)
    {
        using var scope = Api.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<SocDbContext>());
    }

    protected Task<User> UserAsync(TestAccount account) =>
        WithDatabaseAsync(context => context.Users.AsNoTracking().SingleAsync(user => user.Email == account.Email));

    protected Task UpdateUserAsync(TestAccount account, Action<User> change) =>
        WithDatabaseAsync(async context =>
        {
            change(await context.Users.SingleAsync(user => user.Email == account.Email));
            return await context.SaveChangesAsync();
        });

    protected Task<List<UserSession>> SessionsAsync(TestAccount account) =>
        WithDatabaseAsync(context => context.UserSessions.AsNoTracking()
            .Where(session => session.User.Email == account.Email)
            .OrderBy(session => session.CreatedAt).ToListAsync());

    protected Task<List<AuditLog>> AuditAsync(string action) =>
        WithDatabaseAsync(context => context.AuditLogs.AsNoTracking()
            .Where(entry => entry.Action == action).OrderBy(entry => entry.Id).ToListAsync());
}
