using System.Text.Json;
using System.Text.Json.Serialization;
using SocManagement.Api.Enums;

namespace SocManagement.Api.IntegrationTests.TestData;

public sealed record TestDataSet(
    IReadOnlyList<string> Customers,
    IReadOnlyDictionary<string, string[]> RolePermissions,
    IReadOnlyList<TestAccount> Accounts)
{
    public static TestDataSet Current { get; } = Load();

    public static TestAccount Account(string key) => Current.Accounts.Single(account => account.Key == key);

    private static TestDataSet Load()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", "test-accounts.json");
        return JsonSerializer.Deserialize<TestDataSet>(File.ReadAllText(path), options)!;
    }
}

public sealed record TestAccount(
    string Key,
    string Name,
    string Email,
    string Password,
    string Role,
    UserStatus Status,
    bool MfaEnabled,
    string? MfaSecret,
    string? Customer,
    IReadOnlyList<string> DirectPermissions,
    IReadOnlyList<TestCustomerAccess> CustomerAccess);

public sealed record TestCustomerAccess(string Customer, AccessLevel AccessLevel, bool Expired);
