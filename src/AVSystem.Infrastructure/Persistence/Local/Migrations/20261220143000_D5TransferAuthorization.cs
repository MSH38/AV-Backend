using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using AVSystem.Infrastructure.Persistence.Local;

#nullable disable

namespace AVSystem.Infrastructure.Persistence.Local.Migrations;

[Migration("20261220143000_D5TransferAuthorization")]
[DbContext(typeof(LocalDbContext))]
public partial class D5TransferAuthorization : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "CanTransferPresentations",
            table: "DeviceAssignments",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "CanTransferPresentations", table: "DeviceAssignments");
    }
}
