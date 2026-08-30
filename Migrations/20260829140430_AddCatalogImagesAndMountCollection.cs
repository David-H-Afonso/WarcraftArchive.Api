using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarcraftArchive.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogImagesAndMountCollection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LocalImageContentType",
                table: "CatalogEntries",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LocalImageFetchedAt",
                table: "CatalogEntries",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocalImageHash",
                table: "CatalogEntries",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocalImageStorageKey",
                table: "CatalogEntries",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MountCollectionRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    IsOwned = table.Column<bool>(type: "INTEGER", nullable: false),
                    ObservedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MountCollectionRecords", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MountCollectionRecords_ExpiresAt",
                table: "MountCollectionRecords",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_MountCollectionRecords_OwnerUserId_ExternalId",
                table: "MountCollectionRecords",
                columns: new[] { "OwnerUserId", "ExternalId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MountCollectionRecords");

            migrationBuilder.DropColumn(
                name: "LocalImageContentType",
                table: "CatalogEntries");

            migrationBuilder.DropColumn(
                name: "LocalImageFetchedAt",
                table: "CatalogEntries");

            migrationBuilder.DropColumn(
                name: "LocalImageHash",
                table: "CatalogEntries");

            migrationBuilder.DropColumn(
                name: "LocalImageStorageKey",
                table: "CatalogEntries");
        }
    }
}
