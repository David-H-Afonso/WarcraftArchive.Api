using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarcraftArchive.Api.Migrations;

public partial class AddCharacterMedia : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "ImageContentType", table: "Characters", type: "TEXT", maxLength: 200, nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "ImageFetchedAt", table: "Characters", type: "TEXT", nullable: true);
        migrationBuilder.AddColumn<string>(name: "ImageHash", table: "Characters", type: "TEXT", maxLength: 64, nullable: true);
        migrationBuilder.AddColumn<string>(name: "ImageSource", table: "Characters", type: "TEXT", maxLength: 30, nullable: true);
        migrationBuilder.AddColumn<string>(name: "ImageStorageKey", table: "Characters", type: "TEXT", maxLength: 500, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "ImageContentType", table: "Characters");
        migrationBuilder.DropColumn(name: "ImageFetchedAt", table: "Characters");
        migrationBuilder.DropColumn(name: "ImageHash", table: "Characters");
        migrationBuilder.DropColumn(name: "ImageSource", table: "Characters");
        migrationBuilder.DropColumn(name: "ImageStorageKey", table: "Characters");
    }
}
