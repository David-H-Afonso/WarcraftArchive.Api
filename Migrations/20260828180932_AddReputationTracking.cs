using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarcraftArchive.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddReputationTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Factions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    IconUrl = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    SourceProvider = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    Locale = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    IsAvailable = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Factions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReputationTracks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    FactionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProgressType = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ScopeType = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    CharacterId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    CurrentPoints = table.Column<int>(type: "INTEGER", nullable: false),
                    TargetPoints = table.Column<int>(type: "INTEGER", nullable: false),
                    CurrentLevel = table.Column<int>(type: "INTEGER", nullable: false),
                    TargetLevel = table.Column<int>(type: "INTEGER", nullable: false),
                    ParagonThreshold = table.Column<int>(type: "INTEGER", nullable: true),
                    IsTracked = table.Column<bool>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReputationTracks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReputationTracks_Factions_FactionId",
                        column: x => x.FactionId,
                        principalTable: "Factions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReputationProgress",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ReputationTrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CurrentPoints = table.Column<int>(type: "INTEGER", nullable: false),
                    CurrentLevel = table.Column<int>(type: "INTEGER", nullable: false),
                    Source = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ObservedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReputationProgress", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReputationProgress_ReputationTracks_ReputationTrackId",
                        column: x => x.ReputationTrackId,
                        principalTable: "ReputationTracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReputationRewards",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ReputationTrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RewardType = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ReferenceId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    RequiredLevel = table.Column<int>(type: "INTEGER", nullable: false),
                    IsClaimed = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReputationRewards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReputationRewards_ReputationTracks_ReputationTrackId",
                        column: x => x.ReputationTrackId,
                        principalTable: "ReputationTracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReputationSources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ReputationTrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Type = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Points = table.Column<int>(type: "INTEGER", nullable: false),
                    LimitPerDay = table.Column<int>(type: "INTEGER", nullable: true),
                    LimitPerWeek = table.Column<int>(type: "INTEGER", nullable: true),
                    MinimumLevel = table.Column<int>(type: "INTEGER", nullable: true),
                    IsAvailable = table.Column<bool>(type: "INTEGER", nullable: false),
                    NextResetAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReputationSources", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReputationSources_ReputationTracks_ReputationTrackId",
                        column: x => x.ReputationTrackId,
                        principalTable: "ReputationTracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Factions_SourceProvider_ExternalId_Locale",
                table: "Factions",
                columns: new[] { "SourceProvider", "ExternalId", "Locale" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReputationProgress_ReputationTrackId_ObservedAt",
                table: "ReputationProgress",
                columns: new[] { "ReputationTrackId", "ObservedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReputationRewards_ReputationTrackId_RequiredLevel",
                table: "ReputationRewards",
                columns: new[] { "ReputationTrackId", "RequiredLevel" });

            migrationBuilder.CreateIndex(
                name: "IX_ReputationSources_ReputationTrackId_Type_Name",
                table: "ReputationSources",
                columns: new[] { "ReputationTrackId", "Type", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReputationTracks_FactionId",
                table: "ReputationTracks",
                column: "FactionId");

            migrationBuilder.CreateIndex(
                name: "IX_ReputationTracks_OwnerUserId_FactionId_ScopeType_CharacterId",
                table: "ReputationTracks",
                columns: new[] { "OwnerUserId", "FactionId", "ScopeType", "CharacterId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReputationProgress");

            migrationBuilder.DropTable(
                name: "ReputationRewards");

            migrationBuilder.DropTable(
                name: "ReputationSources");

            migrationBuilder.DropTable(
                name: "ReputationTracks");

            migrationBuilder.DropTable(
                name: "Factions");
        }
    }
}
