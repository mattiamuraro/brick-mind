using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrickMind.MigrationService.Migrations
{
    /// <inheritdoc />
    public partial class AddSetCollection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.EnsureSchema(
                name: "collection");

            migrationBuilder.CreateTable(
                name: "Sets",
                schema: "catalog",
                columns: table => new
                {
                    SetNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Year = table.Column<int>(type: "int", nullable: true),
                    NumParts = table.Column<int>(type: "int", nullable: false),
                    ImageUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsAvailable = table.Column<bool>(type: "bit", nullable: true),
                    LastSyncedUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sets", x => x.SetNumber);
                });

            migrationBuilder.CreateTable(
                name: "SetImages",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SetNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SetImages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SetImages_Sets_SetNumber",
                        column: x => x.SetNumber,
                        principalSchema: "catalog",
                        principalTable: "Sets",
                        principalColumn: "SetNumber",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SetParts",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SetNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PartNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    ColorName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ColorRgb = table.Column<string>(type: "nchar(6)", fixedLength: true, maxLength: 6, nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    IsSpare = table.Column<bool>(type: "bit", nullable: false),
                    ImageUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SetParts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SetParts_Sets_SetNumber",
                        column: x => x.SetNumber,
                        principalSchema: "catalog",
                        principalTable: "Sets",
                        principalColumn: "SetNumber",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserSets",
                schema: "collection",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SetNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserSets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserSets_Sets_SetNumber",
                        column: x => x.SetNumber,
                        principalSchema: "catalog",
                        principalTable: "Sets",
                        principalColumn: "SetNumber",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserSets_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SetImages_SetNumber",
                schema: "catalog",
                table: "SetImages",
                column: "SetNumber");

            migrationBuilder.CreateIndex(
                name: "IX_SetParts_SetNumber",
                schema: "catalog",
                table: "SetParts",
                column: "SetNumber");

            migrationBuilder.CreateIndex(
                name: "IX_Sets_Name",
                schema: "catalog",
                table: "Sets",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Sets_NumParts",
                schema: "catalog",
                table: "Sets",
                column: "NumParts");

            migrationBuilder.CreateIndex(
                name: "IX_UserSets_SetNumber",
                schema: "collection",
                table: "UserSets",
                column: "SetNumber");

            migrationBuilder.CreateIndex(
                name: "IX_UserSets_UserId_SetNumber",
                schema: "collection",
                table: "UserSets",
                columns: new[] { "UserId", "SetNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SetImages",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "SetParts",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "UserSets",
                schema: "collection");

            migrationBuilder.DropTable(
                name: "Sets",
                schema: "catalog");
        }
    }
}
