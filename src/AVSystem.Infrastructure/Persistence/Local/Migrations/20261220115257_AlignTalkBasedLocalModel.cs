using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AVSystem.Infrastructure.Persistence.Local.Migrations
{
    /// <inheritdoc />
    public partial class AlignTalkBasedLocalModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Presentations_SpeakerFolders_LocalSpeakerFolderId",
                table: "Presentations");

            migrationBuilder.AddColumn<string>(
                name: "ContentType",
                table: "PresentationVersions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsEligible",
                table: "PresentationVersions",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "OriginalFileName",
                table: "PresentationVersions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScanStatus",
                table: "PresentationVersions",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "PresentationVersions",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ValidationStatus",
                table: "PresentationVersions",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<Guid>(
                name: "LocalSpeakerFolderId",
                table: "Presentations",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "TEXT");

            migrationBuilder.AddColumn<Guid>(
                name: "LocalTalkId",
                table: "Presentations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LocalTalkId",
                table: "AgendaItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DefaultVersionSelections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalPresentationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalPresentationVersionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SelectedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    SelectedBy = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DefaultVersionSelections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DefaultVersionSelections_PresentationVersions_LocalPresentationVersionId",
                        column: x => x.LocalPresentationVersionId,
                        principalTable: "PresentationVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DefaultVersionSelections_Presentations_LocalPresentationId",
                        column: x => x.LocalPresentationId,
                        principalTable: "Presentations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Devices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalDeviceId = table.Column<string>(type: "TEXT", nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", nullable: false),
                    Role = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EventDays",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalDayId = table.Column<string>(type: "TEXT", nullable: false),
                    DayNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    EventDate = table.Column<DateOnly>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventDays", x => x.Id);
                    table.UniqueConstraint("AK_EventDays_Id_LocalEventId", x => new { x.Id, x.LocalEventId });
                    table.ForeignKey(
                        name: "FK_EventDays_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FileManifests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalPresentationVersionId = table.Column<Guid>(type: "TEXT", nullable: true),
                    RelativePath = table.Column<string>(type: "TEXT", nullable: false),
                    Sha256 = table.Column<string>(type: "TEXT", nullable: false),
                    FileSizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileManifests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FileManifests_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Halls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalHallId = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Halls", x => x.Id);
                    table.UniqueConstraint("AK_Halls_Id_LocalEventId", x => new { x.Id, x.LocalEventId });
                    table.ForeignKey(
                        name: "FK_Halls_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PendingOperations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OperationType = table.Column<string>(type: "TEXT", nullable: false),
                    EntityType = table.Column<string>(type: "TEXT", nullable: false),
                    EntityId = table.Column<string>(type: "TEXT", nullable: false),
                    State = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PendingOperations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PendingOperations_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PresentationRuntimeStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalPresentationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ActiveVersionId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OpenedVersionId = table.Column<Guid>(type: "TEXT", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PresentationRuntimeStates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PresentationRuntimeStates_PresentationVersions_ActiveVersionId",
                        column: x => x.ActiveVersionId,
                        principalTable: "PresentationVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PresentationRuntimeStates_PresentationVersions_OpenedVersionId",
                        column: x => x.OpenedVersionId,
                        principalTable: "PresentationVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PresentationRuntimeStates_Presentations_LocalPresentationId",
                        column: x => x.LocalPresentationId,
                        principalTable: "Presentations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReadinessResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalHallId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CheckType = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Details = table.Column<string>(type: "TEXT", nullable: true),
                    CheckedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReadinessResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReadinessResults_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecoveryMetadata",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OperationType = table.Column<string>(type: "TEXT", nullable: false),
                    State = table.Column<string>(type: "TEXT", nullable: false),
                    SourcePath = table.Column<string>(type: "TEXT", nullable: true),
                    TargetPath = table.Column<string>(type: "TEXT", nullable: true),
                    Details = table.Column<string>(type: "TEXT", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecoveryMetadata", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecoveryMetadata_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Speakers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalSpeakerId = table.Column<string>(type: "TEXT", nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Speakers", x => x.Id);
                    table.UniqueConstraint("AK_Speakers_Id_LocalEventId", x => new { x.Id, x.LocalEventId });
                    table.ForeignKey(
                        name: "FK_Speakers_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TransferAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalPresentationVersionId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Direction = table.Column<string>(type: "TEXT", nullable: false),
                    State = table.Column<string>(type: "TEXT", nullable: false),
                    AttemptNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    Error = table.Column<string>(type: "TEXT", nullable: true),
                    StartedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransferAttempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TransferAttempts_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DeviceAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalHallId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalDeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AssignedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsAuthorized = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeviceAssignments_Devices_LocalDeviceId",
                        column: x => x.LocalDeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeviceAssignments_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceAssignments_Halls_LocalHallId_LocalEventId",
                        columns: x => new { x.LocalHallId, x.LocalEventId },
                        principalTable: "Halls",
                        principalColumns: new[] { "Id", "LocalEventId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventDayId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalHallId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalSessionId = table.Column<string>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessions", x => x.Id);
                    table.UniqueConstraint("AK_Sessions_Id_LocalEventId", x => new { x.Id, x.LocalEventId });
                    table.ForeignKey(
                        name: "FK_Sessions_EventDays_LocalEventDayId_LocalEventId",
                        columns: x => new { x.LocalEventDayId, x.LocalEventId },
                        principalTable: "EventDays",
                        principalColumns: new[] { "Id", "LocalEventId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Sessions_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Sessions_Halls_LocalHallId_LocalEventId",
                        columns: x => new { x.LocalHallId, x.LocalEventId },
                        principalTable: "Halls",
                        principalColumns: new[] { "Id", "LocalEventId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Talks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalSessionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalTalkId = table.Column<string>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    ScheduledStartUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DurationMinutes = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Talks", x => x.Id);
                    table.UniqueConstraint("AK_Talks_Id_LocalEventId", x => new { x.Id, x.LocalEventId });
                    table.ForeignKey(
                        name: "FK_Talks_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Talks_Sessions_LocalSessionId_LocalEventId",
                        columns: x => new { x.LocalSessionId, x.LocalEventId },
                        principalTable: "Sessions",
                        principalColumns: new[] { "Id", "LocalEventId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TalkSpeakers",
                columns: table => new
                {
                    LocalTalkId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalSpeakerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    IsPrimary = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TalkSpeakers", x => new { x.LocalTalkId, x.LocalSpeakerId });
                    table.ForeignKey(
                        name: "FK_TalkSpeakers_Speakers_LocalSpeakerId",
                        column: x => x.LocalSpeakerId,
                        principalTable: "Speakers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TalkSpeakers_Talks_LocalTalkId",
                        column: x => x.LocalTalkId,
                        principalTable: "Talks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Presentations_LocalTalkId_LocalEventId",
                table: "Presentations",
                columns: new[] { "LocalTalkId", "LocalEventId" });

            migrationBuilder.CreateIndex(
                name: "IX_AgendaItems_LocalTalkId_LocalEventId",
                table: "AgendaItems",
                columns: new[] { "LocalTalkId", "LocalEventId" });

            migrationBuilder.CreateIndex(
                name: "IX_DefaultVersionSelections_LocalPresentationId",
                table: "DefaultVersionSelections",
                column: "LocalPresentationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DefaultVersionSelections_LocalPresentationVersionId",
                table: "DefaultVersionSelections",
                column: "LocalPresentationVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceAssignments_LocalDeviceId",
                table: "DeviceAssignments",
                column: "LocalDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceAssignments_LocalEventId_LocalHallId_LocalDeviceId",
                table: "DeviceAssignments",
                columns: new[] { "LocalEventId", "LocalHallId", "LocalDeviceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceAssignments_LocalHallId_LocalEventId",
                table: "DeviceAssignments",
                columns: new[] { "LocalHallId", "LocalEventId" });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_ExternalDeviceId",
                table: "Devices",
                column: "ExternalDeviceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EventDays_LocalEventId_DayNumber",
                table: "EventDays",
                columns: new[] { "LocalEventId", "DayNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EventDays_LocalEventId_ExternalDayId",
                table: "EventDays",
                columns: new[] { "LocalEventId", "ExternalDayId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FileManifests_LocalEventId_RelativePath",
                table: "FileManifests",
                columns: new[] { "LocalEventId", "RelativePath" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Halls_LocalEventId_ExternalHallId",
                table: "Halls",
                columns: new[] { "LocalEventId", "ExternalHallId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PendingOperations_LocalEventId",
                table: "PendingOperations",
                column: "LocalEventId");

            migrationBuilder.CreateIndex(
                name: "IX_PresentationRuntimeStates_ActiveVersionId",
                table: "PresentationRuntimeStates",
                column: "ActiveVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_PresentationRuntimeStates_LocalPresentationId",
                table: "PresentationRuntimeStates",
                column: "LocalPresentationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PresentationRuntimeStates_OpenedVersionId",
                table: "PresentationRuntimeStates",
                column: "OpenedVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ReadinessResults_LocalEventId",
                table: "ReadinessResults",
                column: "LocalEventId");

            migrationBuilder.CreateIndex(
                name: "IX_RecoveryMetadata_LocalEventId",
                table: "RecoveryMetadata",
                column: "LocalEventId");

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_LocalEventDayId_LocalEventId",
                table: "Sessions",
                columns: new[] { "LocalEventDayId", "LocalEventId" });

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_LocalEventId_ExternalSessionId",
                table: "Sessions",
                columns: new[] { "LocalEventId", "ExternalSessionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_LocalHallId_LocalEventId",
                table: "Sessions",
                columns: new[] { "LocalHallId", "LocalEventId" });

            migrationBuilder.CreateIndex(
                name: "IX_Speakers_LocalEventId_ExternalSpeakerId",
                table: "Speakers",
                columns: new[] { "LocalEventId", "ExternalSpeakerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Talks_LocalEventId_ExternalTalkId",
                table: "Talks",
                columns: new[] { "LocalEventId", "ExternalTalkId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Talks_LocalSessionId_LocalEventId",
                table: "Talks",
                columns: new[] { "LocalSessionId", "LocalEventId" });

            migrationBuilder.CreateIndex(
                name: "IX_TalkSpeakers_LocalSpeakerId",
                table: "TalkSpeakers",
                column: "LocalSpeakerId");

            migrationBuilder.CreateIndex(
                name: "IX_TransferAttempts_LocalEventId",
                table: "TransferAttempts",
                column: "LocalEventId");

            migrationBuilder.AddForeignKey(
                name: "FK_AgendaItems_Talks_LocalTalkId_LocalEventId",
                table: "AgendaItems",
                columns: new[] { "LocalTalkId", "LocalEventId" },
                principalTable: "Talks",
                principalColumns: new[] { "Id", "LocalEventId" },
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Presentations_SpeakerFolders_LocalSpeakerFolderId",
                table: "Presentations",
                column: "LocalSpeakerFolderId",
                principalTable: "SpeakerFolders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Presentations_Talks_LocalTalkId_LocalEventId",
                table: "Presentations",
                columns: new[] { "LocalTalkId", "LocalEventId" },
                principalTable: "Talks",
                principalColumns: new[] { "Id", "LocalEventId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AgendaItems_Talks_LocalTalkId_LocalEventId",
                table: "AgendaItems");

            migrationBuilder.DropForeignKey(
                name: "FK_Presentations_SpeakerFolders_LocalSpeakerFolderId",
                table: "Presentations");

            migrationBuilder.DropForeignKey(
                name: "FK_Presentations_Talks_LocalTalkId_LocalEventId",
                table: "Presentations");

            migrationBuilder.DropTable(
                name: "DefaultVersionSelections");

            migrationBuilder.DropTable(
                name: "DeviceAssignments");

            migrationBuilder.DropTable(
                name: "FileManifests");

            migrationBuilder.DropTable(
                name: "PendingOperations");

            migrationBuilder.DropTable(
                name: "PresentationRuntimeStates");

            migrationBuilder.DropTable(
                name: "ReadinessResults");

            migrationBuilder.DropTable(
                name: "RecoveryMetadata");

            migrationBuilder.DropTable(
                name: "TalkSpeakers");

            migrationBuilder.DropTable(
                name: "TransferAttempts");

            migrationBuilder.DropTable(
                name: "Devices");

            migrationBuilder.DropTable(
                name: "Speakers");

            migrationBuilder.DropTable(
                name: "Talks");

            migrationBuilder.DropTable(
                name: "Sessions");

            migrationBuilder.DropTable(
                name: "EventDays");

            migrationBuilder.DropTable(
                name: "Halls");

            migrationBuilder.DropIndex(
                name: "IX_Presentations_LocalTalkId_LocalEventId",
                table: "Presentations");

            migrationBuilder.DropIndex(
                name: "IX_AgendaItems_LocalTalkId_LocalEventId",
                table: "AgendaItems");

            migrationBuilder.DropColumn(
                name: "ContentType",
                table: "PresentationVersions");

            migrationBuilder.DropColumn(
                name: "IsEligible",
                table: "PresentationVersions");

            migrationBuilder.DropColumn(
                name: "OriginalFileName",
                table: "PresentationVersions");

            migrationBuilder.DropColumn(
                name: "ScanStatus",
                table: "PresentationVersions");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "PresentationVersions");

            migrationBuilder.DropColumn(
                name: "ValidationStatus",
                table: "PresentationVersions");

            migrationBuilder.DropColumn(
                name: "LocalTalkId",
                table: "Presentations");

            migrationBuilder.DropColumn(
                name: "LocalTalkId",
                table: "AgendaItems");

            migrationBuilder.AlterColumn<Guid>(
                name: "LocalSpeakerFolderId",
                table: "Presentations",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Presentations_SpeakerFolders_LocalSpeakerFolderId",
                table: "Presentations",
                column: "LocalSpeakerFolderId",
                principalTable: "SpeakerFolders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
