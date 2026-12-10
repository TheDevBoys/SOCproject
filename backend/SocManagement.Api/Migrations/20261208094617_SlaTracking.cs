using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class SlaTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Oude SLA-rijen hebben geen bruikbare timers (de code maakte ze nooit aan).
            // Weg ermee; onderaan krijgt ieder ticket een nieuwe SLA.
            migrationBuilder.Sql("DELETE FROM [Slas];");

            migrationBuilder.DropColumn(
                name: "Deadline",
                table: "Slas");

            migrationBuilder.RenameColumn(
                name: "ResponseTimeInMinutes",
                table: "Slas",
                newName: "WarningThresholdPercent");

            migrationBuilder.AddColumn<string>(
                name: "BusinessDays",
                table: "Slas",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<TimeOnly>(
                name: "BusinessHoursEnd",
                table: "Slas",
                type: "time",
                nullable: false,
                defaultValue: new TimeOnly(0, 0, 0));

            migrationBuilder.AddColumn<TimeOnly>(
                name: "BusinessHoursStart",
                table: "Slas",
                type: "time",
                nullable: false,
                defaultValue: new TimeOnly(0, 0, 0));

            migrationBuilder.AddColumn<string>(
                name: "Clock",
                table: "Slas",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Priority",
                table: "Slas",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<double>(
                name: "ResolutionElapsedMinutes",
                table: "Slas",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResolutionRunningSince",
                table: "Slas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResolutionStoppedAt",
                table: "Slas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ResolutionTargetMinutes",
                table: "Slas",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<double>(
                name: "ResponseElapsedMinutes",
                table: "Slas",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResponseRunningSince",
                table: "Slas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResponseStoppedAt",
                table: "Slas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ResponseTargetMinutes",
                table: "Slas",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "CustomerSlaSettings",
                columns: table => new
                {
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    BusinessDays = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    BusinessHoursStart = table.Column<TimeOnly>(type: "time", nullable: false),
                    BusinessHoursEnd = table.Column<TimeOnly>(type: "time", nullable: false),
                    WarningThresholdPercent = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerSlaSettings", x => x.CustomerId);
                    table.ForeignKey(
                        name: "FK_CustomerSlaSettings_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SlaTargets",
                columns: table => new
                {
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    Priority = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ResponseMinutes = table.Column<int>(type: "int", nullable: false),
                    ResolutionMinutes = table.Column<int>(type: "int", nullable: false),
                    Clock = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    NormPercent = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SlaTargets", x => new { x.CustomerId, x.Priority });
                    table.ForeignKey(
                        name: "FK_SlaTargets_CustomerSlaSettings_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "CustomerSlaSettings",
                        principalColumn: "CustomerId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "Key", "Description", "IsAssignable", "Name" },
                values: new object[] { "sla.manage", "Change a customer's SLA settings: response and resolution times, clocks, business hours, warning threshold and target percentages. New values apply to new tickets only.", true, "Manage SLA settings" });

            // 1. Ticketstatussen omzetten naar de statussen uit de standaard-SLA.
            //    Investigating, Containment en Escalated betekenden allemaal "analist is bezig": Open.
            //    Escalatie is voortaan een tier, geen status.
            migrationBuilder.Sql(@"
UPDATE [Tickets] SET [Status] = N'Open'
WHERE [Status] NOT IN (N'New', N'Open', N'Waiting on customer', N'Resolved', N'Closed');");

            // 2. Prioriteit: één van de vier, met de juiste hoofdletters (de SLA leest de tekst als enum).
            //    Leeg of onbekend? Dan de ernst (Severity: 0 = Low, 1 = Medium, 2 = High, 3 = Critical).
            migrationBuilder.Sql(@"
UPDATE [Tickets] SET [Priority] = CASE
    WHEN [Priority] = N'Low' THEN N'Low'
    WHEN [Priority] = N'Medium' THEN N'Medium'
    WHEN [Priority] = N'High' THEN N'High'
    WHEN [Priority] = N'Critical' THEN N'Critical'
    ELSE CASE [Severity] WHEN 0 THEN N'Low' WHEN 1 THEN N'Medium' WHEN 2 THEN N'High' ELSE N'Critical' END
END;");

            // 3. Bestaande tickets krijgen een SLA met de standaardwaarden, die NU start
            //    (hoe lang ze al liepen weten we niet). De timers volgen de huidige status:
            //    New = beide lopen, Open = alleen afhandeling loopt, Waiting = afhandeling gepauzeerd,
            //    Resolved/Closed = beide gestopt.
            migrationBuilder.Sql(@"
INSERT INTO [Slas] (
    [TicketId], [Priority], [Clock], [ResponseTargetMinutes], [ResolutionTargetMinutes], [WarningThresholdPercent],
    [BusinessDays], [BusinessHoursStart], [BusinessHoursEnd],
    [ResponseElapsedMinutes], [ResponseRunningSince], [ResponseStoppedAt],
    [ResolutionElapsedMinutes], [ResolutionRunningSince], [ResolutionStoppedAt])
SELECT
    t.[Id],
    t.[Priority],
    CASE WHEN t.[Priority] IN (N'Critical', N'High') THEN N'TwentyFourSeven' ELSE N'BusinessHours' END,
    CASE t.[Priority] WHEN N'Critical' THEN 15 WHEN N'High' THEN 30 WHEN N'Medium' THEN 240 ELSE 600 END,
    CASE t.[Priority] WHEN N'Critical' THEN 240 WHEN N'High' THEN 480 WHEN N'Medium' THEN 1800 ELSE 3000 END,
    75,
    N'[""Monday"",""Tuesday"",""Wednesday"",""Thursday"",""Friday""]', '08:00', '18:00',
    0,
    CASE WHEN t.[Status] = N'New' THEN SYSUTCDATETIME() END,
    CASE WHEN t.[Status] <> N'New' THEN SYSUTCDATETIME() END,
    0,
    CASE WHEN t.[Status] IN (N'New', N'Open') THEN SYSUTCDATETIME() END,
    CASE WHEN t.[Status] IN (N'Resolved', N'Closed') THEN SYSUTCDATETIME() END
FROM [Tickets] t;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SlaTargets");

            migrationBuilder.DropTable(
                name: "CustomerSlaSettings");

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Key",
                keyValue: "sla.manage");

            migrationBuilder.DropColumn(
                name: "BusinessDays",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "BusinessHoursEnd",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "BusinessHoursStart",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "Clock",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "ResolutionElapsedMinutes",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "ResolutionRunningSince",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "ResolutionStoppedAt",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "ResolutionTargetMinutes",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "ResponseElapsedMinutes",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "ResponseRunningSince",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "ResponseStoppedAt",
                table: "Slas");

            migrationBuilder.DropColumn(
                name: "ResponseTargetMinutes",
                table: "Slas");

            migrationBuilder.RenameColumn(
                name: "WarningThresholdPercent",
                table: "Slas",
                newName: "ResponseTimeInMinutes");

            migrationBuilder.AddColumn<DateTime>(
                name: "Deadline",
                table: "Slas",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));
        }
    }
}
