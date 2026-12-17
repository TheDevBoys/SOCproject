using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    // Standaardrechten per rol. Tot nu toe kregen de rollen geen rechten en moest een superuser
    // alles met de hand aanzetten; zonder ticket.update kon een analist een case niet eens oppakken.
    // Alleen ontbrekende rechten worden toegevoegd en er wordt niets weggehaald. Dit draait één keer
    // per database, dus wat een superuser daarna uitzet, blijft uit.
    // De superuser staat er niet in: die mag al alles.
    public partial class DefaultRolePermissions : Migration
    {
        private const string Defaults = @"
            (VALUES
                -- Analisten: cases en alerts behandelen. Het tier van de case bepaalt wat ze mogen wijzigen.
                ('Tier1', 'ticket.read'), ('Tier1', 'ticket.create'), ('Tier1', 'ticket.update'), ('Tier1', 'ticket.assign'),
                ('Tier1', 'alert.read'), ('Tier1', 'alert.triage'), ('Tier1', 'evidence.download'),
                ('Tier2', 'ticket.read'), ('Tier2', 'ticket.create'), ('Tier2', 'ticket.update'), ('Tier2', 'ticket.assign'),
                ('Tier2', 'alert.read'), ('Tier2', 'alert.triage'), ('Tier2', 'evidence.download'),
                ('Tier3', 'ticket.read'), ('Tier3', 'ticket.create'), ('Tier3', 'ticket.update'), ('Tier3', 'ticket.assign'),
                ('Tier3', 'alert.read'), ('Tier3', 'alert.triage'), ('Tier3', 'evidence.download'),
                -- Accountmanager: gebruikers en klanten beheren, geen cases.
                ('AccountManager', 'user.read'), ('AccountManager', 'user.create'), ('AccountManager', 'user.update'),
                ('AccountManager', 'user.invite'), ('AccountManager', 'customer.read'), ('AccountManager', 'customer.create'),
                ('AccountManager', 'customer.update'),
                -- Klant: de eigen cases bekijken.
                ('Customer', 'ticket.read')
            ) AS d (RoleKey, PermissionKey)";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($@"
                INSERT INTO [RolePermissions] ([PermissionsKey], [RoleId])
                SELECT p.[Key], r.[Id]
                FROM {Defaults}
                JOIN [Roles] AS r ON r.[Key] = d.RoleKey
                JOIN [Permissions] AS p ON p.[Key] = d.PermissionKey
                WHERE NOT EXISTS (
                    SELECT 1 FROM [RolePermissions] AS x
                    WHERE x.[RoleId] = r.[Id] AND x.[PermissionsKey] = p.[Key]);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Terug naar lege rollen voor deze combinaties. Een recht dat een superuser al vóór
            // deze migratie had aangezet, is niet van een standaardrecht te onderscheiden en gaat ook weg.
            migrationBuilder.Sql($@"
                DELETE x
                FROM [RolePermissions] AS x
                JOIN [Roles] AS r ON r.[Id] = x.[RoleId]
                JOIN {Defaults} ON d.RoleKey = r.[Key] AND d.PermissionKey = x.[PermissionsKey];");
        }
    }
}
