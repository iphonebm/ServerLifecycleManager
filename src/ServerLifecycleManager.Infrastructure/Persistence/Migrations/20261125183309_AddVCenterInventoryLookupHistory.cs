using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServerLifecycleManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVCenterInventoryLookupHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InventoryLookupSnapshots",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Hostname = table.Column<string>(type: "nvarchar(253)", maxLength: 253, nullable: false),
                    CollectedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryLookupSnapshots", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryLookupSnapshots_Hostname_CollectedAtUtc",
                table: "InventoryLookupSnapshots",
                columns: new[] { "Hostname", "CollectedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InventoryLookupSnapshots");
        }
    }
}
