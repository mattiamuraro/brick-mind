using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrickMind.MigrationService.Migrations
{
    /// <inheritdoc />
    public partial class GeneralizePlaygroundJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Projects_BuildState",
                schema: "playground",
                table: "Projects");

            migrationBuilder.RenameColumn(
                name: "BuildState",
                schema: "playground",
                table: "Projects",
                newName: "JobState");

            migrationBuilder.RenameColumn(
                name: "BuildRequestedAtUtc",
                schema: "playground",
                table: "Projects",
                newName: "JobRequestedAtUtc");

            migrationBuilder.RenameColumn(
                name: "BuildError",
                schema: "playground",
                table: "Projects",
                newName: "JobError");

            migrationBuilder.AddColumn<int>(
                name: "JobKind",
                schema: "playground",
                table: "Projects",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Fino a questa versione l'unico lavoro in background era la generazione del progetto completo.
            migrationBuilder.Sql("UPDATE [playground].[Projects] SET [JobKind] = 3 WHERE [JobState] <> 0");

            migrationBuilder.CreateIndex(
                name: "IX_Projects_JobState_JobRequestedAtUtc",
                schema: "playground",
                table: "Projects",
                columns: new[] { "JobState", "JobRequestedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Projects_JobState_JobRequestedAtUtc",
                schema: "playground",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "JobKind",
                schema: "playground",
                table: "Projects");

            migrationBuilder.RenameColumn(
                name: "JobState",
                schema: "playground",
                table: "Projects",
                newName: "BuildState");

            migrationBuilder.RenameColumn(
                name: "JobRequestedAtUtc",
                schema: "playground",
                table: "Projects",
                newName: "BuildRequestedAtUtc");

            migrationBuilder.RenameColumn(
                name: "JobError",
                schema: "playground",
                table: "Projects",
                newName: "BuildError");

            migrationBuilder.CreateIndex(
                name: "IX_Projects_BuildState",
                schema: "playground",
                table: "Projects",
                column: "BuildState");
        }
    }
}
