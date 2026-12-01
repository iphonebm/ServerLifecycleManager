using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServerLifecycleManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReformRequestWorkflowSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "WorkflowName",
                table: "ReformRequests",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ReformRequestSteps",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReformRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StepOrder = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Mode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false),
                    ResponsibleRole = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    IsShutdownTrigger = table.Column<bool>(type: "bit", nullable: false),
                    ConfirmedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ConfirmedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReformRequestSteps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReformRequestSteps_ReformRequests_ReformRequestId",
                        column: x => x.ReformRequestId,
                        principalTable: "ReformRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReformRequestSteps_ReformRequestId_StepOrder",
                table: "ReformRequestSteps",
                columns: new[] { "ReformRequestId", "StepOrder" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReformRequestSteps");

            migrationBuilder.DropColumn(
                name: "WorkflowName",
                table: "ReformRequests");
        }
    }
}
