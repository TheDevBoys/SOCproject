using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocManagement.Api.Data;

namespace SocManagement.Api.Auth;

public static class DataProtectionKeys
{
    // Data Protection maakt pas een nieuwe sleutel als de huidige bijna verloopt (90 dagen). Zonder deze stap blijft na het
    // aanzetten van de Key Vault de oude, onversleutelde sleutel dus nog maanden in gebruik. Daarom: is er een versleuteling
    // ingesteld maar nog geen enkele versleutelde sleutel, dan meteen een nieuwe maken. Daarna doet dit niets meer.
    // Geheimen onder de oude sleutel worden bij gebruik opnieuw versleuteld (AuthService.ReadMfaSecretAsync).
    public static async Task EnsureProtectedKeyAsync(IServiceProvider services)
    {
        if (services.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlEncryptor is null)
        {
            return;
        }

        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SocDbContext>();
        if (await context.DataProtectionKeys.AnyAsync(key => key.Xml != null && key.Xml.Contains("<encryptedSecret")))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        services.GetRequiredService<IKeyManager>().CreateNewKey(now, now.AddDays(90));
    }
}
