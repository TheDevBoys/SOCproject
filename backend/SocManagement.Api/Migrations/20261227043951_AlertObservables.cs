using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AlertObservables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "TicketId",
                table: "Observables",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "AlertId",
                table: "Observables",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Observables_AlertId",
                table: "Observables",
                column: "AlertId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Observables_Owner",
                table: "Observables",
                sql: "([TicketId] IS NULL AND [AlertId] IS NOT NULL) OR ([TicketId] IS NOT NULL AND [AlertId] IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_Observables_Alerts_AlertId",
                table: "Observables",
                column: "AlertId",
                principalTable: "Alerts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Observables_Alerts_AlertId",
                table: "Observables");

            migrationBuilder.DropIndex(
                name: "IX_Observables_AlertId",
                table: "Observables");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Observables_Owner",
                table: "Observables");

            migrationBuilder.Sql("DELETE FROM [Observables] WHERE [TicketId] IS NULL;");

            migrationBuilder.DropColumn(
                name: "AlertId",
                table: "Observables");

            migrationBuilder.AlterColumn<int>(
                name: "TicketId",
                table: "Observables",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
