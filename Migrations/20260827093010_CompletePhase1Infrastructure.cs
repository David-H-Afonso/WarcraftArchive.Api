using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarcraftArchive.Api.Migrations
{
    /// <inheritdoc />
    public partial class CompletePhase1Infrastructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SyncRuns_ScopeKey_SourceProvider_SyncType",
                table: "SyncRuns");

            migrationBuilder.DropIndex(
                name: "IX_SyncCursors_ScopeKey_SourceProvider_SyncType",
                table: "SyncCursors");

            migrationBuilder.DropIndex(
                name: "IX_SourceRecords_ScopeKey_SourceProvider_SourceEntityType_SourceEntityId_Namespace_Locale",
                table: "SourceRecords");

            migrationBuilder.AlterColumn<DateTime>(
                name: "StartedAt",
                table: "SyncRuns",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "TEXT");

            migrationBuilder.AlterColumn<DateTime>(
                name: "LeaseExpiresAt",
                table: "SyncRuns",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "TEXT");

            migrationBuilder.AddColumn<DateTime>(
                name: "CancellationRequestedAt",
                table: "SyncRuns",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastHeartbeatAt",
                table: "SyncRuns",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProgressCompleted",
                table: "SyncRuns",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ProgressTotal",
                table: "SyncRuns",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ProviderScenario",
                table: "SyncRuns",
                type: "TEXT",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RequestedAt",
                table: "SyncRuns",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "TargetEntityId",
                table: "SyncRuns",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetEntityType",
                table: "SyncRuns",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetKey",
                table: "SyncRuns",
                type: "TEXT",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TargetKind",
                table: "SyncRuns",
                type: "TEXT",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Trigger",
                table: "SyncRuns",
                type: "TEXT",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "AutoRefreshEnabled",
                table: "SyncCursors",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ConsecutiveFailures",
                table: "SyncCursors",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastAttemptAt",
                table: "SyncCursors",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextRefreshAt",
                table: "SyncCursors",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetEntityId",
                table: "SyncCursors",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetEntityType",
                table: "SyncCursors",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetKey",
                table: "SyncCursors",
                type: "TEXT",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TargetKind",
                table: "SyncCursors",
                type: "TEXT",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "CurrentRevisionNumber",
                table: "SourceRecords",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PayloadJson",
                table: "SourceRecords",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SyncType",
                table: "SourceRecords",
                type: "TEXT",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TargetKey",
                table: "SourceRecords",
                type: "TEXT",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "AttemptCount",
                table: "MediaAssets",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ErrorCode",
                table: "MediaAssets",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LeaseExpiresAt",
                table: "MediaAssets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MediaBlobId",
                table: "MediaAssets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextAttemptAt",
                table: "MediaAssets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Role",
                table: "MediaAssets",
                type: "TEXT",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "MediaAssets",
                type: "TEXT",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "MediaBlobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ContentHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    StorageKey = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ByteLength = table.Column<long>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MediaBlobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OwnerDataExports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    StorageKey = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    ContentHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ByteLength = table.Column<long>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UsedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OwnerDataExports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OwnerDataExports_Users_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SourceRecordRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceRecordId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SyncRunId = table.Column<Guid>(type: "TEXT", nullable: true),
                    RevisionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    PayloadJson = table.Column<string>(type: "TEXT", nullable: false),
                    PayloadHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ChangedPathsJson = table.Column<string>(type: "TEXT", nullable: false),
                    FetchedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourceRecordRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SourceRecordRevisions_SourceRecords_SourceRecordId",
                        column: x => x.SourceRecordId,
                        principalTable: "SourceRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SourceRecordRevisions_SyncRuns_SyncRunId",
                        column: x => x.SyncRunId,
                        principalTable: "SyncRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "SyncSchedules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ScopeKey = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    SourceProvider = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    SyncType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    TargetKind = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    TargetEntityType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    TargetEntityId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    TargetKey = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    IntervalMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    LeadMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    LastRunAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    NextRunAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncSchedules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SyncSchedules_Users_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SyncRuns_ScopeKey_SourceProvider_SyncType_TargetKey",
                table: "SyncRuns",
                columns: new[] { "ScopeKey", "SourceProvider", "SyncType", "TargetKey" },
                unique: true,
                filter: "\"Status\" IN ('queued', 'running')");

            migrationBuilder.CreateIndex(
                name: "IX_SyncCursors_ScopeKey_SourceProvider_SyncType_TargetKey",
                table: "SyncCursors",
                columns: new[] { "ScopeKey", "SourceProvider", "SyncType", "TargetKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourceRecords_OwnerUserId_SourceProvider_SyncType_TargetKey",
                table: "SourceRecords",
                columns: new[] { "OwnerUserId", "SourceProvider", "SyncType", "TargetKey" });

            migrationBuilder.CreateIndex(
                name: "IX_SourceRecords_ScopeKey_SourceProvider_SyncType_TargetKey_SourceEntityType_SourceEntityId_Namespace_Locale",
                table: "SourceRecords",
                columns: new[] { "ScopeKey", "SourceProvider", "SyncType", "TargetKey", "SourceEntityType", "SourceEntityId", "Namespace", "Locale" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MediaAssets_MediaBlobId",
                table: "MediaAssets",
                column: "MediaBlobId");

            migrationBuilder.CreateIndex(
                name: "IX_MediaBlobs_ContentHash",
                table: "MediaBlobs",
                column: "ContentHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OwnerDataExports_ContentHash",
                table: "OwnerDataExports",
                column: "ContentHash");

            migrationBuilder.CreateIndex(
                name: "IX_OwnerDataExports_OwnerUserId_CreatedAt",
                table: "OwnerDataExports",
                columns: new[] { "OwnerUserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SourceRecordRevisions_SourceRecordId_RevisionNumber",
                table: "SourceRecordRevisions",
                columns: new[] { "SourceRecordId", "RevisionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourceRecordRevisions_SyncRunId",
                table: "SourceRecordRevisions",
                column: "SyncRunId");

            migrationBuilder.CreateIndex(
                name: "IX_SyncSchedules_Enabled_NextRunAt",
                table: "SyncSchedules",
                columns: new[] { "Enabled", "NextRunAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncSchedules_OwnerUserId_SourceProvider_SyncType_TargetKey",
                table: "SyncSchedules",
                columns: new[] { "OwnerUserId", "SourceProvider", "SyncType", "TargetKey" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_MediaAssets_MediaBlobs_MediaBlobId",
                table: "MediaAssets",
                column: "MediaBlobId",
                principalTable: "MediaBlobs",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MediaAssets_MediaBlobs_MediaBlobId",
                table: "MediaAssets");

            migrationBuilder.DropTable(
                name: "MediaBlobs");

            migrationBuilder.DropTable(
                name: "OwnerDataExports");

            migrationBuilder.DropTable(
                name: "SourceRecordRevisions");

            migrationBuilder.DropTable(
                name: "SyncSchedules");

            migrationBuilder.DropIndex(
                name: "IX_SyncRuns_ScopeKey_SourceProvider_SyncType_TargetKey",
                table: "SyncRuns");

            migrationBuilder.DropIndex(
                name: "IX_SyncCursors_ScopeKey_SourceProvider_SyncType_TargetKey",
                table: "SyncCursors");

            migrationBuilder.DropIndex(
                name: "IX_SourceRecords_OwnerUserId_SourceProvider_SyncType_TargetKey",
                table: "SourceRecords");

            migrationBuilder.DropIndex(
                name: "IX_SourceRecords_ScopeKey_SourceProvider_SyncType_TargetKey_SourceEntityType_SourceEntityId_Namespace_Locale",
                table: "SourceRecords");

            migrationBuilder.DropIndex(
                name: "IX_MediaAssets_MediaBlobId",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "CancellationRequestedAt",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "LastHeartbeatAt",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "ProgressCompleted",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "ProgressTotal",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "ProviderScenario",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "RequestedAt",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "TargetEntityId",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "TargetEntityType",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "TargetKey",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "TargetKind",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "Trigger",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "AutoRefreshEnabled",
                table: "SyncCursors");

            migrationBuilder.DropColumn(
                name: "ConsecutiveFailures",
                table: "SyncCursors");

            migrationBuilder.DropColumn(
                name: "LastAttemptAt",
                table: "SyncCursors");

            migrationBuilder.DropColumn(
                name: "NextRefreshAt",
                table: "SyncCursors");

            migrationBuilder.DropColumn(
                name: "TargetEntityId",
                table: "SyncCursors");

            migrationBuilder.DropColumn(
                name: "TargetEntityType",
                table: "SyncCursors");

            migrationBuilder.DropColumn(
                name: "TargetKey",
                table: "SyncCursors");

            migrationBuilder.DropColumn(
                name: "TargetKind",
                table: "SyncCursors");

            migrationBuilder.DropColumn(
                name: "CurrentRevisionNumber",
                table: "SourceRecords");

            migrationBuilder.DropColumn(
                name: "PayloadJson",
                table: "SourceRecords");

            migrationBuilder.DropColumn(
                name: "SyncType",
                table: "SourceRecords");

            migrationBuilder.DropColumn(
                name: "TargetKey",
                table: "SourceRecords");

            migrationBuilder.DropColumn(
                name: "AttemptCount",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "ErrorCode",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "LeaseExpiresAt",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "MediaBlobId",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "NextAttemptAt",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "Role",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "MediaAssets");

            migrationBuilder.AlterColumn<DateTime>(
                name: "StartedAt",
                table: "SyncRuns",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "LeaseExpiresAt",
                table: "SyncRuns",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SyncRuns_ScopeKey_SourceProvider_SyncType",
                table: "SyncRuns",
                columns: new[] { "ScopeKey", "SourceProvider", "SyncType" },
                unique: true,
                filter: "\"Status\" = 'running'");

            migrationBuilder.CreateIndex(
                name: "IX_SyncCursors_ScopeKey_SourceProvider_SyncType",
                table: "SyncCursors",
                columns: new[] { "ScopeKey", "SourceProvider", "SyncType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourceRecords_ScopeKey_SourceProvider_SourceEntityType_SourceEntityId_Namespace_Locale",
                table: "SourceRecords",
                columns: new[] { "ScopeKey", "SourceProvider", "SourceEntityType", "SourceEntityId", "Namespace", "Locale" },
                unique: true);
        }
    }
}
