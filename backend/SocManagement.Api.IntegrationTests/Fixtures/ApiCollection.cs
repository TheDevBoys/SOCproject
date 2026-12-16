namespace SocManagement.Api.IntegrationTests.Fixtures;

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "Authentication API";
}
