using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrickMind.MigrationService.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaygroundBuildJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BuildError",
                schema: "playground",
                table: "Projects",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BuildRequestedAtUtc",
                schema: "playground",
                table: "Projects",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BuildState",
                schema: "playground",
                table: "Projects",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_Projects_BuildState",
                schema: "playground",
                table: "Projects",
                column: "BuildState");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Projects_BuildState",
                schema: "playground",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "BuildError",
                schema: "playground",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "BuildRequestedAtUtc",
                schema: "playground",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "BuildState",
                schema: "playground",
                table: "Projects");
        }
    }
}
