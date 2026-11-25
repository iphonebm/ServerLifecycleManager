using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServerLifecycleManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReformRequestSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReformRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CaseNumberKey = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Hostname = table.Column<string>(type: "nvarchar(253)", maxLength: 253, nullable: false),
                    HostnameKey = table.Column<string>(type: "nvarchar(253)", maxLength: 253, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    EnrichmentSnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReformRequests", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReformRequests_CaseNumberKey_HostnameKey",
                table: "ReformRequests",
                columns: new[] { "CaseNumberKey", "HostnameKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReformRequests_CreatedAtUtc",
                table: "ReformRequests",
                column: "CreatedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReformRequests");
        }
    }
}
