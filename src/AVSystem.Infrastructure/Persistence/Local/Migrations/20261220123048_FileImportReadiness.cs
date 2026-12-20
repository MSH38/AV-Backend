using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AVSystem.Infrastructure.Persistence.Local.Migrations
{
    /// <inheritdoc />
    public partial class FileImportReadiness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReadinessResults_LocalEventId",
                table: "ReadinessResults");

            migrationBuilder.AddColumn<Guid>(
                name: "LocalPresentationVersionId",
                table: "ReadinessResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LocalTalkId",
                table: "ReadinessResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReadinessResults_LocalEventId_LocalTalkId_LocalPresentationVersionId_CheckType_CheckedAtUtc",
                table: "ReadinessResults",
                columns: new[] { "LocalEventId", "LocalTalkId", "LocalPresentationVersionId", "CheckType", "CheckedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReadinessResults_LocalEventId_LocalTalkId_LocalPresentationVersionId_CheckType_CheckedAtUtc",
                table: "ReadinessResults");

            migrationBuilder.DropColumn(
                name: "LocalPresentationVersionId",
                table: "ReadinessResults");

            migrationBuilder.DropColumn(
                name: "LocalTalkId",
                table: "ReadinessResults");

            migrationBuilder.CreateIndex(
                name: "IX_ReadinessResults_LocalEventId",
                table: "ReadinessResults",
                column: "LocalEventId");
        }
    }
}
