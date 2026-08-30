using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarcraftArchive.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAppearanceSets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppearanceSets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Expansion = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ClassRestriction = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppearanceSets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Appearances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    AppearanceSetId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Slot = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    ArmorOrWeaponType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ClassRestriction = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    SpecRestriction = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    RaceRestriction = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    IconUrl = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    IsAvailable = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Appearances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Appearances_AppearanceSets_AppearanceSetId",
                        column: x => x.AppearanceSetId,
                        principalTable: "AppearanceSets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AppearanceOwnerships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    AppearanceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CharacterId = table.Column<Guid>(type: "TEXT", nullable: true),
                    IsCollected = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsUsable = table.Column<bool>(type: "INTEGER", nullable: false),
                    Source = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ObservedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppearanceOwnerships", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppearanceOwnerships_Appearances_AppearanceId",
                        column: x => x.AppearanceId,
                        principalTable: "Appearances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AppearanceSources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    AppearanceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceType = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    ItemExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Difficulty = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    BossName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    MountSourceId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppearanceSources", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppearanceSources_Appearances_AppearanceId",
                        column: x => x.AppearanceId,
                        principalTable: "Appearances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppearanceOwnerships_AppearanceId",
                table: "AppearanceOwnerships",
                column: "AppearanceId");

            migrationBuilder.CreateIndex(
                name: "IX_AppearanceOwnerships_OwnerUserId_AppearanceId_CharacterId_Source",
                table: "AppearanceOwnerships",
                columns: new[] { "OwnerUserId", "AppearanceId", "CharacterId", "Source" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Appearances_AppearanceSetId_ExternalId",
                table: "Appearances",
                columns: new[] { "AppearanceSetId", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppearanceSets_ExternalId",
                table: "AppearanceSets",
                column: "ExternalId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppearanceSources_AppearanceId_SourceType_ItemExternalId_Difficulty",
                table: "AppearanceSources",
                columns: new[] { "AppearanceId", "SourceType", "ItemExternalId", "Difficulty" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppearanceOwnerships");

            migrationBuilder.DropTable(
                name: "AppearanceSources");

            migrationBuilder.DropTable(
                name: "Appearances");

            migrationBuilder.DropTable(
                name: "AppearanceSets");
        }
    }
}
