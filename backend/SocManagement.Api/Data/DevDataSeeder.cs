using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;

namespace SocManagement.Api.Data;

// Vult de database met mock data zodat de frontend iets te tonen heeft.
// Draait alleen in Development (zie Program.cs), nooit in productie.
// Idempotent: je kunt de API zo vaak starten als je wilt, er komen geen dubbele rijen bij.
public static class DevDataSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        // SocDbContext is "scoped" (één per request). Buiten een request bestaat er
        // geen scope, dus maken we er zelf een. "using" ruimt hem na afloop op.
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SocDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<SocDbContext>>();

        // Volgorde = foreign keys: eerst klanten, dan users (verwijzen naar klant),
        // dan TenantAccess (verwijst naar user én klant).
        await SeedCustomersAsync(context);

        // Het wachtwoord voor alle mock-users komt uit user-secrets, nooit uit Git:
        //   dotnet user-secrets set "DevSeed:Password" "<wachtwoord>"
        var password = scope.ServiceProvider.GetRequiredService<IConfiguration>()["DevSeed:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("DevSeed:Password ontbreekt in user-secrets; mock-users worden overgeslagen.");
            return;
        }

        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        await SeedUsersAsync(context, hasher, password);
        await SeedTenantAccessAsync(context);
    }

    // Namen komen uit de frontend-mocks (cases, alert-queue, audit-log, customer-access),
    // zodat de pagina's straks naar bestaande personen verwijzen.
    private record MockUser(string Name, string Email, string RoleKey, UserStatus Status,
        string? CustomerName = null, int? LastSignInMinutesAgo = null);

    private static readonly MockUser[] MockUsers =
    [
        new("K. Hendriks", "k.hendriks@soc.example", "Superuser", UserStatus.Active, LastSignInMinutesAgo: 20),
        new("M. Jansen", "m.jansen@soc.example", "Tier1", UserStatus.Active, LastSignInMinutesAgo: 5),
        new("S. Bakker", "s.bakker@soc.example", "Tier1", UserStatus.Active, LastSignInMinutesAgo: 12),
        new("R. Visser", "r.visser@soc.example", "Tier2", UserStatus.Active, LastSignInMinutesAgo: 35),
        new("L. Smit", "l.smit@soc.example", "Tier3", UserStatus.Active, LastSignInMinutesAgo: 90),
        new("D. de Jong", "d.dejong@soc.example", "Engineer", UserStatus.Active, LastSignInMinutesAgo: 60 * 26),
        new("A. Mulder", "a.mulder@soc.example", "AccountManager", UserStatus.Active, LastSignInMinutesAgo: 60 * 3),
        new("F. Kok", "f.kok@soc.example", "ForensicAnalyst", UserStatus.Active, LastSignInMinutesAgo: 60 * 50),
        new("P. de Wit", "p.dewit@soc.example", "Tier2", UserStatus.Inactive, LastSignInMinutesAgo: 60 * 24 * 40),
        new("N. Prins", "n.prins@soc.example", "Tier1", UserStatus.Invited),
        // Klantgebruiker: logt in namens Bank Alpha en ziet alleen die klant.
        new("J. Peeters", "j.peeters@bankalpha.example", "Customer", UserStatus.Active, "Bank Alpha", 60 * 8),
    ];

    private static async Task SeedUsersAsync(SocDbContext context, IPasswordHasher<User> hasher, string password)
    {
        var emails = MockUsers.Select(u => u.Email).ToList();
        var existingEmails = await context.Users
            .Where(u => emails.Contains(u.Email))
            .Select(u => u.Email)
            .ToListAsync();

        // Rollen en klanten opzoeken op Key/Name: GUIDs en Ids verschillen per database.
        var roles = await context.Roles.ToDictionaryAsync(r => r.Key);
        var customers = await context.Customers.ToDictionaryAsync(c => c.Name);

        foreach (var mock in MockUsers.Where(u => !existingEmails.Contains(u.Email)))
        {
            var user = new User
            {
                Id = Guid.NewGuid(),
                Name = mock.Name,
                Email = mock.Email,
                AccessRole = roles[mock.RoleKey],
                CustomerId = mock.CustomerName == null ? null : customers[mock.CustomerName].Id,
                Status = mock.Status,
                // Bewust uit voor mock-users: anders moet je voor elk account een
                // authenticator-app instellen. Echte accounts krijgen MFA wel (UserService).
                MfaEnabled = false,
                LastSignIn = mock.LastSignInMinutesAgo is int minutes
                    ? DateTime.UtcNow.AddMinutes(-minutes)
                    : null
            };

            // Een uitgenodigde user heeft nog geen wachtwoord: dat kiest hij bij het accepteren.
            if (mock.Status != UserStatus.Invited)
            {
                user.PasswordHash = hasher.HashPassword(user, password);
            }

            context.Users.Add(user);
        }

        await context.SaveChangesAsync();
    }

    // Welke analist bij welke klant mag. Gebaseerd op sampleAccess in
    // frontend/app/(protected)/customer-access/page.tsx.
    private static readonly (string Email, string Customer)[] MockAccess =
    [
        ("m.jansen@soc.example", "Bank Alpha"),
        ("m.jansen@soc.example", "Retail Epsilon"),
        ("m.jansen@soc.example", "Education Eta"),
        ("s.bakker@soc.example", "Logistics Delta"),
        ("s.bakker@soc.example", "Energy Zeta"),
        ("s.bakker@soc.example", "Municipality Gamma"),
        ("s.bakker@soc.example", "Retail Epsilon"),
        ("r.visser@soc.example", "Bank Alpha"),
        ("r.visser@soc.example", "Care Beta"),
        ("r.visser@soc.example", "Municipality Gamma"),
        ("r.visser@soc.example", "Logistics Delta"),
        ("l.smit@soc.example", "Care Beta"),
        ("l.smit@soc.example", "Insurer Theta"),
        ("d.dejong@soc.example", "Logistics Delta"),
        ("a.mulder@soc.example", "Bank Alpha"),
        ("a.mulder@soc.example", "Care Beta"),
        ("a.mulder@soc.example", "Insurer Theta"),
        ("f.kok@soc.example", "Care Beta"),
    ];

    private static async Task SeedTenantAccessAsync(SocDbContext context)
    {
        var emails = MockAccess.Select(a => a.Email).Distinct().ToList();
        var users = await context.Users
            .Where(u => emails.Contains(u.Email))
            .ToDictionaryAsync(u => u.Email, u => u.Id);
        var customers = await context.Customers.ToDictionaryAsync(c => c.Name, c => c.Id);

        // Bestaande koppelingen als (UserId, CustomerId)-paren, om dubbelingen te voorkomen.
        var userIds = users.Values.ToList();
        var existing = (await context.TenantAccesses
                .Where(ta => userIds.Contains(ta.UserId))
                .Select(ta => new { ta.UserId, ta.CustomerId })
                .ToListAsync())
            .Select(ta => (ta.UserId, ta.CustomerId))
            .ToHashSet();

        foreach (var (email, customerName) in MockAccess)
        {
            var key = (users[email], customers[customerName]);
            if (existing.Contains(key))
            {
                continue;
            }

            context.TenantAccesses.Add(new TenantAccess
            {
                UserId = key.Item1,
                CustomerId = key.Item2,
                GrantedAt = DateTime.UtcNow
            });
        }

        await context.SaveChangesAsync();
    }

    // Dezelfde klanten als de sample data in frontend/app/(protected)/customers/page.tsx.
    private static readonly Customer[] MockCustomers =
    [
        new() { Name = "Bank Alpha", Sector = "Bank", DataIsolation = DataIsolation.OwnDatabase, SlaProfile = "Premium 24/7", RetentionDays = 90, DataResidency = "Netherlands", ContactName = "J. Peeters", ContactEmail = "j.peeters@bankalpha.example", Status = CustomerStatus.Active },
        new() { Name = "Care Beta", Sector = "Healthcare", DataIsolation = DataIsolation.OwnDatabase, SlaProfile = "Premium 24/7", RetentionDays = 90, DataResidency = "Netherlands", ContactName = "M. de Vries", ContactEmail = "m.devries@carebeta.example", Status = CustomerStatus.Active },
        new() { Name = "Municipality Gamma", Sector = "Government", DataIsolation = DataIsolation.OwnSchema, SlaProfile = "Standard, office hours", RetentionDays = 90, DataResidency = "Netherlands", ContactName = "H. Smit", ContactEmail = "h.smit@gamma.example", Status = CustomerStatus.Active },
        new() { Name = "Logistics Delta", Sector = "Logistics", DataIsolation = DataIsolation.SharedRowLevelSecurity, SlaProfile = "Standard, office hours", RetentionDays = 90, DataResidency = "Netherlands", ContactName = "E. Bakker", ContactEmail = "e.bakker@logisticsdelta.example", Status = CustomerStatus.Active },
        new() { Name = "Retail Epsilon", Sector = "Retail", DataIsolation = DataIsolation.SharedRowLevelSecurity, SlaProfile = "Standard, office hours", RetentionDays = 90, DataResidency = "Netherlands", ContactName = "S. Meijer", ContactEmail = "s.meijer@retailepsilon.example", Status = CustomerStatus.Active },
        new() { Name = "Energy Zeta", Sector = "Energy", DataIsolation = DataIsolation.OwnSchema, SlaProfile = "Premium 24/7", RetentionDays = 90, DataResidency = "Netherlands", ContactName = "T. Visser", ContactEmail = "t.visser@energyzeta.example", Status = CustomerStatus.Active },
        new() { Name = "Education Eta", Sector = "Education", DataIsolation = DataIsolation.SharedRowLevelSecurity, SlaProfile = "Basic, office hours", RetentionDays = 30, DataResidency = "Netherlands", ContactName = "L. de Groot", ContactEmail = "l.degroot@educationeta.example", Status = CustomerStatus.Onboarding },
        new() { Name = "Insurer Theta", Sector = "Insurance", DataIsolation = DataIsolation.OwnDatabase, SlaProfile = "Premium 24/7", RetentionDays = 90, DataResidency = "Netherlands", ContactName = "A. Mulder", ContactEmail = "a.mulder@insurertheta.example", Status = CustomerStatus.Active },
        new() { Name = "Transport Iota", Sector = "Logistics", DataIsolation = DataIsolation.SharedRowLevelSecurity, SlaProfile = "Basic, office hours", RetentionDays = 30, DataResidency = "Netherlands", ContactName = "R. Bos", ContactEmail = "r.bos@transportiota.example", Status = CustomerStatus.Inactive },
    ];

    private static async Task SeedCustomersAsync(SocDbContext context)
    {
        // Eén query: alle bestaande klanten met een van onze mock-namen.
        var names = MockCustomers.Select(c => c.Name).ToList();
        var existing = await context.Customers
            .Where(c => names.Contains(c.Name))
            .ToDictionaryAsync(c => c.Name);

        foreach (var mock in MockCustomers)
        {
            if (!existing.TryGetValue(mock.Name, out var customer))
            {
                // Bestaat nog niet: toevoegen.
                context.Customers.Add(mock);
            }
            else if (customer.Sector == string.Empty)
            {
                // Bestond al van vóór de migratie ExtendCustomer (velden nog leeg):
                // aanvullen. Klanten die al ingevuld zijn, laten we met rust.
                customer.Sector = mock.Sector;
                customer.DataIsolation = mock.DataIsolation;
                customer.SlaProfile = mock.SlaProfile;
                customer.RetentionDays = mock.RetentionDays;
                customer.DataResidency = mock.DataResidency;
                customer.ContactName = mock.ContactName;
                customer.ContactEmail = mock.ContactEmail;
                customer.Status = mock.Status;
            }
        }

        // Eén SaveChanges voor alles: één transactie, dus alles of niets.
        await context.SaveChangesAsync();
    }
}
