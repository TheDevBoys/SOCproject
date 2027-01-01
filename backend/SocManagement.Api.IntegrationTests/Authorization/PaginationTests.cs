using System.Net;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authorization;

public sealed class PaginationTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Theory]
    [InlineData("/api/alerts", 50)]
    [InlineData("/api/audit-log", 100)]
    public async Task HighestPageNumber_ReturnsEmptyPage(string path, int pageSize)
    {
        using var administrator = await SignInAsync(Erim);

        using var response = await administrator.GetAsync($"{path}?page={int.MaxValue}&pageSize={pageSize}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await ApiClient.JsonAsync(response);
        Assert.Empty(page.GetProperty("items").EnumerateArray());
        Assert.Equal(int.MaxValue, page.GetProperty("page").GetInt32());
    }
}
