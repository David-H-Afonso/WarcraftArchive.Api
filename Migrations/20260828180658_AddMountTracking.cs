using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarcraftArchive.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddMountTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Mounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CatalogEntryId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    IconUrl = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    IsAvailable = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Mounts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MountOwnerships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MountId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CharacterId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Source = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    IsOwned = table.Column<bool>(type: "INTEGER", nullable: false),
                    ObservedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MountOwnerships", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MountOwnerships_Mounts_MountId",
                        column: x => x.MountId,
                        principalTable: "Mounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MountSources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MountId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Type = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    CharacterId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ReputationTrackId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    DropRate = table.Column<double>(type: "REAL", nullable: true),
                    DropRateType = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    LicenseOrPolicy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ResetFrequency = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    NextResetAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    IsAvailable = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MountSources", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MountSources_Mounts_MountId",
                        column: x => x.MountId,
                        principalTable: "Mounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Attempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MountSourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CharacterId = table.Column<Guid>(type: "TEXT", nullable: true),
                    AttemptedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Source = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Attempts_MountSources_MountSourceId",
                        column: x => x.MountSourceId,
                        principalTable: "MountSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MountRequirements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MountSourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    ReferenceId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ReferenceValue = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    IsSatisfied = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MountRequirements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MountRequirements_MountSources_MountSourceId",
                        column: x => x.MountSourceId,
                        principalTable: "MountSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Attempts_MountSourceId",
                table: "Attempts",
                column: "MountSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_Attempts_OwnerUserId_MountSourceId_AttemptedAt",
                table: "Attempts",
                columns: new[] { "OwnerUserId", "MountSourceId", "AttemptedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_MountOwnerships_MountId",
                table: "MountOwnerships",
                column: "MountId");

            migrationBuilder.CreateIndex(
                name: "IX_MountOwnerships_OwnerUserId_MountId_CharacterId_Source",
                table: "MountOwnerships",
                columns: new[] { "OwnerUserId", "MountId", "CharacterId", "Source" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MountRequirements_MountSourceId",
                table: "MountRequirements",
                column: "MountSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_Mounts_ExternalId",
                table: "Mounts",
                column: "ExternalId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MountSources_MountId_ExternalId",
                table: "MountSources",
                columns: new[] { "MountId", "ExternalId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Attempts");

            migrationBuilder.DropTable(
                name: "MountOwnerships");

            migrationBuilder.DropTable(
                name: "MountRequirements");

            migrationBuilder.DropTable(
                name: "MountSources");

            migrationBuilder.DropTable(
                name: "Mounts");
        }
    }
}
