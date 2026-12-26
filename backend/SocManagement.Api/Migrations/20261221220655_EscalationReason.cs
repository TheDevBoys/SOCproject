using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class EscalationReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "TicketHistories",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            // Bestaande escalaties (#127) hadden de reden achter de tekst: "Escalated from tier 1 to tier 2: <reden>".
            // Die reden verhuist naar de nieuwe kolom, zodat klanten hem niet meer zien (#162).
            migrationBuilder.Sql(@"
                UPDATE [TicketHistories]
                SET [Reason] = LEFT(SUBSTRING([Action], CHARINDEX(': ', [Action]) + 2, 4000), 500),
                    [Action] = LEFT([Action], CHARINDEX(': ', [Action]) - 1)
                WHERE [Action] LIKE 'Escalated from tier [12] to tier [23]: %';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE [TicketHistories]
                SET [Action] = [Action] + ': ' + [Reason]
                WHERE [Reason] IS NOT NULL;");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "TicketHistories");
        }
    }
}
