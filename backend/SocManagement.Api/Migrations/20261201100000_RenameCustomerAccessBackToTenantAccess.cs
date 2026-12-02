using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <summary>
    /// Zorgt dat er weer één tabel TenantAccesses is, zoals de rest van het team gebruikt.
    ///
    /// Waarom zo ingewikkeld? De gedeelde database kan in verschillende toestanden zijn:
    /// 1. Alleen CustomerAccesses bestaat (na de migratie RenameTenantAccessToCustomerAccess)
    ///    -> tabel terug hernoemen naar TenantAccesses.
    /// 2. Beide tabellen bestaan (iemand heeft TenantAccesses opnieuw aangemaakt)
    ///    -> rijen die nog ontbreken overzetten naar TenantAccesses, daarna CustomerAccesses weg.
    /// 3. Alleen TenantAccesses bestaat -> niets overzetten.
    /// Daarna wordt gecontroleerd of TenantAccesses de juiste sleutel, index en foreign keys heeft.
    /// </summary>
    public partial class RenameCustomerAccessBackToTenantAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Situatie 1: alleen CustomerAccesses -> terug hernoemen.
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'[CustomerAccesses]', N'U') IS NOT NULL AND OBJECT_ID(N'[TenantAccesses]', N'U') IS NULL
BEGIN
    IF OBJECT_ID(N'[FK_CustomerAccesses_Customers_CustomerId]', N'F') IS NOT NULL
        ALTER TABLE [CustomerAccesses] DROP CONSTRAINT [FK_CustomerAccesses_Customers_CustomerId];
    IF OBJECT_ID(N'[FK_CustomerAccesses_Users_UserId]', N'F') IS NOT NULL
        ALTER TABLE [CustomerAccesses] DROP CONSTRAINT [FK_CustomerAccesses_Users_UserId];
    IF OBJECT_ID(N'[PK_CustomerAccesses]', N'PK') IS NOT NULL
        ALTER TABLE [CustomerAccesses] DROP CONSTRAINT [PK_CustomerAccesses];
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CustomerAccesses_CustomerId')
        DROP INDEX [IX_CustomerAccesses_CustomerId] ON [CustomerAccesses];
    EXEC sp_rename N'[CustomerAccesses]', N'TenantAccesses', 'OBJECT';
END");

            // Situatie 2: beide tabellen -> ontbrekende rijen overzetten, daarna CustomerAccesses weg.
            // GrantedAt wordt alleen meegenomen als TenantAccesses die kolom heeft.
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'[CustomerAccesses]', N'U') IS NOT NULL AND OBJECT_ID(N'[TenantAccesses]', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'TenantAccesses', N'GrantedAt') IS NOT NULL
        EXEC(N'INSERT INTO [TenantAccesses] ([UserId], [CustomerId], [GrantedAt])
               SELECT c.[UserId], c.[CustomerId], c.[GrantedAt] FROM [CustomerAccesses] c
               WHERE NOT EXISTS (SELECT 1 FROM [TenantAccesses] t
                                 WHERE t.[UserId] = c.[UserId] AND t.[CustomerId] = c.[CustomerId]);');
    ELSE
        EXEC(N'INSERT INTO [TenantAccesses] ([UserId], [CustomerId])
               SELECT c.[UserId], c.[CustomerId] FROM [CustomerAccesses] c
               WHERE NOT EXISTS (SELECT 1 FROM [TenantAccesses] t
                                 WHERE t.[UserId] = c.[UserId] AND t.[CustomerId] = c.[CustomerId]);');

    DROP TABLE [CustomerAccesses];
END");

            // Daarna: TenantAccesses moet de sleutel, index en foreign keys hebben die EF verwacht.
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'[TenantAccesses]', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE type = 'PK' AND parent_object_id = OBJECT_ID(N'[TenantAccesses]'))
        ALTER TABLE [TenantAccesses] ADD CONSTRAINT [PK_TenantAccesses] PRIMARY KEY ([UserId], [CustomerId]);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TenantAccesses_CustomerId' AND object_id = OBJECT_ID(N'[TenantAccesses]'))
        CREATE INDEX [IX_TenantAccesses_CustomerId] ON [TenantAccesses] ([CustomerId]);

    IF OBJECT_ID(N'[FK_TenantAccesses_Customers_CustomerId]', N'F') IS NULL
        ALTER TABLE [TenantAccesses] ADD CONSTRAINT [FK_TenantAccesses_Customers_CustomerId]
            FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE;

    IF OBJECT_ID(N'[FK_TenantAccesses_Users_UserId]', N'F') IS NULL
        ALTER TABLE [TenantAccesses] ADD CONSTRAINT [FK_TenantAccesses_Users_UserId]
            FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE;
END");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Bewust leeg: we willen nooit meer terug naar CustomerAccesses.
        }
    }
}
