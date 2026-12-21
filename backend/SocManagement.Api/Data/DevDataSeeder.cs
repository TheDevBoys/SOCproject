using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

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
        var evidencePermission = await context.Permissions.SingleAsync(p => p.Key == Auth.Permissions.Evidence.Download);
        var analystRoles = await context.Roles.Include(r => r.Permissions)
            .Where(r => r.Key == nameof(UserRole.Tier1) || r.Key == nameof(UserRole.Tier2) || r.Key == nameof(UserRole.Tier3))
            .ToListAsync();
        foreach (var role in analystRoles)
        {
            if (!role.Permissions.Any(p => p.Key == evidencePermission.Key)) role.Permissions.Add(evidencePermission);
        }
        await context.SaveChangesAsync();

        await SeedCustomersAsync(context);
        await SeedRetentionPoliciesAsync(context);

        // Het wachtwoord voor alle mock-users komt uit user-secrets, nooit uit Git:
        //   dotnet user-secrets set "DevSeed:Password" "<wachtwoord>"
        var password = scope.ServiceProvider.GetRequiredService<IConfiguration>()["DevSeed:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("DevSeed:Password ontbreekt in user-secrets; mock-users worden overgeslagen.");
        }
        else
        {
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            await SeedUsersAsync(context, hasher, password);
            await SeedTenantAccessAsync(context);
            await SeedAccessRequestsAsync(context);

            // Tickets en alerts verwijzen naar klanten én users, dus pas na de users.
            await SeedTicketsAndAlertsAsync(context, logger);
            await SeedHistoricalAlertsAsync(context, logger);
            await SeedAuditLogAsync(context, logger);
        }

        // Deze blokken gebruiken alleen tickets en users die al in de (gedeelde) database staan,
        // dus ze draaien ook zonder DevSeed:Password. Zonder mock-tickets doen ze niets.
        // Werk binnen de cases (taken, sporen, chat, bewijs): pas als de tickets er zijn.
        await SeedCaseWorkAsync(context, logger);
        await SeedLegalHoldsAsync(context, logger);
        await RepairAssignmentHistoryAsync(context, logger);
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
        if (await context.AuditLogs.AnyAsync(a => a.Action == first.Action && a.TargetName == first.Target))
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
                ActorId = user.Id,
                ActorName = user.Name,
                Category = category,
                Action = action,
                TargetName = target,
                CustomerId = customer == null ? null : customers[customer],
                IpAddress = ip
            });
        }

        await context.SaveChangesAsync();
    }

    // Uit de policies-array in frontend/app/(protected)/retention-policy/page.tsx.
    // "tone" (kleur in de UI) slaan we niet op: die leidt de frontend af uit het aantal dagen.
    // Een property, geen veld: elke run krijgt nieuwe objecten. EF vult na het opslaan Id en navigaties in,
    // en een tweede database (zoals in de tests) zou die anders meenemen.
    private static RetentionPolicy[] MockRetentionPolicies =>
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
        // Zet binnenkomende meldingen om in cases (#112: elke rol uit het ticketproces een testgebruiker).
        new("B. Vos", "b.vos@soc.example", "TicketIntakeOfficer", UserStatus.Active, LastSignInMinutesAgo: 60 * 2),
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
        // Kritieke cases horen bij tier 3, dus die heeft ook toegang tot deze klanten nodig.
        ("l.smit@soc.example", "Bank Alpha", AccessLevel.FullAccess, null),
        ("l.smit@soc.example", "Energy Zeta", AccessLevel.FullAccess, null),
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
    // Een property, geen veld: zie MockRetentionPolicies.
    private static Customer[] MockCustomers =>
    [
        new() { Name = "Bank Alpha", Sector = "Bank", DataIsolation = DataIsolation.OwnDatabase, RetentionDays = 90, DataResidency = "Netherlands", ContactName = "J. Peeters", ContactEmail = "j.peeters@bankalpha.example", Status = CustomerStatus.Active },
        new() { Name = "Care Beta", Sector = "Healthcare", DataIsolation = DataIsolation.OwnDatabase, RetentionDays = 90, DataResidency = "Netherlands", ContactName = "M. de Vries", ContactEmail = "m.devries@carebeta.example", Status = CustomerStatus.Active },
        new() { Name = "Municipality Gamma", Sector = "Government", DataIsolation = DataIsolation.OwnSchema, RetentionDays = 90, DataResidency = "Netherlands", ContactName = "H. Smit", ContactEmail = "h.smit@gamma.example", Status = CustomerStatus.Active },
        new() { Name = "Logistics Delta", Sector = "Logistics", DataIsolation = DataIsolation.SharedRowLevelSecurity, RetentionDays = 90, DataResidency = "Netherlands", ContactName = "E. Bakker", ContactEmail = "e.bakker@logisticsdelta.example", Status = CustomerStatus.Active },
        new() { Name = "Retail Epsilon", Sector = "Retail", DataIsolation = DataIsolation.SharedRowLevelSecurity, RetentionDays = 90, DataResidency = "Netherlands", ContactName = "S. Meijer", ContactEmail = "s.meijer@retailepsilon.example", Status = CustomerStatus.Active },
        new() { Name = "Energy Zeta", Sector = "Energy", DataIsolation = DataIsolation.OwnSchema, RetentionDays = 90, DataResidency = "Netherlands", ContactName = "T. Visser", ContactEmail = "t.visser@energyzeta.example", Status = CustomerStatus.Active },
        new() { Name = "Education Eta", Sector = "Education", DataIsolation = DataIsolation.SharedRowLevelSecurity, RetentionDays = 30, DataResidency = "Netherlands", ContactName = "L. de Groot", ContactEmail = "l.degroot@educationeta.example", Status = CustomerStatus.Onboarding },
        new() { Name = "Insurer Theta", Sector = "Insurance", DataIsolation = DataIsolation.OwnDatabase, RetentionDays = 90, DataResidency = "Netherlands", ContactName = "A. Mulder", ContactEmail = "a.mulder@insurertheta.example", Status = CustomerStatus.Active },
        new() { Name = "Transport Iota", Sector = "Logistics", DataIsolation = DataIsolation.SharedRowLevelSecurity, RetentionDays = 30, DataResidency = "Netherlands", ContactName = "R. Bos", ContactEmail = "r.bos@transportiota.example", Status = CustomerStatus.Inactive },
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

    // Uit sampleCases in frontend/app/(protected)/cases/page.tsx, met de statussen uit de standaard-SLA
    // (New, Open, Waiting on customer, Resolved, Closed). Escalatie is een tier, geen status.
    // De SLA-timers vullen we niet zelf in: we spelen de stappen van het ticket af (aangemaakt, geopend,
    // geëscaleerd, wachten, opgelost) met dezelfde regels als de API (SlaTimers).
    // CreatedMinutesAgo  = hoe lang geleden het ticket is aangemaakt.
    // LastStepMinutesAgo = moment van de laatste stap: escalatie, wachten op de klant of oplossen.
    // Tier volgt TicketTiers.ForPriority: Critical op tier 3, High op minimaal tier 2. Een escalatie
    // begint ook daar, dus een High case gaat van tier 2 naar 3. De eigenaar heeft toegang tot de klant.
    private record MockCase(string Title, Severity Severity, string Customer, string Status,
        string? OwnerEmail, int Tier, int CreatedMinutesAgo, int AlertCount, int LastStepMinutesAgo,
        string? EscalatedByEmail = null, string? WaitingReason = null);

    private static readonly MockCase[] MockCases =
    [
        // Open: de afhandeltimer loopt (Critical: 4 uur op de 24/7-klok).
        new("Account compromise after phishing email", Severity.Critical, "Bank Alpha", TicketStatuses.Open, "l.smit@soc.example", 3, 200, 3, 6),
        // Nog geen eigenaar: ligt in de wachtrij van tier 3.
        new("Unusual data export to external IP", Severity.Critical, "Energy Zeta", TicketStatuses.Open, null, 3, 150, 5, 10),
        // New: de reactietimer loopt (High: 30 minuten).
        new("Suspicious sign-ins on admin portal", Severity.High, "Municipality Gamma", TicketStatuses.New, null, 2, 12, 2, 12),
        new("Malware detected on file server", Severity.High, "Bank Alpha", TicketStatuses.New, null, 2, 26, 1, 26),
        // Geëscaleerd en nog niet opgepakt: één naar de wachtrij van tier 3 en één naar die van tier 2.
        new("Backups being deleted on file server", Severity.High, "Care Beta", TicketStatuses.Open, null, 3, 300, 2, 7, "r.visser@soc.example"),
        new("Repeated failed logins on service account", Severity.Medium, "Municipality Gamma", TicketStatuses.Open, null, 2, 60 * 25, 3, 15, "s.bakker@soc.example"),
        // Afhandeltermijn (8 uur) overschreden.
        new("Suspected mailbox forwarding", Severity.High, "Insurer Theta", TicketStatuses.Open, "l.smit@soc.example", 3, 520, 4, 23),
        // Reactietermijn (30 minuten) overschreden.
        new("Exploit attempt on web application", Severity.High, "Insurer Theta", TicketStatuses.New, null, 2, 45, 1, 45),
        // Medium en Low lopen op de kantoortijden-klok.
        new("Credential stuffing on customer portal", Severity.Medium, "Retail Epsilon", TicketStatuses.Open, "s.bakker@soc.example", 1, 60 * 26, 7, 20),
        // Wacht op de klant: de afhandeltimer staat op pauze.
        new("Phishing campaign targeting finance team", Severity.Medium, "Logistics Delta", TicketStatuses.WaitingOnCustomer, "r.visser@soc.example", 2, 60 * 48, 6, 34,
            WaitingReason: "Asked the customer for the email headers of the reported messages."),
        new("Outdated VPN client on laptops", Severity.Low, "Education Eta", TicketStatuses.WaitingOnCustomer, "m.jansen@soc.example", 1, 60 * 24 * 4, 2, 51,
            WaitingReason: "The customer's system owner is rolling out the VPN client update."),
        new("Port scan from external host", Severity.Low, "Logistics Delta", TicketStatuses.New, null, 1, 69, 1, 69),
        // Afgehandeld.
        new("Brute force on RDP service", Severity.High, "Care Beta", TicketStatuses.Closed, "l.smit@soc.example", 3, 60 * 26, 3, 60 * 20),
        new("Malicious attachment blocked", Severity.Medium, "Bank Alpha", TicketStatuses.Resolved, "m.jansen@soc.example", 1, 60 * 48, 1, 60 * 22),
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

        // SLA-instellingen per klant. Geen eigen instellingen? Dan de standaard-SLA (net als SlaService).
        var slaSettings = await context.CustomerSlaSettings
            .Include(s => s.Targets)
            .ToDictionaryAsync(s => s.CustomerId);

        foreach (var mock in MockCases)
        {
            var customerId = customers[mock.Customer];
            var createdAt = now.AddMinutes(-mock.CreatedMinutesAgo);
            var lastStep = now.AddMinutes(-mock.LastStepMinutesAgo);
            var priority = TicketPriorities.FromSeverity(mock.Severity);
            var owner = UserOrNull(mock.OwnerEmail);
            var actor = owner ?? UserOrNull(mock.EscalatedByEmail) ?? fallbackUser;

            var ticket = new Ticket
            {
                Title = mock.Title,
                Description = $"Mock case: {mock.Title.ToLowerInvariant()} bij {mock.Customer}.",
                Status = TicketStatuses.New,
                Severity = mock.Severity,
                Priority = priority.ToString(),
                CreatedAt = createdAt,
                CustomerId = customerId,
                // Geëscaleerd? Dan begint hij één tier lager. Anders ligt hij meteen op het tier
                // van de mock (zo toegewezen door de Security Coordinator).
                Tier = mock.EscalatedByEmail != null ? mock.Tier - 1 : mock.Tier,
                // Beide timers starten bij het aanmaken, met de termijnen van de klant.
                Sla = SlaTimers.Start(createdAt, priority,
                    slaSettings.GetValueOrDefault(customerId) ?? SlaDefaults.For(customerId))
            };

            // History: hieruit leidt de API "last update" af.
            ticket.History.Add(new TicketHistory { Action = "Case created", Timestamp = createdAt, UserId = actor });

            // Zelfde regels als TicketsController.UpdateStatus: timers bijwerken en een regel in de geschiedenis.
            void ChangeStatus(string status, DateTime at, string? reason = null)
            {
                SlaTimers.ApplyStatusChange(ticket.Sla!, ticket.Status, status, at);
                ticket.History.Add(new TicketHistory
                {
                    Action = reason == null
                        ? $"Status changed from {ticket.Status} to {status}"
                        : $"Status changed from {ticket.Status} to {status}: {reason}",
                    Timestamp = at,
                    UserId = actor
                });
                ticket.Status = status;
                ticket.ClosedAt = status == TicketStatuses.Closed ? at : null;
            }

            // Een analist begint na een paar minuten met de analyse: de reactietimer stopt.
            if (mock.Status != TicketStatuses.New)
            {
                var openedAt = createdAt.AddMinutes(Math.Min(10, mock.CreatedMinutesAgo / 10.0));
                if (owner != null)
                {
                    ticket.AssignedUserId = owner;
                    ticket.History.Add(new TicketHistory { Action = $"Assigned to {OwnerName(mock.OwnerEmail!)}", Timestamp = openedAt, UserId = actor });
                }
                ChangeStatus(TicketStatuses.Open, openedAt);
            }

            // Escalatie: één tier omhoog, zonder eigenaar, zodat het hogere tier hem oppakt.
            if (mock.EscalatedByEmail != null)
            {
                var escalatedBy = users[mock.EscalatedByEmail];
                ticket.History.Add(new TicketHistory
                {
                    Action = $"Escalated from tier {ticket.Tier} to tier {ticket.Tier + 1}",
                    Timestamp = lastStep,
                    UserId = escalatedBy
                });
                ticket.Tier++;
                ticket.EscalatedByUserId = escalatedBy;
                ticket.AssignedUserId = null;
            }

            if (mock.Status == TicketStatuses.WaitingOnCustomer)
            {
                ChangeStatus(TicketStatuses.WaitingOnCustomer, lastStep, mock.WaitingReason);
            }

            if (mock.Status is TicketStatuses.Resolved or TicketStatuses.Closed)
            {
                ChangeStatus(TicketStatuses.Resolved, lastStep);
            }

            if (mock.Status == TicketStatuses.Closed)
            {
                ChangeStatus(TicketStatuses.Closed, lastStep);
            }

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
                    ClosedAt = now.AddDays(-day).AddHours(-(n * 3)).AddMinutes(30),
                    CustomerId = customers[customerNames[(day + n) % customerNames.Length]]
                });
            }
        }

        await context.SaveChangesAsync();
        logger.LogInformation("Historische mock-alerts aangemaakt.");
    }

    // Twee afgehandelde mock-cases onder legal hold, voor de retention-pagina.
    // Eenmalig: staat er nergens een hold en is er nooit een opgeheven, dan zetten we ze.
    // Zo komt een hold die iemand bewust heeft opgeheven niet terug bij de volgende start.
    private static async Task SeedLegalHoldsAsync(SocDbContext context, ILogger logger)
    {
        if (await context.Tickets.AnyAsync(t => t.LegalHoldSince != null) ||
            await context.AuditLogs.AnyAsync(a => a.Action == "Legal hold lifted"))
        {
            return;
        }

        (string Title, string Reason, int DaysAgo)[] holds =
        [
            ("Brute force on RDP service", "Regulator investigation", 12),
            ("Malicious attachment blocked", "Legal dispute with a supplier", 5),
        ];

        foreach (var (title, reason, daysAgo) in holds)
        {
            var ticket = await context.Tickets.FirstOrDefaultAsync(t => t.Title == title);
            if (ticket != null)
            {
                ticket.LegalHoldReason = reason;
                ticket.LegalHoldSince = DateTime.UtcNow.AddDays(-daysAgo);
            }
        }

        await context.SaveChangesAsync();
        logger.LogInformation("Mock legal holds gezet.");
    }

    // Naam van een mock-user op e-mailadres, voor leesbare regels in de geschiedenis.
    private static string OwnerName(string email) => MockUsers.First(u => u.Email == email).Name;

    // Eerdere versies schreven "Assigned to user <Guid>" in de geschiedenis.
    // Dit zet die regels om naar "Assigned to <naam>", zodat de timeline leesbaar is.
    private static async Task RepairAssignmentHistoryAsync(SocDbContext context, ILogger logger)
    {
        const string oldPrefix = "Assigned to user ";
        var rows = await context.TicketHistories
            .Where(h => h.Action.StartsWith(oldPrefix))
            .ToListAsync();
        if (rows.Count == 0)
        {
            return;
        }

        var names = await context.Users.ToDictionaryAsync(u => u.Id, u => u.Name);
        foreach (var row in rows)
        {
            if (Guid.TryParse(row.Action[oldPrefix.Length..], out var id) && names.TryGetValue(id, out var name))
            {
                row.Action = $"Assigned to {name}";
            }
        }

        await context.SaveChangesAsync();
        logger.LogInformation("{Count} toewijzingsregels in de geschiedenis leesbaar gemaakt.", rows.Count);
    }

    // Taken, sporen, chatberichten en bewijsbestanden voor de mock-cases.
    // Hoeveel taken af zijn, hangt af van de status van de case.
    // Guard: zijn er al taken, dan is dit blok al eens gedraaid.
    private static async Task SeedCaseWorkAsync(SocDbContext context, ILogger logger)
    {
        if (await context.CaseTasks.AnyAsync())
        {
            return;
        }

        var titles = MockCases.Select(c => c.Title).ToList();
        var tickets = await context.Tickets
            .Where(t => titles.Contains(t.Title))
            .ToListAsync();
        if (tickets.Count == 0)
        {
            return;
        }

        var users = await context.Users.ToDictionaryAsync(u => u.Email, u => u.Id);
        // Eén klantgebruiker per klant (de eerste), om als klant te reageren in de chat.
        var customerUsers = (await context.Users
                .Where(u => u.CustomerId != null)
                .Select(u => new { CustomerId = u.CustomerId!.Value, u.Id })
                .ToListAsync())
            .GroupBy(u => u.CustomerId)
            .ToDictionary(g => g.Key, g => g.First().Id);

        // Zonder de mock-Superuser zijn de mock-users er niet: dan niets doen.
        if (!users.TryGetValue("k.hendriks@soc.example", out var fallbackUser))
        {
            return;
        }

        // Id van een mock-user, of null als die (nog) niet bestaat.
        Guid? UserId(string? email) => email != null && users.TryGetValue(email, out var id) ? id : null;
        var now = DateTime.UtcNow;

        string[] playbook =
        [
            "Validate alert and confirm severity",
            "Collect related logs (last 72 hours)",
            "Contain affected account or host",
            "Inform customer contact via case chat",
            "Final report and lessons learned"
        ];

        for (var index = 0; index < MockCases.Length; index++)
        {
            var mock = MockCases[index];
            var ticket = tickets.FirstOrDefault(t => t.Title == mock.Title);
            if (ticket == null)
            {
                continue;
            }

            var analyst = UserId(mock.OwnerEmail) ?? UserId(mock.EscalatedByEmail) ?? fallbackUser;
            var lastStep = now.AddMinutes(-mock.LastStepMinutesAgo);

            // Hoeveel taken van het playbook zijn af?
            var doneCount = mock.Status switch
            {
                TicketStatuses.New => 0,
                TicketStatuses.Open => 2,
                TicketStatuses.WaitingOnCustomer => 3,
                _ => playbook.Length
            };

            // De afgevinkte taken verdelen over de tijd tussen aanmaken en de laatste stap.
            var span = lastStep - ticket.CreatedAt;
            for (var i = 0; i < playbook.Length; i++)
            {
                var done = i < doneCount;
                var completedAt = ticket.CreatedAt + span * ((i + 1) / (double)(playbook.Length + 1));
                context.CaseTasks.Add(new CaseTask
                {
                    TicketId = ticket.Id,
                    Title = playbook[i],
                    CreatedAt = ticket.CreatedAt.AddSeconds(i),
                    AssignedUserId = UserId(mock.OwnerEmail),
                    IsDone = done,
                    CompletedAt = done ? completedAt : null,
                    CompletedById = done ? analyst : null,
                    // De eerstvolgende open taak heeft een deadline over een uur.
                    DueAt = !done && i == doneCount && mock.Status != TicketStatuses.New ? now.AddHours(1) : null
                });
            }

            // Sporen: een extern IP-adres, en een host of account van de klant.
            var domain = mock.Customer.ToLowerInvariant().Replace(' ', '-') + ".example";
            context.Observables.Add(new Observable
            {
                TicketId = ticket.Id,
                Type = "IP address",
                Value = $"203.0.113.{20 + index}",
                Verdict = mock.Severity is Severity.Critical or Severity.High ? "Malicious" : "Suspicious",
                Context = "External source in the correlated alerts",
                CreatedAt = ticket.CreatedAt.AddMinutes(2),
                CreatedById = analyst
            });
            context.Observables.Add(new Observable
            {
                TicketId = ticket.Id,
                Type = index % 2 == 0 ? "User" : "Host",
                Value = index % 2 == 0 ? $"employee{index}@{domain}" : $"SRV-{index:D2}.{domain}",
                Verdict = "Affected",
                Context = "Asset of the customer involved in this case",
                CreatedAt = ticket.CreatedAt.AddMinutes(3),
                CreatedById = analyst
            });

            // Chat: alleen voor cases waar al aan gewerkt is.
            if (mock.Status != TicketStatuses.New)
            {
                context.Communications.Add(new Communication
                {
                    TicketId = ticket.Id,
                    UserId = analyst,
                    Message = "Started the analysis. Collecting the related logs now.",
                    IsInternal = true,
                    CreatedAt = ticket.CreatedAt.AddMinutes(5)
                });

                if (mock.WaitingReason != null)
                {
                    context.Communications.Add(new Communication
                    {
                        TicketId = ticket.Id,
                        UserId = analyst,
                        Message = mock.WaitingReason,
                        IsInternal = false,
                        CreatedAt = lastStep
                    });
                }

                // Heeft de klant een eigen account (Bank Alpha), dan reageert de klant ook.
                if (customerUsers.TryGetValue(ticket.CustomerId, out var customerUser))
                {
                    context.Communications.Add(new Communication
                    {
                        TicketId = ticket.Id,
                        UserId = analyst,
                        Message = "We are investigating this case. We will contact you before we change anything.",
                        IsInternal = false,
                        CreatedAt = ticket.CreatedAt.AddMinutes(8)
                    });
                    context.Communications.Add(new Communication
                    {
                        TicketId = ticket.Id,
                        UserId = customerUser,
                        Message = "Received, thank you. Our IT contact is available if you need anything.",
                        IsInternal = false,
                        CreatedAt = ticket.CreatedAt.AddMinutes(15)
                    });
                }

                // Bewijs: een kleine logexport als JSON.
                var content = System.Text.Encoding.UTF8.GetBytes(
                    $"{{\"case\":\"CASE-{ticket.Id:D4}\",\"customer\":\"{mock.Customer}\",\"events\":[{{\"time\":\"{ticket.CreatedAt:O}\",\"source\":\"SIEM\",\"message\":\"{mock.Title}\"}}]}}");
                context.EvidenceFiles.Add(new EvidenceFile
                {
                    TicketId = ticket.Id,
                    FileName = $"case-{ticket.Id:D4}-logs.json",
                    ContentType = "application/json",
                    SizeBytes = content.Length,
                    Content = content,
                    RetentionDays = 90,
                    UploadedAt = ticket.CreatedAt.AddMinutes(20),
                    UploadedById = analyst
                });
            }
        }

        await context.SaveChangesAsync();
        logger.LogInformation("Mock taken, sporen, chatberichten en bewijsbestanden aangemaakt.");
    }

    private static int ScoreFor(Severity severity) => severity switch
    {
        Severity.Critical => 95,
        Severity.High => 80,
        Severity.Medium => 55,
        _ => 25
    };
}
