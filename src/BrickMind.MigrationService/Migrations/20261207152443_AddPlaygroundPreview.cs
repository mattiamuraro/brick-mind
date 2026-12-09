using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrickMind.MigrationService.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaygroundPreview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PreviewSceneJson",
                schema: "playground",
                table: "Projects",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreviewVersion",
                schema: "playground",
                table: "Projects",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PreviewSceneJson",
                schema: "playground",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "PreviewVersion",
                schema: "playground",
                table: "Projects");
        }
    }
}
