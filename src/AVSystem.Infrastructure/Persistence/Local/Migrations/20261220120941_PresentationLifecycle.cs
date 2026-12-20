using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AVSystem.Infrastructure.Persistence.Local.Migrations
{
    /// <inheritdoc />
    public partial class PresentationLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                table: "PresentationVersions",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "InternalRelativePath",
                table: "PresentationVersions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsLocallyAvailable",
                table: "PresentationVersions",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SourceRelativePath",
                table: "PendingOperations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetRelativePath",
                table: "PendingOperations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SelectionSource",
                table: "DefaultVersionSelections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DefaultVersionSelections_LocalPresentationId_SelectedAtUtc",
                table: "DefaultVersionSelections",
                columns: new[] { "LocalPresentationId", "SelectedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DefaultVersionSelections_LocalPresentationId_SelectedAtUtc",
                table: "DefaultVersionSelections");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "PresentationVersions");

            migrationBuilder.DropColumn(
                name: "InternalRelativePath",
                table: "PresentationVersions");

            migrationBuilder.DropColumn(
                name: "IsLocallyAvailable",
                table: "PresentationVersions");

            migrationBuilder.DropColumn(
                name: "SourceRelativePath",
                table: "PendingOperations");

            migrationBuilder.DropColumn(
                name: "TargetRelativePath",
                table: "PendingOperations");

            migrationBuilder.DropColumn(
                name: "SelectionSource",
                table: "DefaultVersionSelections");
        }
    }
}
