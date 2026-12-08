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

        await SeedCustomersAsync(context);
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
