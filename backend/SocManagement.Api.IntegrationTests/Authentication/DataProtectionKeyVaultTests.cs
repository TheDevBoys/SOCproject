using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SocManagement.Api.Data;
using SocManagement.Api.IntegrationTests.Fixtures;

namespace SocManagement.Api.IntegrationTests.Authentication;

// De sleutels die de MFA-geheimen versleutelen, worden in Azure zelf versleuteld met een Key Vault-sleutel (vervolg op #79).
// De Key Vault zelf wordt pas aangesproken als er een sleutel wordt gemaakt of gelezen, dus de koppeling kan zonder Azure
// getest worden. Voor het maken van een sleutel gebruiken we een nep-versleuteling in een eigen database.
[Collection(ApiCollection.Name)]
public sealed class DataProtectionKeyVaultTests(SqlServerFixture database) : IAsyncLifetime
{
    private readonly string _connectionString = new SqlConnectionStringBuilder(database.ConnectionString)
    {
        InitialCatalog = $"Keys{Guid.NewGuid():N}"
    }.ConnectionString;

    public async Task InitializeAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task WithKeyVaultKey_KeysAreProtectedByTheKeyVault()
    {
        // Er is al een versleutelde sleutel, dus opstarten hoeft de (fictieve) kluis niet aan te spreken.
        await using (var context = CreateContext())
        {
            context.DataProtectionKeys.Add(new() { FriendlyName = "al-versleuteld", Xml = "<key><encryptedSecret /></key>" });
            await context.SaveChangesAsync();
        }

        await using var api = new AuthApiFactory(_connectionString).WithWebHostBuilder(builder =>
            builder.UseSetting("DataProtection:KeyVaultKeyId", "https://fictieve-kluis.vault.azure.net/keys/dataprotection"));

        var encryptor = api.Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlEncryptor;

        Assert.NotNull(encryptor);
        Assert.Contains("AzureKeyVault", encryptor.GetType().Name);
    }

    [Fact]
    public async Task WithoutKeyVaultKey_NothingChanges()
    {
        await using var api = new AuthApiFactory(_connectionString);

        Assert.Null(api.Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlEncryptor);
        Assert.False(await AnyProtectedKeyAsync());
    }

    // Een bestaande, onversleutelde sleutel (zoals nu in productie) mag niet nog maanden de standaard blijven.
    [Fact]
    public async Task WithEncryption_StartupCreatesOneProtectedKey()
    {
        await StartAsync(encrypted: false);
        var plainKeys = await KeyCountAsync();

        await StartAsync(encrypted: true);
        await StartAsync(encrypted: true);

        Assert.Equal(plainKeys + 1, await KeyCountAsync());
        Assert.True(await AnyProtectedKeyAsync());
    }

    private async Task StartAsync(bool encrypted)
    {
        await using var api = new AuthApiFactory(_connectionString, services =>
        {
            if (encrypted) services.Configure<KeyManagementOptions>(options => options.XmlEncryptor = new FakeEncryptor());
        });
        // Een beveiligde waarde maken dwingt een sleutel af, net als de eerste login na een deploy.
        api.Services.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>()
            .CreateProtector("test").Protect([1]);
    }

    private async Task<int> KeyCountAsync()
    {
        await using var context = CreateContext();
        return await context.DataProtectionKeys.CountAsync();
    }

    private async Task<bool> AnyProtectedKeyAsync()
    {
        await using var context = CreateContext();
        return await context.DataProtectionKeys.AnyAsync(key => key.Xml!.Contains("<encryptedSecret"));
    }

    private SocDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SocDbContext>().UseSqlServer(_connectionString).Options);

    // Nep-versleuteling: verpakt de sleutel alleen, zodat te zien is dat er een versleutelde sleutel is opgeslagen.
    private sealed class FakeEncryptor : IXmlEncryptor
    {
        public EncryptedXmlInfo Encrypt(XElement plaintextElement) =>
            new(new XElement("fake", plaintextElement), typeof(FakeDecryptor));
    }

    public sealed class FakeDecryptor : IXmlDecryptor
    {
        public XElement Decrypt(XElement encryptedElement) => encryptedElement.Elements().Single();
    }
}
