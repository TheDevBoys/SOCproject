using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class RemoveCustomerSlaProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Het SLA-profiel (vrije tekst, bijvoorbeeld "Premium 24/7") is vervangen door de
            // SLA-instellingen per klant in CustomerSlaSettings (standaard-SLA, "Aanpassen per klantorganisatie").
            migrationBuilder.DropColumn(
                name: "SlaProfile",
                table: "Customers");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SlaProfile",
                table: "Customers",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");
        }
    }
}
