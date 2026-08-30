using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarcraftArchive.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCharacterHubs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CharacterHubs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CharacterId = table.Column<Guid>(type: "TEXT", nullable: false),
                    HubType = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Level = table.Column<int>(type: "INTEGER", nullable: false),
                    ResourceAmount = table.Column<int>(type: "INTEGER", nullable: false),
                    LastObservedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CharacterHubs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CharacterHubs_Characters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "Characters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HubAdvancements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CharacterHubId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    IsUnlocked = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HubAdvancements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HubAdvancements_CharacterHubs_CharacterHubId",
                        column: x => x.CharacterHubId,
                        principalTable: "CharacterHubs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HubBuildings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CharacterHubId = table.Column<Guid>(type: "TEXT", nullable: false),
                    BuildingType = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Level = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HubBuildings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HubBuildings_CharacterHubs_CharacterHubId",
                        column: x => x.CharacterHubId,
                        principalTable: "CharacterHubs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HubChampions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CharacterHubId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Level = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HubChampions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HubChampions_CharacterHubs_CharacterHubId",
                        column: x => x.CharacterHubId,
                        principalTable: "CharacterHubs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HubMissions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CharacterHubId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    AvailableAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CompletesAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HubMissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HubMissions_CharacterHubs_CharacterHubId",
                        column: x => x.CharacterHubId,
                        principalTable: "CharacterHubs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HubWorkOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CharacterHubId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OrderType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    CompletesAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HubWorkOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HubWorkOrders_CharacterHubs_CharacterHubId",
                        column: x => x.CharacterHubId,
                        principalTable: "CharacterHubs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CharacterHubs_CharacterId",
                table: "CharacterHubs",
                column: "CharacterId");

            migrationBuilder.CreateIndex(
                name: "IX_CharacterHubs_OwnerUserId_CharacterId_HubType",
                table: "CharacterHubs",
                columns: new[] { "OwnerUserId", "CharacterId", "HubType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HubAdvancements_CharacterHubId_ExternalId",
                table: "HubAdvancements",
                columns: new[] { "CharacterHubId", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HubBuildings_CharacterHubId_BuildingType",
                table: "HubBuildings",
                columns: new[] { "CharacterHubId", "BuildingType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HubChampions_CharacterHubId_ExternalId",
                table: "HubChampions",
                columns: new[] { "CharacterHubId", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HubMissions_CharacterHubId_ExternalId",
                table: "HubMissions",
                columns: new[] { "CharacterHubId", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HubWorkOrders_CharacterHubId_OrderType",
                table: "HubWorkOrders",
                columns: new[] { "CharacterHubId", "OrderType" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HubAdvancements");

            migrationBuilder.DropTable(
                name: "HubBuildings");

            migrationBuilder.DropTable(
                name: "HubChampions");

            migrationBuilder.DropTable(
                name: "HubMissions");

            migrationBuilder.DropTable(
                name: "HubWorkOrders");

            migrationBuilder.DropTable(
                name: "CharacterHubs");
        }
    }
}
