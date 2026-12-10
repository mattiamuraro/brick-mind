using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrickMind.MigrationService.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaygroundBuildVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BuildVersion",
                schema: "playground",
                table: "Projects",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // I progetti già completati hanno un progetto completo: è la loro prima versione.
            migrationBuilder.Sql("UPDATE [playground].[Projects] SET [BuildVersion] = 1 WHERE [BuildJson] IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuildVersion",
                schema: "playground",
                table: "Projects");
        }
    }
}
