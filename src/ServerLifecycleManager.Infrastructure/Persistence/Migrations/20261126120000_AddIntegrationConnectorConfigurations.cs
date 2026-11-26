using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServerLifecycleManager.Infrastructure.Persistence.Migrations;

public partial class AddIntegrationConnectorConfigurations : Migration
{
	protected override void Up(MigrationBuilder migrationBuilder)
	{
		migrationBuilder.CreateTable(
			name: "IntegrationConnectorConfigurations",
			columns: table => new
			{
				ConnectorKey = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
				BaseUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
				ClientId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
				Username = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
				ProtectedCredentials = table.Column<string>(type: "nvarchar(max)", nullable: false),
				ModifiedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
				ModifiedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false)
			},
			constraints: table =>
			{
				table.PrimaryKey("PK_IntegrationConnectorConfigurations", x => x.ConnectorKey);
			});
	}

	protected override void Down(MigrationBuilder migrationBuilder)
	{
		migrationBuilder.DropTable(name: "IntegrationConnectorConfigurations");
	}
}
