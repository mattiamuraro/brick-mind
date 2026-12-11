using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrickMind.MigrationService.Migrations
{
    /// <inheritdoc />
    public partial class AddPartsInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Colors",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Rgb = table.Column<string>(type: "nchar(6)", fixedLength: true, maxLength: 6, nullable: true),
                    IsTransparent = table.Column<bool>(type: "bit", nullable: false),
                    BrickLinkId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Colors", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PartCategories",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PartCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PartsImport",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    LeaseUntilUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastCheckedUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastImportedUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SourceSignature = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    PartCount = table.Column<int>(type: "int", nullable: false),
                    ColorCount = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    LastErrorUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PartsImport", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Parts",
                schema: "catalog",
                columns: table => new
                {
                    PartNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CategoryId = table.Column<int>(type: "int", nullable: true),
                    Material = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    YearFrom = table.Column<int>(type: "int", nullable: true),
                    YearTo = table.Column<int>(type: "int", nullable: true),
                    SetCount = table.Column<int>(type: "int", nullable: false),
                    ImageUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BrickLinkNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    WeightGrams = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: true),
                    LengthStuds = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: true),
                    WidthStuds = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: true),
                    HeightBricks = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: true),
                    PhysicalDataSyncedUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Parts", x => x.PartNumber);
                    table.ForeignKey(
                        name: "FK_Parts_PartCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalSchema: "catalog",
                        principalTable: "PartCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "PartColors",
                schema: "catalog",
                columns: table => new
                {
                    PartNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ColorId = table.Column<int>(type: "int", nullable: false),
                    YearFrom = table.Column<int>(type: "int", nullable: true),
                    YearTo = table.Column<int>(type: "int", nullable: true),
                    SetCount = table.Column<int>(type: "int", nullable: false),
                    ImageUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ElementIds = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PartColors", x => new { x.PartNumber, x.ColorId });
                    table.ForeignKey(
                        name: "FK_PartColors_Colors_ColorId",
                        column: x => x.ColorId,
                        principalSchema: "catalog",
                        principalTable: "Colors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PartColors_Parts_PartNumber",
                        column: x => x.PartNumber,
                        principalSchema: "catalog",
                        principalTable: "Parts",
                        principalColumn: "PartNumber",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserParts",
                schema: "collection",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PartNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ColorId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserParts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserParts_PartColors_PartNumber_ColorId",
                        columns: x => new { x.PartNumber, x.ColorId },
                        principalSchema: "catalog",
                        principalTable: "PartColors",
                        principalColumns: new[] { "PartNumber", "ColorId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserParts_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "PartsImport",
                columns: new[] { "Id", "ColorCount", "LastCheckedUtc", "LastError", "LastErrorUtc", "LastImportedUtc", "LeaseUntilUtc", "PartCount", "SourceSignature" },
                values: new object[] { 1, 0, null, null, null, null, null, 0, null });

            migrationBuilder.CreateIndex(
                name: "IX_Colors_Name",
                schema: "catalog",
                table: "Colors",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_PartColors_ColorId",
                schema: "catalog",
                table: "PartColors",
                column: "ColorId");

            migrationBuilder.CreateIndex(
                name: "IX_Parts_CategoryId",
                schema: "catalog",
                table: "Parts",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Parts_Name",
                schema: "catalog",
                table: "Parts",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Parts_SetCount",
                schema: "catalog",
                table: "Parts",
                column: "SetCount");

            migrationBuilder.CreateIndex(
                name: "IX_Parts_YearTo",
                schema: "catalog",
                table: "Parts",
                column: "YearTo");

            migrationBuilder.CreateIndex(
                name: "IX_UserParts_PartNumber_ColorId",
                schema: "collection",
                table: "UserParts",
                columns: new[] { "PartNumber", "ColorId" });

            migrationBuilder.CreateIndex(
                name: "IX_UserParts_UserId_PartNumber_ColorId",
                schema: "collection",
                table: "UserParts",
                columns: new[] { "UserId", "PartNumber", "ColorId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PartsImport",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "UserParts",
                schema: "collection");

            migrationBuilder.DropTable(
                name: "PartColors",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "Colors",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "Parts",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "PartCategories",
                schema: "catalog");
        }
    }
}
