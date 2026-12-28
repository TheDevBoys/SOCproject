using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Models;

namespace SocManagement.Api.Data;

public class SocDbContext(DbContextOptions<SocDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Ticket> Tickets => Set<Ticket>();

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<Communication> Communications => Set<Communication>();
    public DbSet<TicketHistory> TicketHistories => Set<TicketHistory>();
    public DbSet<TicketHandover> TicketHandovers => Set<TicketHandover>();
    public DbSet<IncidentReport> IncidentReports => Set<IncidentReport>();
    public DbSet<SLA> Slas => Set<SLA>();
    public DbSet<CustomerSlaSettings> CustomerSlaSettings => Set<CustomerSlaSettings>();
    public DbSet<SlaTarget> SlaTargets => Set<SlaTarget>();
    public DbSet<RetentionPolicy> RetentionPolicies => Set<RetentionPolicy>();
    public DbSet<TenantAccess> TenantAccesses => Set<TenantAccess>();
    public DbSet<UserInvitation> UserInvitations => Set<UserInvitation>();
    public DbSet<AccessRequest> AccessRequests => Set<AccessRequest>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<CaseTask> CaseTasks => Set<CaseTask>();
    public DbSet<Observable> Observables => Set<Observable>();
    public DbSet<EvidenceFile> EvidenceFiles => Set<EvidenceFile>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    

        protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.Property(u => u.Email)
                .HasMaxLength(254)
                .IsRequired();

            entity.HasIndex(u => u.Email)
                .IsUnique();

            entity.Property(u => u.Name)
                .HasMaxLength(100);

            entity.Property(u => u.MfaSecret)
                .HasMaxLength(512);

            entity.Property(u => u.SecurityStamp)
                .HasMaxLength(64)
                .IsRequired()
                .IsConcurrencyToken();

            entity.HasOne(u => u.AccessRole).WithMany()
                .HasForeignKey(u => u.RoleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(u => u.DirectPermissions).WithMany()
                .UsingEntity("UserPermissions");

            entity.Property(u => u.Status)
                .HasConversion<string>()
                .HasMaxLength(20);
                
            // Klantgebruiker -> klant. Restrict: een klant met accounts kan niet zomaar
            // verwijderd worden, en voorkomt meerdere cascade-paden naar TenantAccesses.
            entity.HasOne(u => u.Customer)
                .WithMany(c => c.Users)
                .HasForeignKey(u => u.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.Property(c => c.Name)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(c => c.Sector).HasMaxLength(100);
            entity.Property(c => c.DataResidency).HasMaxLength(50);
            entity.Property(c => c.ContactName).HasMaxLength(100);
            entity.Property(c => c.ContactEmail).HasMaxLength(254);

            // Enums als tekst opslaan, net als User.Status.
            // 30 tekens: "SharedRowLevelSecurity" is 22 lang, met wat ruimte.
            entity.Property(c => c.DataIsolation)
                .HasConversion<string>()
                .HasMaxLength(30);

            entity.Property(c => c.Status)
                .HasConversion<string>()
                .HasMaxLength(20);
        });

        modelBuilder.Entity<RetentionPolicy>(entity =>
        {
            entity.Property(r => r.DataType)
                .HasMaxLength(100)
                .IsRequired();

            // Eén beleid per soort data.
            entity.HasIndex(r => r.DataType)
                .IsUnique();

            entity.Property(r => r.RetentionNote).HasMaxLength(100);
            entity.Property(r => r.CountedFrom).HasMaxLength(100);

            entity.Property(r => r.WhenExpired)
                .HasConversion<string>()
                .HasMaxLength(20);
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.Property(role => role.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
            entity.Property(role => role.Key).HasMaxLength(20);
            entity.HasIndex(role => role.Key).IsUnique();
            entity.Property(role => role.Name).HasMaxLength(100);
            entity.HasMany(role => role.Permissions).WithMany()
                .UsingEntity("RolePermissions");
        });

        modelBuilder.Entity<Permission>(entity =>
        {
            entity.HasKey(permission => permission.Key);
            entity.Property(permission => permission.Key).HasMaxLength(64);
            entity.Property(permission => permission.Name).HasMaxLength(100);
            entity.Property(permission => permission.Description).HasMaxLength(500);
            entity.HasData(PermissionSeed());
        });

        modelBuilder.Entity<UserInvitation>(entity =>
        {
            entity.Property(i => i.TokenHash)
                .HasMaxLength(64)
                .IsRequired();

            entity.HasIndex(i => i.TokenHash)
                .IsUnique();

            entity.HasOne(i => i.User)
                .WithMany()
                .HasForeignKey(i => i.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TenantAccess>(entity =>
        {
            entity.HasKey(t => new { t.UserId, t.CustomerId });

            entity.HasOne(t => t.User)
                .WithMany(u => u.TenantAccesses)
                .HasForeignKey(t => t.UserId);

            entity.HasOne(t => t.Customer)
                .WithMany(c => c.TenantAccesses)
                .HasForeignKey(t => t.CustomerId);

            entity.Property(t => t.AccessLevel)
                .HasConversion<string>()
                .HasMaxLength(20);

            // Tweede relatie naar Users. Restrict: SQL Server staat geen twee
            // cascade-paden van Users naar TenantAccesses toe.
            entity.HasOne(t => t.GrantedBy)
                .WithMany()
                .HasForeignKey(t => t.GrantedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AccessRequest>(entity =>
        {
            entity.Property(r => r.Reason)
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(r => r.DurationNote).HasMaxLength(100);

            entity.Property(r => r.Status)
                .HasConversion<string>()
                .HasMaxLength(20);

            // Aanvrager weg = aanvraag weg (Cascade). De andere twee relaties op Restrict,
            // om meerdere cascade-paden naar AccessRequests te voorkomen.
            entity.HasOne(r => r.User)
                .WithMany()
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(r => r.DecidedBy)
                .WithMany()
                .HasForeignKey(r => r.DecidedById)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.Customer)
                .WithMany()
                .HasForeignKey(r => r.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            // De pagina toont alleen open aanvragen: daar filteren we het vaakst op.
            entity.HasIndex(r => r.Status);
        });

        modelBuilder.Entity<UserSession>(entity =>
        {
            entity.Property(s => s.UserAgent).HasMaxLength(512).IsRequired();
            entity.Property(s => s.DeviceType).HasMaxLength(20).IsRequired();
            entity.Property(s => s.OperatingSystem).HasMaxLength(50).IsRequired();
            entity.Property(s => s.Browser).HasMaxLength(50).IsRequired();
            entity.Property(s => s.DeviceModel).HasMaxLength(50);
            entity.Property(s => s.IpAddress).HasMaxLength(45);
            entity.Property(s => s.Country).HasMaxLength(100);

            entity.HasOne(s => s.User)
                .WithMany()
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(s => new { s.UserId, s.ExpiresAt });
            entity.HasIndex(s => s.ExpiresAt);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable(table => table.HasTrigger("TR_AuditLogs_AppendOnly"));

            entity.Property(a => a.ActorName).HasMaxLength(Services.AuditService.ActorNameMaxLength).IsRequired();
            entity.Property(a => a.Action).HasMaxLength(Services.AuditService.ActionMaxLength).IsRequired();
            entity.Property(a => a.TargetType).HasMaxLength(Services.AuditService.TargetTypeMaxLength);
            entity.Property(a => a.TargetId).HasMaxLength(Services.AuditService.TargetIdMaxLength);
            entity.Property(a => a.TargetName).HasMaxLength(Services.AuditService.TargetNameMaxLength);
            entity.Property(a => a.IpAddress).HasMaxLength(Services.AuditService.IpAddressMaxLength);
            entity.Property(a => a.Details).HasMaxLength(Services.AuditService.DetailsMaxLength);

            entity.Property(a => a.Category)
                .HasConversion<string>()
                .HasMaxLength(30);

            // SetNull: een audit-regel moet het verwijderen van een user of klant overleven.
            entity.HasOne(a => a.Actor)
                .WithMany()
                .HasForeignKey(a => a.ActorId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(a => a.Customer)
                .WithMany()
                .HasForeignKey(a => a.CustomerId)
                .OnDelete(DeleteBehavior.SetNull);

            // De pagina sorteert en filtert altijd op tijd (nieuwste eerst, "Last 24 hours").
            entity.HasIndex(a => a.OccurredAt);
            entity.HasIndex(a => new { a.CustomerId, a.OccurredAt });
            entity.HasIndex(a => new { a.ActorId, a.OccurredAt });
            entity.HasIndex(a => new { a.Category, a.OccurredAt });
        });

        modelBuilder.Entity<Ticket>(entity =>
        {
            entity.Property(t => t.LegalHoldReason).HasMaxLength(300);
            entity.Property(t => t.Status).HasMaxLength(30);
            entity.Property(t => t.Priority).HasMaxLength(20);
            entity.HasIndex(t => new { t.Status, t.ClosedAt });
            entity.HasIndex(t => new { t.CustomerId, t.CreatedAt });
        });

        modelBuilder.Entity<Alert>(entity =>
        {
            entity.Property(a => a.Description).HasMaxLength(2000);
            entity.Property(a => a.ExternalId).HasMaxLength(64);
            entity.Property(a => a.Status).HasMaxLength(30);
            entity.HasIndex(a => new { a.CustomerId, a.ExternalId })
                .IsUnique()
                .HasFilter("[ExternalId] IS NOT NULL");
            entity.HasIndex(a => new { a.Status, a.ClosedAt });
            entity.HasIndex(a => new { a.CustomerId, a.Timestamp });
            entity.HasIndex(a => a.Timestamp);
        });

        modelBuilder.Entity<PasswordResetToken>(entity =>
        {
            entity.Property(t => t.TokenHash)
                .HasMaxLength(64)
                .IsRequired();

            entity.HasIndex(t => t.TokenHash)
                .IsUnique();

            entity.HasIndex(t => new { t.UserId, t.CreatedAt });

            entity.HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Case-detail: taken, sporen en bewijs. Ticket weg = alles van die case weg (Cascade).
        // Relaties naar Users op Restrict: SQL Server staat geen meerdere cascade-paden toe,
        // en een gebruiker met werk in een case mag niet stilletjes verdwijnen.
        // Alles op Restrict: de tijdlijnregel hangt al via cascade aan het ticket, en SQL Server
        // staat geen tweede cascade-pad naar dezelfde tabel toe. RetentionService verwijdert
        // overdrachten daarom zelf, na de tijdlijn en voor het ticket.
        modelBuilder.Entity<TicketHandover>(entity =>
        {
            entity.Property(h => h.Explanation).HasMaxLength(TicketHandover.MaxTextLength).IsRequired();
            entity.Property(h => h.AttentionPoints).HasMaxLength(TicketHandover.MaxTextLength);

            entity.HasOne(h => h.Ticket)
                .WithMany()
                .HasForeignKey(h => h.TicketId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(h => h.FromUser)
                .WithMany()
                .HasForeignKey(h => h.FromUserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(h => h.ToUser)
                .WithMany()
                .HasForeignKey(h => h.ToUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<IncidentReport>(entity =>
        {
            entity.Property(r => r.Summary).HasMaxLength(IncidentReport.MaxTextLength).IsRequired();
            entity.Property(r => r.Recommendations).HasMaxLength(IncidentReport.MaxTextLength);

            entity.HasOne(r => r.Ticket)
                .WithOne(t => t.Report)
                .HasForeignKey<IncidentReport>(r => r.TicketId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.CreatedBy)
                .WithMany()
                .HasForeignKey(r => r.CreatedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TicketHistory>()
            .Property(h => h.Reason)
            .HasMaxLength(DTOs.EscalateTicketDto.MaxReasonLength);

        modelBuilder.Entity<TicketHistory>()
            .HasOne(h => h.Handover)
            .WithMany()
            .HasForeignKey(h => h.HandoverId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CaseTask>(entity =>
        {
            entity.Property(t => t.Title).HasMaxLength(200).IsRequired();

            entity.HasOne(t => t.Ticket)
                .WithMany(ticket => ticket.Tasks)
                .HasForeignKey(t => t.TicketId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(t => t.AssignedUser)
                .WithMany()
                .HasForeignKey(t => t.AssignedUserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(t => t.CompletedBy)
                .WithMany()
                .HasForeignKey(t => t.CompletedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Observable>(entity =>
        {
            entity.Property(o => o.Type).HasMaxLength(30).IsRequired();
            entity.Property(o => o.Value).HasMaxLength(ObservableTypes.MaxValueLength).IsRequired();
            entity.Property(o => o.Verdict).HasMaxLength(20).IsRequired();
            entity.HasIndex(o => o.Value);
            entity.Property(o => o.Context).HasMaxLength(300);

            entity.HasOne(o => o.Ticket)
                .WithMany(ticket => ticket.Observables)
                .HasForeignKey(o => o.TicketId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(o => o.Alert)
                .WithMany(alert => alert.Observables)
                .HasForeignKey(o => o.AlertId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(table => table.HasCheckConstraint("CK_Observables_Owner",
                "([TicketId] IS NULL AND [AlertId] IS NOT NULL) OR ([TicketId] IS NOT NULL AND [AlertId] IS NULL)"));

            entity.HasOne(o => o.CreatedBy)
                .WithMany()
                .HasForeignKey(o => o.CreatedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EvidenceFile>(entity =>
        {
            entity.Property(e => e.FileName).HasMaxLength(255).IsRequired();
            entity.Property(e => e.ContentType).HasMaxLength(100).IsRequired();

            entity.HasOne(e => e.Ticket)
                .WithMany(ticket => ticket.Evidence)
                .HasForeignKey(e => e.TicketId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.UploadedBy)
                .WithMany()
                .HasForeignKey(e => e.UploadedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // SLA-instellingen per klant: maximaal één rij per klant, met de klant als sleutel.
        modelBuilder.Entity<CustomerSlaSettings>(entity =>
        {
            entity.HasKey(s => s.CustomerId);

            entity.HasOne(s => s.Customer)
                .WithOne(c => c.SlaSettings)
                .HasForeignKey<CustomerSlaSettings>(s => s.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(s => s.Targets)
                .WithOne()
                .HasForeignKey(t => t.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);

            // Dagen als leesbare tekst opslaan: ["Monday","Tuesday",...].
            entity.PrimitiveCollection(s => s.BusinessDays)
                .ElementType(e => e.HasConversion<string>());
        });

        modelBuilder.Entity<SlaTarget>(entity =>
        {
            entity.HasKey(t => new { t.CustomerId, t.Priority });
            entity.Property(t => t.Priority).HasConversion<string>().HasMaxLength(20);
            entity.Property(t => t.Clock).HasConversion<string>().HasMaxLength(20);
        });

        // SLA-timers van een ticket.
        modelBuilder.Entity<SLA>(entity =>
        {
            entity.Property(s => s.Priority).HasConversion<string>().HasMaxLength(20);
            entity.Property(s => s.Clock).HasConversion<string>().HasMaxLength(20);
            entity.PrimitiveCollection(s => s.BusinessDays)
                .ElementType(e => e.HasConversion<string>());
        });
    }

    private static Permission[] PermissionSeed()
    {
        Permission[] permissions =
        [
            new()
            {
                Key = Auth.Permissions.Roles.Manage,
                Name = "Manage roles",
                Description = "Create roles, edit role names and permissions, assign roles and direct permissions to users, and manage user access to customers. Reserved for Superusers.",
                IsAssignable = false
            },
            new()
            {
                Key = Auth.Permissions.Users.Read,
                Name = "View users",
                Description = "View the user list and other users’ account details."
            },
            new()
            {
                Key = Auth.Permissions.Users.ResetMfa,
                Name = "Reset MFA",
                Description = "Reset another user's multi-factor authentication after verifying their identity. Requires step-up verification and is reserved for Superusers; you can never reset your own MFA.",
                IsAssignable = false
            },
            new()
            {
                Key = Auth.Permissions.Users.Create,
                Name = "Create users",
                Description = "Create user accounts directly. Without role management, you can only assign Tier 1 and must have all its permissions."
            },
            new()
            {
                Key = Auth.Permissions.Users.Update,
                Name = "Edit users",
                Description = "Change users’ names and email addresses, and deactivate or reactivate accounts other than Superusers. Editing a Superuser or changing a role or customer assignment requires role management."
            },
            new()
            {
                Key = Auth.Permissions.Users.Delete,
                Name = "Delete users",
                Description = "Delete other users’ accounts, except Superusers and users with assigned tickets, ticket messages or ticket history."
            },
            new()
            {
                Key = Auth.Permissions.Users.Invite,
                Name = "Invite users",
                Description = "Send account invitations by email. Without role management, you can only assign Tier 1 and must have all its permissions."
            },
            new()
            {
                Key = Auth.Permissions.Customers.Read,
                Name = "View customers",
                Description = "View the customer list and individual customer details."
            },
            new()
            {
                Key = Auth.Permissions.Customers.Create,
                Name = "Create customers",
                Description = "Create customer records."
            },
            new()
            {
                Key = Auth.Permissions.Customers.Update,
                Name = "Edit customers",
                Description = "Change customer details and status, including deactivating a customer."
            },
            new()
            {
                Key = Auth.Permissions.Evidence.Download,
                Name = "Download evidence",
                Description = "Download evidence files. Also requires Full access to the customer.",
                IsAssignable = true
            },
            new()
            {
                Key = Auth.Permissions.Evidence.DownloadSensitive,
                Name = "Download sensitive evidence",
                Description = "Download evidence files that are marked as sensitive. Also requires Download evidence.",
                IsAssignable = true
            },
            new()
            {
                Key = Auth.Permissions.Tickets.Read,
                Name = "View tickets",
                Description = "View the ticket list and individual ticket details."
            },
            new()
            {
                Key = Auth.Permissions.Tickets.Create,
                Name = "Create tickets",
                Description = "Create tickets for existing customers and optionally assign them to an existing user."
            },
            new()
            {
                Key = Auth.Permissions.Tickets.Update,
                Name = "Update tickets",
                Description = "Change the status of a ticket and escalate it to the next tier."
            },
            new()
            {
                Key = Auth.Permissions.Tickets.Assign,
                Name = "Assign tickets",
                Description = "Assign a ticket to an analyst or remove the assignment."
            },
            new()
            {
                Key = Auth.Permissions.Alerts.Read,
                Name = "View alerts",
                Description = "View the alert queue and individual alert details."
            },
            new()
            {
                Key = Auth.Permissions.Alerts.Create,
                Name = "Create alerts",
                Description = "Submit new alerts, for example from security tooling."
            },
            new()
            {
                Key = Auth.Permissions.Alerts.Triage,
                Name = "Triage alerts",
                Description = "Assign alerts, promote them to a case, link them to an existing case or close them as false positive."
            },
            new()
            {
                Key = Auth.Permissions.Sla.Manage,
                Name = "Manage SLA settings",
                Description = "Change a customer's SLA settings: response and resolution times, clocks, business hours, warning threshold and target percentages. New values apply to new tickets only."
            },
            new()
            {
                Key = Auth.Permissions.Audit.Read,
                Name = "View audit log",
                Description = "View the audit log: sign-ins, changes to users, roles and customer access, and other recorded actions."
            },
            new()
            {
                Key = Auth.Permissions.Retention.Read,
                Name = "View retention policy",
                Description = "View how long alerts, cases and logs are kept per customer."
            },
            new()
            {
                Key = Auth.Permissions.Retention.Manage,
                Name = "Manage legal holds",
                Description = "Set and lift legal holds on cases, so they are excluded from automatic deletion."
            },
            new()
            {
                Key = Auth.Permissions.Reports.Read,
                Name = "View reports",
                Description = "View and export SOC reports with alert and case statistics for the customers you have access to."
            }
        ];

        if (!permissions.Select(permission => permission.Key).Order(StringComparer.Ordinal)
                .SequenceEqual(Auth.Permissions.All.Order(StringComparer.Ordinal)))
        {
            throw new InvalidOperationException("Every supported permission needs exactly one seeded definition.");
        }

        return permissions;
    }
}