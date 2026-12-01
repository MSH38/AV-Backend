using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace AVSystem.Infrastructure.Persistence.Cloud.Migrations
{
    /// <inheritdoc />
    public partial class InitialCloudSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "av");

            migrationBuilder.CreateTable(
                name: "AuditEvents",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    EventId = table.Column<Guid>(type: "uuid", nullable: true),
                    Action = table.Column<string>(type: "text", nullable: false),
                    TargetType = table.Column<string>(type: "text", nullable: true),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: true),
                    Result = table.Column<string>(type: "text", nullable: false),
                    CorrelationId = table.Column<string>(type: "text", nullable: false),
                    BeforeJson = table.Column<string>(type: "text", nullable: true),
                    AfterJson = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditEvents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Events",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    ExternalEventId = table.Column<string>(type: "text", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Venue = table.Column<string>(type: "text", nullable: true),
                    Location = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Events", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HallProductionSetups",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    Name = table.Column<string>(type: "text", nullable: false),
                    HallName = table.Column<string>(type: "text", nullable: true),
                    Location = table.Column<string>(type: "text", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HallProductionSetups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Permissions",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Permissions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Roles",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    IsSystemRole = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Speakers",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    ExternalSpeakerId = table.Column<string>(type: "text", nullable: false),
                    DisplayName = table.Column<string>(type: "text", nullable: false),
                    Email = table.Column<string>(type: "text", nullable: true),
                    Organization = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Speakers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    ExternalSubject = table.Column<string>(type: "text", nullable: false),
                    DisplayName = table.Column<string>(type: "text", nullable: false),
                    Email = table.Column<string>(type: "text", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AgendaSnapshots",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    SnapshotNumber = table.Column<int>(type: "integer", nullable: false),
                    SourceVersion = table.Column<string>(type: "text", nullable: false),
                    RawPayloadJson = table.Column<string>(type: "text", nullable: false),
                    ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgendaSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AgendaSnapshots_Events_EventId",
                        column: x => x.EventId,
                        principalSchema: "av",
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReadinessChecks",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    IsCritical = table.Column<bool>(type: "boolean", nullable: false),
                    Result = table.Column<int>(type: "integer", nullable: false),
                    DetailsJson = table.Column<string>(type: "text", nullable: true),
                    CheckedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReadinessChecks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReadinessChecks_Events_EventId",
                        column: x => x.EventId,
                        principalSchema: "av",
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Devices",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    ExternalDeviceId = table.Column<string>(type: "text", nullable: false),
                    Hostname = table.Column<string>(type: "text", nullable: false),
                    IpAddress = table.Column<string>(type: "text", nullable: true),
                    OperatingSystemVersion = table.Column<string>(type: "text", nullable: true),
                    ApplicationVersion = table.Column<string>(type: "text", nullable: true),
                    DefaultRole = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    HallProductionSetupId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Devices_HallProductionSetups_HallProductionSetupId",
                        column: x => x.HallProductionSetupId,
                        principalSchema: "av",
                        principalTable: "HallProductionSetups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "EventHallAssignments",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    HallProductionSetupId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReleasedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventHallAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EventHallAssignments_Events_EventId",
                        column: x => x.EventId,
                        principalSchema: "av",
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EventHallAssignments_HallProductionSetups_HallProductionSet~",
                        column: x => x.HallProductionSetupId,
                        principalSchema: "av",
                        principalTable: "HallProductionSetups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RolePermissions",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    PermissionId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RolePermissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RolePermissions_Permissions_PermissionId",
                        column: x => x.PermissionId,
                        principalSchema: "av",
                        principalTable: "Permissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RolePermissions_Roles_RoleId",
                        column: x => x.RoleId,
                        principalSchema: "av",
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EventSpeakers",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    SpeakerId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "text", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: true),
                    IsAbsent = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventSpeakers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EventSpeakers_Events_EventId",
                        column: x => x.EventId,
                        principalSchema: "av",
                        principalTable: "Events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EventSpeakers_Speakers_SpeakerId",
                        column: x => x.SpeakerId,
                        principalSchema: "av",
                        principalTable: "Speakers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserRoles",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserRoles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserRoles_Roles_RoleId",
                        column: x => x.RoleId,
                        principalSchema: "av",
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserRoles_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "av",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AgendaItems",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    AgendaSnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalAgendaItemId = table.Column<string>(type: "text", nullable: false),
                    EventSpeakerId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExternalSessionId = table.Column<string>(type: "text", nullable: true),
                    Title = table.Column<string>(type: "text", nullable: false),
                    ScheduledStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DurationMinutes = table.Column<int>(type: "integer", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgendaItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AgendaItems_AgendaSnapshots_AgendaSnapshotId",
                        column: x => x.AgendaSnapshotId,
                        principalSchema: "av",
                        principalTable: "AgendaSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AgendaItems_EventSpeakers_EventSpeakerId",
                        column: x => x.EventSpeakerId,
                        principalSchema: "av",
                        principalTable: "EventSpeakers",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "UploadLinks",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    EventSpeakerId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "text", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UploadLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UploadLinks_EventSpeakers_EventSpeakerId",
                        column: x => x.EventSpeakerId,
                        principalSchema: "av",
                        principalTable: "EventSpeakers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DeviceFileStates",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    PresentationVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    BytesTransferred = table.Column<long>(type: "bigint", nullable: false),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceFileStates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeviceFileStates_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalSchema: "av",
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Presentations",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    EventSpeakerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    DefaultVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    EventId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Presentations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Presentations_EventSpeakers_EventSpeakerId",
                        column: x => x.EventSpeakerId,
                        principalSchema: "av",
                        principalTable: "EventSpeakers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Presentations_Events_EventId",
                        column: x => x.EventId,
                        principalSchema: "av",
                        principalTable: "Events",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PresentationVersions",
                schema: "av",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    PresentationId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNumber = table.Column<int>(type: "integer", nullable: false),
                    OriginalFileName = table.Column<string>(type: "text", nullable: false),
                    StorageFileName = table.Column<string>(type: "text", nullable: false),
                    ContentType = table.Column<string>(type: "text", nullable: false),
                    FileSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    ChecksumSha256 = table.Column<string>(type: "text", nullable: false),
                    R2ObjectKey = table.Column<string>(type: "text", nullable: false),
                    LocalRelativePath = table.Column<string>(type: "text", nullable: true),
                    ValidationStatus = table.Column<int>(type: "integer", nullable: false),
                    ApprovalStatus = table.Column<int>(type: "integer", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UploadLinkId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PresentationVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PresentationVersions_Presentations_PresentationId",
                        column: x => x.PresentationId,
                        principalSchema: "av",
                        principalTable: "Presentations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PresentationVersions_UploadLinks_UploadLinkId",
                        column: x => x.UploadLinkId,
                        principalSchema: "av",
                        principalTable: "UploadLinks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                schema: "av",
                table: "Permissions",
                columns: new[] { "Id", "Code", "CreatedAt", "Description", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("29c6ac3a-fce8-1561-9543-f57775518ca9"), "podium.control", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6779), new TimeSpan(0, 0, 0, 0, 0)), "Control podium presentation operation", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6779), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("4c7bb331-db5c-f7b6-1128-607e3f83fb70"), "audit.view", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6816), new TimeSpan(0, 0, 0, 0, 0)), "View audit events", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6816), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("4e89bc99-2fdc-9b68-ca0c-bac45e3ee541"), "devices.manage", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6792), new TimeSpan(0, 0, 0, 0, 0)), "Manage devices and hall setups", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6792), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("569ef0d9-f66e-a32a-492a-700cfa63f5c6"), "users.manage", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6802), new TimeSpan(0, 0, 0, 0, 0)), "Manage users, roles, and permissions", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6802), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("5cbae9e1-74e6-f08d-f9d4-6106393136e1"), "timer.control", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6786), new TimeSpan(0, 0, 0, 0, 0)), "Control timers and live cues", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6786), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("60e42ffd-ead6-117c-cd3e-31092778d0a6"), "events.override", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6696), new TimeSpan(0, 0, 0, 0, 0)), "Edit local event overrides", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6697), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("683a874d-a15f-5ce9-8a7c-a329ea969839"), "events.view", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6532), new TimeSpan(0, 0, 0, 0, 0)), "View events and agendas", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6539), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("82da7f3e-430b-49ac-5e52-774ad3386a00"), "presentations.manage", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6710), new TimeSpan(0, 0, 0, 0, 0)), "Upload, download, and manage presentations", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6710), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("95cea0a1-4e6a-306f-e29c-a5c24d0f4325"), "recovery.manage", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6809), new TimeSpan(0, 0, 0, 0, 0)), "Export and restore recovery packages", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6810), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("9b7e5bba-cb49-5ed3-3db3-79251b138495"), "presentations.approve", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6718), new TimeSpan(0, 0, 0, 0, 0)), "Approve presentation versions", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6718), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("9c2f7aef-54c6-e5fe-2e7b-c01d1318a75a"), "presentations.select-default", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6769), new TimeSpan(0, 0, 0, 0, 0)), "Select the default presentation version", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(6770), new TimeSpan(0, 0, 0, 0, 0)) }
                });

            migrationBuilder.InsertData(
                schema: "av",
                table: "Roles",
                columns: new[] { "Id", "CreatedAt", "Description", "IsSystemRole", "Name", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("016c7d6f-109e-eed9-173a-a65559a34eca"), new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7353), new TimeSpan(0, 0, 0, 0, 0)), "Full system administration", true, "Super Administrator", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7354), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("11669f15-b4d8-ef89-c255-2b901da65a50"), new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7400), new TimeSpan(0, 0, 0, 0, 0)), "Local podium operation", true, "Podium Operator", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7401), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("3425d982-2f29-47ea-46bd-c2ad128e542a"), new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7415), new TimeSpan(0, 0, 0, 0, 0)), "Read-only operational access", true, "Auditor", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7415), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("49ff9387-a2e9-da23-7ca6-379a14e4b7fc"), new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7408), new TimeSpan(0, 0, 0, 0, 0)), "Speaker-scoped presentation access", true, "Speaker", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7408), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("65bfb75b-a012-6bea-bfe0-66cbf13bcc62"), new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7394), new TimeSpan(0, 0, 0, 0, 0)), "Presentation and readiness operations", true, "AV Operator", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7394), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("9ebbaae3-d377-aaa4-70cc-3772f31844c7"), new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7387), new TimeSpan(0, 0, 0, 0, 0)), "Live supervision and timer control", true, "Media Server Operator", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7387), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("b734c29e-fcf1-e2f5-613b-74e16eec3f13"), new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7379), new TimeSpan(0, 0, 0, 0, 0)), "Event preparation and recovery", true, "Event Administrator", new DateTimeOffset(new DateTime(2026, 11, 30, 9, 48, 49, 633, DateTimeKind.Unspecified).AddTicks(7379), new TimeSpan(0, 0, 0, 0, 0)) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AgendaItems_AgendaSnapshotId",
                schema: "av",
                table: "AgendaItems",
                column: "AgendaSnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_AgendaItems_EventSpeakerId",
                schema: "av",
                table: "AgendaItems",
                column: "EventSpeakerId");

            migrationBuilder.CreateIndex(
                name: "IX_AgendaSnapshots_EventId_SnapshotNumber",
                schema: "av",
                table: "AgendaSnapshots",
                columns: new[] { "EventId", "SnapshotNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceFileStates_DeviceId_PresentationVersionId",
                schema: "av",
                table: "DeviceFileStates",
                columns: new[] { "DeviceId", "PresentationVersionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceFileStates_PresentationVersionId",
                schema: "av",
                table: "DeviceFileStates",
                column: "PresentationVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_ExternalDeviceId",
                schema: "av",
                table: "Devices",
                column: "ExternalDeviceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_HallProductionSetupId",
                schema: "av",
                table: "Devices",
                column: "HallProductionSetupId");

            migrationBuilder.CreateIndex(
                name: "IX_EventHallAssignments_EventId",
                schema: "av",
                table: "EventHallAssignments",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_EventHallAssignments_HallProductionSetupId_ReleasedAt",
                schema: "av",
                table: "EventHallAssignments",
                columns: new[] { "HallProductionSetupId", "ReleasedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_ExternalEventId",
                schema: "av",
                table: "Events",
                column: "ExternalEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EventSpeakers_EventId",
                schema: "av",
                table: "EventSpeakers",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_EventSpeakers_SpeakerId",
                schema: "av",
                table: "EventSpeakers",
                column: "SpeakerId");

            migrationBuilder.CreateIndex(
                name: "IX_Permissions_Code",
                schema: "av",
                table: "Permissions",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Presentations_DefaultVersionId",
                schema: "av",
                table: "Presentations",
                column: "DefaultVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_Presentations_EventId",
                schema: "av",
                table: "Presentations",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_Presentations_EventSpeakerId",
                schema: "av",
                table: "Presentations",
                column: "EventSpeakerId");

            migrationBuilder.CreateIndex(
                name: "IX_PresentationVersions_ChecksumSha256",
                schema: "av",
                table: "PresentationVersions",
                column: "ChecksumSha256");

            migrationBuilder.CreateIndex(
                name: "IX_PresentationVersions_PresentationId_VersionNumber",
                schema: "av",
                table: "PresentationVersions",
                columns: new[] { "PresentationId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PresentationVersions_UploadLinkId",
                schema: "av",
                table: "PresentationVersions",
                column: "UploadLinkId");

            migrationBuilder.CreateIndex(
                name: "IX_ReadinessChecks_EventId",
                schema: "av",
                table: "ReadinessChecks",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_RolePermissions_PermissionId",
                schema: "av",
                table: "RolePermissions",
                column: "PermissionId");

            migrationBuilder.CreateIndex(
                name: "IX_RolePermissions_RoleId_PermissionId",
                schema: "av",
                table: "RolePermissions",
                columns: new[] { "RoleId", "PermissionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Roles_Name",
                schema: "av",
                table: "Roles",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Speakers_ExternalSpeakerId",
                schema: "av",
                table: "Speakers",
                column: "ExternalSpeakerId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UploadLinks_EventSpeakerId",
                schema: "av",
                table: "UploadLinks",
                column: "EventSpeakerId");

            migrationBuilder.CreateIndex(
                name: "IX_UploadLinks_TokenHash",
                schema: "av",
                table: "UploadLinks",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_RoleId",
                schema: "av",
                table: "UserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_UserId_RoleId",
                schema: "av",
                table: "UserRoles",
                columns: new[] { "UserId", "RoleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_ExternalSubject",
                schema: "av",
                table: "Users",
                column: "ExternalSubject",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DeviceFileStates_PresentationVersions_PresentationVersionId",
                schema: "av",
                table: "DeviceFileStates",
                column: "PresentationVersionId",
                principalSchema: "av",
                principalTable: "PresentationVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Presentations_PresentationVersions_DefaultVersionId",
                schema: "av",
                table: "Presentations",
                column: "DefaultVersionId",
                principalSchema: "av",
                principalTable: "PresentationVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Presentations_EventSpeakers_EventSpeakerId",
                schema: "av",
                table: "Presentations");

            migrationBuilder.DropForeignKey(
                name: "FK_UploadLinks_EventSpeakers_EventSpeakerId",
                schema: "av",
                table: "UploadLinks");

            migrationBuilder.DropForeignKey(
                name: "FK_Presentations_Events_EventId",
                schema: "av",
                table: "Presentations");

            migrationBuilder.DropForeignKey(
                name: "FK_Presentations_PresentationVersions_DefaultVersionId",
                schema: "av",
                table: "Presentations");

            migrationBuilder.DropTable(
                name: "AgendaItems",
                schema: "av");

            migrationBuilder.DropTable(
                name: "AuditEvents",
                schema: "av");

            migrationBuilder.DropTable(
                name: "DeviceFileStates",
                schema: "av");

            migrationBuilder.DropTable(
                name: "EventHallAssignments",
                schema: "av");

            migrationBuilder.DropTable(
                name: "ReadinessChecks",
                schema: "av");

            migrationBuilder.DropTable(
                name: "RolePermissions",
                schema: "av");

            migrationBuilder.DropTable(
                name: "UserRoles",
                schema: "av");

            migrationBuilder.DropTable(
                name: "AgendaSnapshots",
                schema: "av");

            migrationBuilder.DropTable(
                name: "Devices",
                schema: "av");

            migrationBuilder.DropTable(
                name: "Permissions",
                schema: "av");

            migrationBuilder.DropTable(
                name: "Roles",
                schema: "av");

            migrationBuilder.DropTable(
                name: "Users",
                schema: "av");

            migrationBuilder.DropTable(
                name: "HallProductionSetups",
                schema: "av");

            migrationBuilder.DropTable(
                name: "EventSpeakers",
                schema: "av");

            migrationBuilder.DropTable(
                name: "Speakers",
                schema: "av");

            migrationBuilder.DropTable(
                name: "Events",
                schema: "av");

            migrationBuilder.DropTable(
                name: "PresentationVersions",
                schema: "av");

            migrationBuilder.DropTable(
                name: "Presentations",
                schema: "av");

            migrationBuilder.DropTable(
                name: "UploadLinks",
                schema: "av");
        }
    }
}
