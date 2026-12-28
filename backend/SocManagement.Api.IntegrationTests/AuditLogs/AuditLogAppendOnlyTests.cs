using System.Net;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.IntegrationTests.Fixtures;

namespace SocManagement.Api.IntegrationTests.AuditLogs;

public sealed class AuditLogAppendOnlyTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Theory]
    [InlineData("DELETE FROM AuditLogs")]
    [InlineData("UPDATE AuditLogs SET ActorName = 'Someone else'")]
    [InlineData("UPDATE AuditLogs SET Success = 0")]
    [InlineData("UPDATE AuditLogs SET ActorId = NULL")]
    [InlineData("UPDATE AuditLogs SET ActorId = (SELECT TOP 1 Id FROM Users WHERE Id <> ActorId)")]
    public async Task ChangingOrDeletingEntries_IsRefusedByTheDatabase(string sql)
    {
        using var administrator = await SignInAsync(Erim);
        var before = await AuditAsync(AuditActions.LoginSuccessful);

        var error = await Assert.ThrowsAsync<SqlException>(() => WithDatabaseAsync(context => context.Database.ExecuteSqlRawAsync(sql)));

        Assert.Equal(51000, error.Number);
        Assert.NotEmpty(before);
        Assert.Equivalent(before, await AuditAsync(AuditActions.LoginSuccessful), strict: true);
    }

    [Fact]
    public async Task DeletingAUser_KeepsTheirEntriesWithTheirName()
    {
        using var analyst = await SignInAsync(Boran);
        using var administrator = await SignInAsync(Erim);
        var user = await UserAsync(Boran);

        using var response = await administrator.SendAsync(HttpMethod.Delete, $"/api/users/{user.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var entry = Assert.Single(await AuditAsync(AuditActions.LoginSuccessful), e => e.ActorName == user.Name);
        Assert.Null(entry.ActorId);
    }
}
