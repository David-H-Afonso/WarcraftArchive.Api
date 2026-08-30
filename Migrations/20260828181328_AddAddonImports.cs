using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarcraftArchive.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAddonImports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AddonImports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ImportFingerprint = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    AddonVersion = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    GameBuild = table.Column<int>(type: "INTEGER", nullable: false),
                    Locale = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    CharacterExternalId = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    ExportedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ImportedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EventCount = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AddonImports", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AddonObservations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    AddonImportId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    EventType = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    ValueJson = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    ObservedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AddonObservations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AddonObservations_AddonImports_AddonImportId",
                        column: x => x.AddonImportId,
                        principalTable: "AddonImports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AddonImports_OwnerUserId_CharacterExternalId_ImportedAt",
                table: "AddonImports",
                columns: new[] { "OwnerUserId", "CharacterExternalId", "ImportedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AddonImports_OwnerUserId_ImportFingerprint",
                table: "AddonImports",
                columns: new[] { "OwnerUserId", "ImportFingerprint" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AddonObservations_AddonImportId",
                table: "AddonObservations",
                column: "AddonImportId");

            migrationBuilder.CreateIndex(
                name: "IX_AddonObservations_OwnerUserId_EventType_ExternalId_ObservedAt",
                table: "AddonObservations",
                columns: new[] { "OwnerUserId", "EventType", "ExternalId", "ObservedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AddonObservations");

            migrationBuilder.DropTable(
                name: "AddonImports");
        }
    }
}
