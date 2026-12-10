using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrickMind.MigrationService.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaygroundBrief : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BriefJson",
                schema: "playground",
                table: "Projects",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BriefJson",
                schema: "playground",
                table: "Projects");
        }
    }
}
