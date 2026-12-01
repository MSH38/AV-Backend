using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AVSystem.Infrastructure.Persistence.Local.Migrations
{
    /// <inheritdoc />
    public partial class InitialLocalEventPackage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Events",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExternalEventId = table.Column<string>(type: "TEXT", nullable: false),
                    EventName = table.Column<string>(type: "TEXT", nullable: false),
                    EventYear = table.Column<int>(type: "INTEGER", nullable: false),
                    PackageName = table.Column<string>(type: "TEXT", nullable: false),
                    ActiveAgendaVersion = table.Column<string>(type: "TEXT", nullable: false),
                    LastSynchronizedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Events", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AuditEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Action = table.Column<string>(type: "TEXT", nullable: false),
                    TargetType = table.Column<string>(type: "TEXT", nullable: true),
                    TargetId = table.Column<string>(type: "TEXT", nullable: true),
                    Result = table.Column<string>(type: "TEXT", nullable: false),
                    BeforeJson = table.Column<string>(type: "TEXT", nullable: true),
                    AfterJson = table.Column<string>(type: "TEXT", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AuditEvents_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SpeakerFolders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StableSpeakerId = table.Column<string>(type: "TEXT", nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", nullable: false),
                    DayNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    RelativePath = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpeakerFolders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpeakerFolders_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SyncQueue",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Operation = table.Column<string>(type: "TEXT", nullable: false),
                    EntityType = table.Column<string>(type: "TEXT", nullable: false),
                    EntityId = table.Column<string>(type: "TEXT", nullable: false),
                    State = table.Column<int>(type: "INTEGER", nullable: false),
                    AttemptCount = table.Column<int>(type: "INTEGER", nullable: false),
                    LastError = table.Column<string>(type: "TEXT", nullable: true),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncQueue", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SyncQueue_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AgendaItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalSpeakerFolderId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ExternalAgendaItemId = table.Column<string>(type: "TEXT", nullable: false),
                    DayNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    SessionName = table.Column<string>(type: "TEXT", nullable: true),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    ScheduledStartUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DurationMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    IsSkipped = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgendaItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AgendaItems_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AgendaItems_SpeakerFolders_LocalSpeakerFolderId",
                        column: x => x.LocalSpeakerFolderId,
                        principalTable: "SpeakerFolders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "Presentations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalEventId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalSpeakerFolderId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StablePresentationId = table.Column<string>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    DefaultVersionId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Presentations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Presentations_Events_LocalEventId",
                        column: x => x.LocalEventId,
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Presentations_SpeakerFolders_LocalSpeakerFolderId",
                        column: x => x.LocalSpeakerFolderId,
                        principalTable: "SpeakerFolders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PresentationVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalPresentationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StableVersionId = table.Column<string>(type: "TEXT", nullable: false),
                    VersionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    R2ObjectKey = table.Column<string>(type: "TEXT", nullable: false),
                    RelativePath = table.Column<string>(type: "TEXT", nullable: false),
                    ChecksumSha256 = table.Column<string>(type: "TEXT", nullable: false),
                    FileSizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                    State = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PresentationVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PresentationVersions_Presentations_LocalPresentationId",
                        column: x => x.LocalPresentationId,
                        principalTable: "Presentations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AgendaItems_LocalEventId_ExternalAgendaItemId",
                table: "AgendaItems",
                columns: new[] { "LocalEventId", "ExternalAgendaItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AgendaItems_LocalSpeakerFolderId",
                table: "AgendaItems",
                column: "LocalSpeakerFolderId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_LocalEventId",
                table: "AuditEvents",
                column: "LocalEventId");

            migrationBuilder.CreateIndex(
                name: "IX_Events_ExternalEventId",
                table: "Events",
                column: "ExternalEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Events_PackageName",
                table: "Events",
                column: "PackageName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Presentations_DefaultVersionId",
                table: "Presentations",
                column: "DefaultVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_Presentations_LocalEventId_StablePresentationId",
                table: "Presentations",
                columns: new[] { "LocalEventId", "StablePresentationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Presentations_LocalSpeakerFolderId",
                table: "Presentations",
                column: "LocalSpeakerFolderId");

            migrationBuilder.CreateIndex(
                name: "IX_PresentationVersions_LocalPresentationId_StableVersionId",
                table: "PresentationVersions",
                columns: new[] { "LocalPresentationId", "StableVersionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PresentationVersions_LocalPresentationId_VersionNumber",
                table: "PresentationVersions",
                columns: new[] { "LocalPresentationId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SpeakerFolders_LocalEventId_RelativePath",
                table: "SpeakerFolders",
                columns: new[] { "LocalEventId", "RelativePath" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SpeakerFolders_LocalEventId_StableSpeakerId",
                table: "SpeakerFolders",
                columns: new[] { "LocalEventId", "StableSpeakerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SyncQueue_LocalEventId_State_NextAttemptAtUtc",
                table: "SyncQueue",
                columns: new[] { "LocalEventId", "State", "NextAttemptAtUtc" });

            migrationBuilder.AddForeignKey(
                name: "FK_Presentations_PresentationVersions_DefaultVersionId",
                table: "Presentations",
                column: "DefaultVersionId",
                principalTable: "PresentationVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Presentations_Events_LocalEventId",
                table: "Presentations");

            migrationBuilder.DropForeignKey(
                name: "FK_SpeakerFolders_Events_LocalEventId",
                table: "SpeakerFolders");

            migrationBuilder.DropForeignKey(
                name: "FK_Presentations_SpeakerFolders_LocalSpeakerFolderId",
                table: "Presentations");

            migrationBuilder.DropForeignKey(
                name: "FK_Presentations_PresentationVersions_DefaultVersionId",
                table: "Presentations");

            migrationBuilder.DropTable(
                name: "AgendaItems");

            migrationBuilder.DropTable(
                name: "AuditEvents");

            migrationBuilder.DropTable(
                name: "SyncQueue");

            migrationBuilder.DropTable(
                name: "Events");

            migrationBuilder.DropTable(
                name: "SpeakerFolders");

            migrationBuilder.DropTable(
                name: "PresentationVersions");

            migrationBuilder.DropTable(
                name: "Presentations");
        }
    }
}
