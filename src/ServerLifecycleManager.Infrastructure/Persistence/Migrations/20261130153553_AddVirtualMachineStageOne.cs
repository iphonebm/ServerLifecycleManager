using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServerLifecycleManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVirtualMachineStageOne : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "BackupConfirmedAtUtc",
                table: "ReformRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MonitoringPausedAtUtc",
                table: "ReformRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PlacementConfirmedAtUtc",
                table: "ReformRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ShutdownConfirmedAtUtc",
                table: "ReformRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VirtualMachineDelayDays",
                table: "ReformRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReformRequests_VmDelayDays",
                table: "ReformRequests",
                sql: "[VirtualMachineDelayDays] IS NULL OR [VirtualMachineDelayDays] BETWEEN 0 AND 30");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ReformRequests_VmDelayDays",
                table: "ReformRequests");

            migrationBuilder.DropColumn(
                name: "BackupConfirmedAtUtc",
                table: "ReformRequests");

            migrationBuilder.DropColumn(
                name: "MonitoringPausedAtUtc",
                table: "ReformRequests");

            migrationBuilder.DropColumn(
                name: "PlacementConfirmedAtUtc",
                table: "ReformRequests");

            migrationBuilder.DropColumn(
                name: "ShutdownConfirmedAtUtc",
                table: "ReformRequests");

            migrationBuilder.DropColumn(
                name: "VirtualMachineDelayDays",
                table: "ReformRequests");
        }
    }
}
