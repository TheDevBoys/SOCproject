using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class ExtendRetentionPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "RetentionPeriodInDays",
                table: "RetentionPolicies",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<bool>(
                name: "CanOverride",
                table: "RetentionPolicies",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "CountedFrom",
                table: "RetentionPolicies",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "DataType",
                table: "RetentionPolicies",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RetentionNote",
                table: "RetentionPolicies",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WhenExpired",
                table: "RetentionPolicies",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                // Geldige enum-waarde voor bestaande rijen; "" kan EF niet terug omzetten.
                defaultValue: "Delete");

            // Bestaande rijen hebben nu allemaal DataType = "", en dan faalt de unique index.
            // Geef ze eerst elk een unieke naam op basis van hun Id.
            migrationBuilder.Sql(
                "UPDATE RetentionPolicies SET DataType = CONCAT('Policy ', Id) WHERE DataType = ''");

            migrationBuilder.CreateIndex(
                name: "IX_RetentionPolicies_DataType",
                table: "RetentionPolicies",
                column: "DataType",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RetentionPolicies_DataType",
                table: "RetentionPolicies");

            migrationBuilder.DropColumn(
                name: "CanOverride",
                table: "RetentionPolicies");

            migrationBuilder.DropColumn(
                name: "CountedFrom",
                table: "RetentionPolicies");

            migrationBuilder.DropColumn(
                name: "DataType",
                table: "RetentionPolicies");

            migrationBuilder.DropColumn(
                name: "RetentionNote",
                table: "RetentionPolicies");

            migrationBuilder.DropColumn(
                name: "WhenExpired",
                table: "RetentionPolicies");

            migrationBuilder.AlterColumn<int>(
                name: "RetentionPeriodInDays",
                table: "RetentionPolicies",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
