using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AVSystem.Infrastructure.Persistence.Local.Migrations
{
    /// <inheritdoc />
    public partial class DurableSynchronization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TransferAttempts_LocalEventId",
                table: "TransferAttempts");

            migrationBuilder.AddColumn<string>(
                name: "AcknowledgementId",
                table: "TransferAttempts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "BytesTransferred",
                table: "TransferAttempts",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAtUtc",
                table: "TransferAttempts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ExpectedFileSizeBytes",
                table: "TransferAttempts",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpectedSha256",
                table: "TransferAttempts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FinalRelativePath",
                table: "TransferAttempts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LocalDeviceId",
                table: "TransferAttempts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LocalHallId",
                table: "TransferAttempts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ObservedFileSizeBytes",
                table: "TransferAttempts",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ObservedSha256",
                table: "TransferAttempts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StagingRelativePath",
                table: "TransferAttempts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AcknowledgementId",
                table: "SyncQueue",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CancellationRequested",
                table: "SyncQueue",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAtUtc",
                table: "SyncQueue",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                table: "SyncQueue",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<long>(
                name: "ExpectedFileSizeBytes",
                table: "SyncQueue",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpectedSha256",
                table: "SyncQueue",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FinalRelativePath",
                table: "SyncQueue",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LocalDeviceId",
                table: "SyncQueue",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LocalHallId",
                table: "SyncQueue",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LocalPresentationVersionId",
                table: "SyncQueue",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceRelativePath",
                table: "SyncQueue",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StagingRelativePath",
                table: "SyncQueue",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartedAtUtc",
                table: "SyncQueue",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TransferAttempts_LocalEventId_LocalDeviceId_LocalPresentationVersionId_StartedAtUtc",
                table: "TransferAttempts",
                columns: new[] { "LocalEventId", "LocalDeviceId", "LocalPresentationVersionId", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncQueue_LocalDeviceId_LocalPresentationVersionId_State",
                table: "SyncQueue",
                columns: new[] { "LocalDeviceId", "LocalPresentationVersionId", "State" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TransferAttempts_LocalEventId_LocalDeviceId_LocalPresentationVersionId_StartedAtUtc",
                table: "TransferAttempts");

            migrationBuilder.DropIndex(
                name: "IX_SyncQueue_LocalDeviceId_LocalPresentationVersionId_State",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "AcknowledgementId",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "BytesTransferred",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "CompletedAtUtc",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "ExpectedFileSizeBytes",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "ExpectedSha256",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "FinalRelativePath",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "LocalDeviceId",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "LocalHallId",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "ObservedFileSizeBytes",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "ObservedSha256",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "StagingRelativePath",
                table: "TransferAttempts");

            migrationBuilder.DropColumn(
                name: "AcknowledgementId",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "CancellationRequested",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "CompletedAtUtc",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "ExpectedFileSizeBytes",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "ExpectedSha256",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "FinalRelativePath",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "LocalDeviceId",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "LocalHallId",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "LocalPresentationVersionId",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "SourceRelativePath",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "StagingRelativePath",
                table: "SyncQueue");

            migrationBuilder.DropColumn(
                name: "StartedAtUtc",
                table: "SyncQueue");

            migrationBuilder.CreateIndex(
                name: "IX_TransferAttempts_LocalEventId",
                table: "TransferAttempts",
                column: "LocalEventId");
        }
    }
}
