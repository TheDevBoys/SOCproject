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
        await SeedRetentionPoliciesAsync(context);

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
        await SeedAccessRequestsAsync(context);

        // Tickets en alerts verwijzen naar klanten én users, dus pas na de users.
        await SeedTicketsAndAlertsAsync(context, logger);
        await SeedHistoricalAlertsAsync(context, logger);
        await SeedAuditLogAsync(context, logger);
    }

    // Uit de AuditLogs-array in frontend/app/(protected)/audit-log/page.tsx, plus twee regels
    // die horen bij de afgehandelde mock-access-requests. Customer null = actie zonder klant.
    private static readonly (int MinutesAgo, string Email, AuditCategory Category, string Action,
        string Target, string? Customer, string Ip)[] MockAuditLog =
    [
        (15, "k.hendriks@soc.example", AuditCategory.UserManagement, "User role updated", "User M. Jansen", null, "192.168.1.10"),
        (28, "r.visser@soc.example", AuditCategory.Evidence, "Evidence downloaded", "Case-123", "Bank Alpha", "192.168.1.24"),
        (42, "m.jansen@soc.example", AuditCategory.Case, "Created a new case", "Case-124", "Retail Epsilon", "192.168.1.15"),
        (55, "l.smit@soc.example", AuditCategory.Case, "Case escalated", "Case-122", "Care Beta", "192.168.1.31"),
        (68, "s.bakker@soc.example", AuditCategory.Alert, "Alert closed as false positive", "Alert-458", "Logistics Delta", "192.168.1.18"),
        (80, "k.hendriks@soc.example", AuditCategory.CustomerAccess, "Customer access granted", "Bank Alpha / R. Visser", "Bank Alpha", "192.168.1.10"),
        (92, "a.mulder@soc.example", AuditCategory.Report, "Report viewed", "Care Beta / Monthly report", "Care Beta", "192.168.1.42"),
        (105, "r.visser@soc.example", AuditCategory.Case, "Case closed", "Case-119", "Municipality Gamma", "192.168.1.24"),
        (118, "k.hendriks@soc.example", AuditCategory.UserManagement, "User invited", "User N. Prins", null, "192.168.1.10"),
        (130, "l.smit@soc.example", AuditCategory.AuditLog, "Audit log viewed", "Audit log", null, "192.168.1.31"),
        (145, "m.jansen@soc.example", AuditCategory.Authentication, "Sign-in succeeded", "User M. Jansen", null, "192.168.1.15"),
        (147, "m.jansen@soc.example", AuditCategory.Authentication, "Two-factor verification failed", "User M. Jansen", null, "192.168.1.15"),
        // Zelfde tijdstip als DecidedAt in MockAccessRequests (72 en 120 uur geleden, + 30 min).
        (72 * 60 - 30, "k.hendriks@soc.example", AuditCategory.CustomerAccess, "Access request rejected", "Logistics Delta / M. Jansen", "Logistics Delta", "192.168.1.10"),
        (120 * 60 - 30, "k.hendriks@soc.example", AuditCategory.CustomerAccess, "Access request approved", "Insurer Theta / A. Mulder", "Insurer Theta", "192.168.1.10"),
    ];

    private static async Task SeedAuditLogAsync(SocDbContext context, ILogger logger)
    {
        // Blok-guard, net als bij de tickets: staat de eerste mock-regel er al, dan sla je alles over.
        var first = MockAuditLog[0];
        if (await context.AuditLogs.AnyAsync(a => a.Action == first.Action && a.Target == first.Target))
        {
            logger.LogInformation("Mock audit log bestaat al; overgeslagen.");
            return;
        }

        var emails = MockAuditLog.Select(a => a.Email).Distinct().ToList();
        var users = await context.Users
            .Where(u => emails.Contains(u.Email))
            .ToDictionaryAsync(u => u.Email);
        var customers = await context.Customers.ToDictionaryAsync(c => c.Name, c => c.Id);

        foreach (var (minutesAgo, email, category, action, target, customer, ip) in MockAuditLog)
        {
            var user = users[email];
            context.AuditLogs.Add(new AuditLog
            {
                OccurredAt = DateTime.UtcNow.AddMinutes(-minutesAgo),
                UserId = user.Id,
                UserName = user.Name,
                Category = category,
                Action = action,
                Target = target,
                CustomerId = customer == null ? null : customers[customer],
                IpAddress = ip
            });
        }

        await context.SaveChangesAsync();
    }

    // Uit de policies-array in frontend/app/(protected)/retention-policy/page.tsx.
    // "tone" (kleur in de UI) slaan we niet op: die leidt de frontend af uit het aantal dagen.
    private static readonly RetentionPolicy[] MockRetentionPolicies =
    [
        new() { DataType = "Alerts, false positive", RetentionPeriodInDays = 30, CountedFrom = "Alert closed", CanOverride = true, WhenExpired = ExpiryAction.Delete },
        new() { DataType = "Alerts, promoted to case", RetentionNote = "Follows the case", CountedFrom = "Case closed", CanOverride = false, WhenExpired = ExpiryAction.DeleteWithCase },
        new() { DataType = "Closed cases (tasks, chat, timeline)", RetentionPeriodInDays = 90, CountedFrom = "Case closed", CanOverride = true, WhenExpired = ExpiryAction.Delete },
        new() { DataType = "Evidence attachments", RetentionNote = "30 or 90 days", CountedFrom = "Label per file", CanOverride = true, WhenExpired = ExpiryAction.Delete },
        new() { DataType = "Audit log", RetentionNote = "[to be decided]", CountedFrom = "Created", CanOverride = false, WhenExpired = ExpiryAction.Archive },
    ];

    private static async Task SeedRetentionPoliciesAsync(SocDbContext context)
    {
        // DataType is uniek, dus daarop checken we of een beleid al bestaat.
        var existing = await context.RetentionPolicies
            .Select(r => r.DataType)
            .ToListAsync();

        context.RetentionPolicies.AddRange(
            MockRetentionPolicies.Where(p => !existing.Contains(p.DataType)));

        await context.SaveChangesAsync();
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
    // Niveau en verloop volgen frontend/app/(protected)/customer-access/page.tsx:
    // engineer en account manager alleen lezen, één tijdelijke toegang.
    // ExpiresInDays null = permanent.
    private static readonly (string Email, string Customer, AccessLevel Level, int? ExpiresInDays)[] MockAccess =
    [
        ("m.jansen@soc.example", "Bank Alpha", AccessLevel.FullAccess, null),
        ("m.jansen@soc.example", "Retail Epsilon", AccessLevel.FullAccess, null),
        ("m.jansen@soc.example", "Education Eta", AccessLevel.FullAccess, null),
        ("m.jansen@soc.example", "Energy Zeta", AccessLevel.FullAccess, null),
        ("s.bakker@soc.example", "Logistics Delta", AccessLevel.FullAccess, null),
        ("s.bakker@soc.example", "Energy Zeta", AccessLevel.FullAccess, null),
        ("s.bakker@soc.example", "Municipality Gamma", AccessLevel.FullAccess, null),
        ("s.bakker@soc.example", "Retail Epsilon", AccessLevel.FullAccess, null),
        ("r.visser@soc.example", "Bank Alpha", AccessLevel.FullAccess, null),
        ("r.visser@soc.example", "Care Beta", AccessLevel.FullAccess, null),
        ("r.visser@soc.example", "Municipality Gamma", AccessLevel.FullAccess, null),
        ("r.visser@soc.example", "Logistics Delta", AccessLevel.FullAccess, null),
        ("l.smit@soc.example", "Care Beta", AccessLevel.FullAccess, null),
        ("l.smit@soc.example", "Insurer Theta", AccessLevel.FullAccess, null),
        ("d.dejong@soc.example", "Logistics Delta", AccessLevel.ReadOnly, null),
        ("a.mulder@soc.example", "Bank Alpha", AccessLevel.ReadOnly, null),
        ("a.mulder@soc.example", "Care Beta", AccessLevel.ReadOnly, null),
        ("a.mulder@soc.example", "Insurer Theta", AccessLevel.ReadOnly, 23),
        ("f.kok@soc.example", "Care Beta", AccessLevel.FullAccess, null),
    ];

    // Alle mock-toegang is gegeven door de mock-Superuser.
    private const string GrantedByEmail = "k.hendriks@soc.example";

    private static async Task SeedTenantAccessAsync(SocDbContext context)
    {
        var emails = MockAccess.Select(a => a.Email).Append(GrantedByEmail).Distinct().ToList();
        var users = await context.Users
            .Where(u => emails.Contains(u.Email))
            .ToDictionaryAsync(u => u.Email, u => u.Id);
        var customers = await context.Customers.ToDictionaryAsync(c => c.Name, c => c.Id);
        var grantedById = users[GrantedByEmail];

        // Bestaande koppelingen van de mock-users, getrackt zodat we ze kunnen bijwerken.
        var userIds = users.Values.ToList();
        var existing = await context.TenantAccesses
            .Where(ta => userIds.Contains(ta.UserId))
            .ToDictionaryAsync(ta => (ta.UserId, ta.CustomerId));

        foreach (var (email, customerName, level, expiresInDays) in MockAccess)
        {
            var key = (users[email], customers[customerName]);
            DateTime? expiresAt = expiresInDays is int days ? DateTime.UtcNow.AddDays(days) : null;

            if (existing.TryGetValue(key, out var access))
            {
                // Al geseed vóór deze migratie: GrantedById is dan nog leeg. Eén keer aanvullen.
                if (access.GrantedById == null)
                {
                    access.AccessLevel = level;
                    access.ExpiresAt = expiresAt;
                    access.GrantedById = grantedById;
                }
                continue;
            }

            context.TenantAccesses.Add(new TenantAccess
            {
                UserId = key.Item1,
                CustomerId = key.Item2,
                GrantedAt = DateTime.UtcNow,
                AccessLevel = level,
                ExpiresAt = expiresAt,
                GrantedById = grantedById
            });
        }

        await context.SaveChangesAsync();
    }

    // Uit de "Open access requests" op de customer-access-pagina, plus twee afgehandelde
    // aanvragen als geschiedenis. Open aanvragers hebben nog géén toegang tot die klant.
    private static readonly (string Email, string Customer, string Reason, int? Hours, string? Note,
        AccessRequestStatus Status, int HoursAgo)[] MockAccessRequests =
    [
        ("d.dejong@soc.example", "Bank Alpha", "Investigate ingest error in alert parser", 2, null, AccessRequestStatus.Pending, 1),
        ("s.bakker@soc.example", "Care Beta", "Cover for a sick colleague", 8, null, AccessRequestStatus.Pending, 3),
        ("f.kok@soc.example", "Insurer Theta", "Forensic investigation CASE-2026-0149", null, "Until the case closes", AccessRequestStatus.Pending, 5),
        ("m.jansen@soc.example", "Logistics Delta", "Weekend shift covering Logistics Delta", 48, null, AccessRequestStatus.Rejected, 72),
        ("a.mulder@soc.example", "Insurer Theta", "Quarterly service review with the customer", null, "Until end of year", AccessRequestStatus.Approved, 120),
    ];

    private static async Task SeedAccessRequestsAsync(SocDbContext context)
    {
        var emails = MockAccessRequests.Select(r => r.Email).Append(GrantedByEmail).Distinct().ToList();
        var users = await context.Users
            .Where(u => emails.Contains(u.Email))
            .ToDictionaryAsync(u => u.Email, u => u.Id);
        var customers = await context.Customers.ToDictionaryAsync(c => c.Name, c => c.Id);

        // Idempotent op de reden: elke mock-aanvraag heeft een unieke tekst.
        var reasons = MockAccessRequests.Select(r => r.Reason).ToList();
        var existing = (await context.AccessRequests
                .Where(r => reasons.Contains(r.Reason))
                .Select(r => r.Reason)
                .ToListAsync())
            .ToHashSet();

        foreach (var (email, customerName, reason, hours, note, status, hoursAgo) in MockAccessRequests)
        {
            if (existing.Contains(reason))
            {
                continue;
            }

            var requestedAt = DateTime.UtcNow.AddHours(-hoursAgo);
            var decided = status != AccessRequestStatus.Pending;

            context.AccessRequests.Add(new AccessRequest
            {
                UserId = users[email],
                CustomerId = customers[customerName],
                Reason = reason,
                DurationInHours = hours,
                DurationNote = note,
                Status = status,
                RequestedAt = requestedAt,
                // Afgehandeld: een half uur na de aanvraag, door de Superuser.
                DecidedAt = decided ? requestedAt.AddMinutes(30) : null,
                DecidedById = decided ? users[GrantedByEmail] : null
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

    // ---------- Tickets (cases) en alerts ----------

    // Uit sampleCases in frontend/app/(protected)/cases/page.tsx.
    // SlaMinutesLeft < 0 = deadline is al voorbij (gesloten cases).
    private record MockCase(string Title, Severity Severity, string Customer, string Status,
        string? OwnerEmail, int Tier, int SlaMinutesLeft, int AlertCount, int LastUpdateMinutesAgo,
        string? EscalatedByEmail = null);

    private static readonly MockCase[] MockCases =
    [
        new("Account compromise after phishing email", Severity.Critical, "Bank Alpha", "Containment", "r.visser@soc.example", 2, 31, 3, 6),
        new("Unusual data export to external IP", Severity.Critical, "Energy Zeta", "Escalated", null, 2, 42, 5, 10, "s.bakker@soc.example"),
        new("Suspicious sign-ins on admin portal", Severity.High, "Municipality Gamma", "Investigating", "s.bakker@soc.example", 1, 65, 2, 12),
        new("Malware detected on file server", Severity.High, "Bank Alpha", "Investigating", "m.jansen@soc.example", 1, 108, 1, 4),
        new("Backups being deleted on file server", Severity.High, "Care Beta", "Escalated", null, 2, 131, 2, 7, "m.jansen@soc.example"),
        new("Suspected mailbox forwarding", Severity.High, "Insurer Theta", "Investigating", "l.smit@soc.example", 3, 150, 4, 23),
        new("Exploit attempt on web application", Severity.High, "Insurer Theta", "Escalated", null, 2, 175, 1, 18, "s.bakker@soc.example"),
        new("Credential stuffing on customer portal", Severity.Medium, "Retail Epsilon", "Investigating", "s.bakker@soc.example", 1, 312, 7, 20),
        new("Phishing campaign targeting finance team", Severity.Medium, "Logistics Delta", "Waiting on customer", "r.visser@soc.example", 2, 460, 6, 34),
        new("Outdated VPN client on laptops", Severity.Low, "Education Eta", "Waiting on customer", "m.jansen@soc.example", 1, 1265, 2, 51),
        new("Port scan from external host", Severity.Low, "Logistics Delta", "Investigating", "s.bakker@soc.example", 1, 1338, 1, 69),
        new("Brute force on RDP service", Severity.High, "Care Beta", "Closed", "l.smit@soc.example", 3, -60 * 20, 3, 60 * 20),
        new("Malicious attachment blocked", Severity.Medium, "Bank Alpha", "Closed", "m.jansen@soc.example", 1, -60 * 22, 1, 60 * 22),
    ];

    // Uit de alerts-array in frontend/app/(protected)/alert-queue/page.tsx: nog niet aan een case gekoppeld.
    private record MockAlert(string Title, Severity Severity, int Score, string Source, string SourceDetail,
        string Customer, int MinutesAgo, string? AssignedEmail, string Status);

    private static readonly MockAlert[] MockQueueAlerts =
    [
        new("Ransomware behaviour: mass file encryption", Severity.Critical, 98, "EDR", "BA-WKS-0412", "Bank Alpha", 41, "m.jansen@soc.example", "In triage"),
        new("Outbound traffic to known C2 domain", Severity.Critical, 96, "NDR", "sensor ZB-NDR-02", "Care Beta", 34, null, "New"),
        new("Brute-force attempts on VPN gateway (412×)", Severity.High, 84, "SIEM", "vpn-gw-01", "Municipality Gamma", 192, "s.bakker@soc.example", "In triage"),
        new("Suspicious PowerShell run with encoded command", Severity.High, 79, "EDR", "BA-SRV-0120", "Bank Alpha", 167, null, "New"),
        new("Phishing email reported by user", Severity.Medium, 61, "SIEM", "mailgateway", "Retail Epsilon", 355, null, "New"),
        new("Unknown device on internal network segment", Severity.Medium, 52, "NDR", "sensor LD-NDR-01", "Logistics Delta", 260, null, "New"),
        new("Repeated MFA denials for one account", Severity.Medium, 49, "SIEM", "IdP-logs", "Energy Zeta", 242, "m.jansen@soc.example", "In triage"),
        new("Potentially unwanted program blocked", Severity.Low, 30, "EDR", "OE-LAP-0388", "Education Eta", 998, null, "New"),
        new("Outdated TLS version on web server", Severity.Low, 14, "SIEM", "web-prod-03", "Insurer Theta", 110, null, "New"),
        new("Port scan from external IP, low volume", Severity.Low, 11, "NDR", "sensor GG-NDR-01", "Municipality Gamma", 58, null, "New"),
    ];

    // Hoe lang een case mag duren per severity (voor de SLA-deadline).
    private static int ResponseMinutes(Severity severity) => severity switch
    {
        Severity.Critical => 60,
        Severity.High => 4 * 60,
        Severity.Medium => 8 * 60,
        _ => 24 * 60
    };

    private static string Priority(Severity severity) => severity switch
    {
        Severity.Critical => "P1",
        Severity.High => "P2",
        Severity.Medium => "P3",
        _ => "P4"
    };

    private static readonly string[] Sources = ["SIEM", "EDR", "NDR"];

    private static async Task SeedTicketsAndAlertsAsync(SocDbContext context, ILogger logger)
    {
        // Tickets, SLA's, history en alerts horen bij elkaar: we seeden ze als één blok.
        // Bestaat de eerste mock-case al, dan is dit blok al eens gedraaid.
        if (await context.Tickets.AnyAsync(t => t.Title == MockCases[0].Title))
        {
            return;
        }

        var users = await context.Users.ToDictionaryAsync(u => u.Email, u => u.Id);
        var customers = await context.Customers.ToDictionaryAsync(c => c.Name, c => c.Id);
        var fallbackUser = users["k.hendriks@soc.example"];
        var now = DateTime.UtcNow;

        Guid? UserOrNull(string? email) => email == null ? null : users[email];

        foreach (var mock in MockCases)
        {
            // Terugrekenen vanaf de resterende SLA-tijd: deadline = nu + resterend,
            // aangemaakt = deadline - toegestane responstijd.
            var responseMinutes = ResponseMinutes(mock.Severity);
            var deadline = now.AddMinutes(mock.SlaMinutesLeft);
            var createdAt = deadline.AddMinutes(-responseMinutes);
            var ageMinutes = (int)(now - createdAt).TotalMinutes;
            var lastUpdate = now.AddMinutes(-Math.Min(mock.LastUpdateMinutesAgo, ageMinutes / 2));

            var ticket = new Ticket
            {
                Title = mock.Title,
                Description = $"Mock case: {mock.Title.ToLowerInvariant()} bij {mock.Customer}.",
                Status = mock.Status,
                Severity = mock.Severity,
                Priority = Priority(mock.Severity),
                CreatedAt = createdAt,
                CustomerId = customers[mock.Customer],
                AssignedUserId = UserOrNull(mock.OwnerEmail),
                EscalatedByUserId = UserOrNull(mock.EscalatedByEmail),
                Tier = mock.Tier,
                Sla = new SLA { ResponseTimeInMinutes = responseMinutes, Deadline = deadline }
            };

            // History: hieruit leidt de API "last update" af.
            var actor = UserOrNull(mock.OwnerEmail) ?? UserOrNull(mock.EscalatedByEmail) ?? fallbackUser;
            ticket.History.Add(new TicketHistory { Action = "Case created", Timestamp = createdAt, UserId = actor });
            ticket.History.Add(new TicketHistory
            {
                Action = mock.EscalatedByEmail != null
                    ? $"Escalated from tier {mock.Tier - 1} to tier {mock.Tier}"
                    : $"Status set to {mock.Status}",
                Timestamp = lastUpdate,
                UserId = actor
            });

            // De alerts waaruit deze case is ontstaan: de eerste is gepromoot, de rest gekoppeld.
            for (var i = 0; i < mock.AlertCount; i++)
            {
                ticket.Alerts.Add(new Alert
                {
                    Title = i == 0 ? mock.Title : $"{mock.Title} (correlated signal {i})",
                    Severity = mock.Severity,
                    Score = Math.Max(10, ScoreFor(mock.Severity) - i * 3),
                    Source = Sources[i % Sources.Length],
                    SourceDetail = "correlated",
                    Status = i == 0 ? "Promoted" : "Linked",
                    Timestamp = createdAt.AddMinutes(-(i + 1) * 4),
                    CustomerId = customers[mock.Customer],
                    AssignedUserId = UserOrNull(mock.OwnerEmail)
                });
            }

            context.Tickets.Add(ticket);
        }

        foreach (var mock in MockQueueAlerts)
        {
            context.Alerts.Add(new Alert
            {
                Title = mock.Title,
                Severity = mock.Severity,
                Score = mock.Score,
                Source = mock.Source,
                SourceDetail = mock.SourceDetail,
                Status = mock.Status,
                Timestamp = now.AddMinutes(-mock.MinutesAgo),
                CustomerId = customers[mock.Customer],
                AssignedUserId = UserOrNull(mock.AssignedEmail)
            });
        }

        await context.SaveChangesAsync();
        logger.LogInformation("Mock tickets en alerts aangemaakt.");
    }

    // Afgehandelde false positives over de afgelopen 14 dagen, zodat grafieken
    // (dashboard, reports) spreiding in de tijd hebben zodra ze de API gebruiken.
    // Eigen guard: herkenbaar aan SourceDetail "historical".
    private static async Task SeedHistoricalAlertsAsync(SocDbContext context, ILogger logger)
    {
        var mockNames = MockCustomers.Select(c => c.Name).ToList();
        var customers = await context.Customers
            .Where(c => mockNames.Contains(c.Name))
            .ToDictionaryAsync(c => c.Name, c => c.Id);
        var mockIds = customers.Values.ToList();

        var historical = context.Alerts.Where(a => a.SourceDetail == "historical");

        // Zelfherstel: een eerdere versie verdeelde deze alerts over álle klanten.
        // Hangt er één aan een niet-mock-klant, dan gooien we de hele set weg en seeden opnieuw.
        if (await historical.AnyAsync(a => !mockIds.Contains(a.CustomerId)))
        {
            // ExecuteDeleteAsync = één DELETE-query in de database, zonder eerst alles op te halen.
            var deleted = await historical.ExecuteDeleteAsync();
            logger.LogInformation("{Count} historische mock-alerts verwijderd voor herseeding.", deleted);
        }
        else if (await historical.AnyAsync())
        {
            return;
        }

        var now = DateTime.UtcNow;
        string[] noise = ["Failed login burst", "Blocked outbound connection", "Macro document quarantined", "Geo-impossible travel sign-in"];
        var customerNames = mockNames.ToArray();
        for (var day = 1; day <= 14; day++)
        {
            var perDay = 2 + day % 4;
            for (var n = 0; n < perDay; n++)
            {
                var severity = n % 3 == 0 ? Severity.Medium : Severity.Low;
                context.Alerts.Add(new Alert
                {
                    Title = noise[(day + n) % noise.Length],
                    Severity = severity,
                    Score = ScoreFor(severity) - n,
                    Source = Sources[(day + n) % Sources.Length],
                    SourceDetail = "historical",
                    Status = "FalsePositive",
                    Timestamp = now.AddDays(-day).AddHours(-(n * 3)),
                    CustomerId = customers[customerNames[(day + n) % customerNames.Length]]
                });
            }
        }

        await context.SaveChangesAsync();
        logger.LogInformation("Historische mock-alerts aangemaakt.");
    }

    private static int ScoreFor(Severity severity) => severity switch
    {
        Severity.Critical => 95,
        Severity.High => 80,
        Severity.Medium => 55,
        _ => 25
    };
}
