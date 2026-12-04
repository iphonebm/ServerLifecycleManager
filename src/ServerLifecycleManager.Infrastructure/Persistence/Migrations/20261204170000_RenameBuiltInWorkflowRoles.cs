using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ServerLifecycleManager.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ServerLifecycleManagerDbContext))]
[Migration("20261204170000_RenameBuiltInWorkflowRoles")]
public sealed class RenameBuiltInWorkflowRoles : Migration
{
	protected override void Up(MigrationBuilder migrationBuilder)
	{
		migrationBuilder.Sql("""
			IF EXISTS (SELECT 1 FROM [ResponsibleRoles] WHERE [NameKey] IN
				(N'SLM__ADMIN', N'SLM__TECHNICIEN', N'SLM__EXPLOITATION', N'SLM__DEMANDEUR', N'SLM__VALIDATEUR'))
				THROW 51000, 'Un role personnalise porte un nom SLM reserve. Renommez-le avant la migration.', 1;

			UPDATE [WorkflowSteps]
			SET [ResponsibleRole] = CASE UPPER([ResponsibleRole])
				WHEN N'SRVREF_ADMIN' THEN N'SLM__Admin'
				WHEN N'SRVREF_TECHNICIEN' THEN N'SLM__Technicien'
				WHEN N'SRVREF_EXPLOITATION' THEN N'SLM__Exploitation'
				WHEN N'SRVREF_DEMANDEUR' THEN N'SLM__Demandeur'
				WHEN N'SRVREF_VALIDATEUR' THEN N'SLM__Validateur'
			END
			WHERE UPPER([ResponsibleRole]) IN (N'SRVREF_ADMIN', N'SRVREF_TECHNICIEN', N'SRVREF_EXPLOITATION', N'SRVREF_DEMANDEUR', N'SRVREF_VALIDATEUR');

			UPDATE [ReformRequestSteps]
			SET [ResponsibleRole] = CASE UPPER([ResponsibleRole])
				WHEN N'SRVREF_ADMIN' THEN N'SLM__Admin'
				WHEN N'SRVREF_TECHNICIEN' THEN N'SLM__Technicien'
				WHEN N'SRVREF_EXPLOITATION' THEN N'SLM__Exploitation'
				WHEN N'SRVREF_DEMANDEUR' THEN N'SLM__Demandeur'
				WHEN N'SRVREF_VALIDATEUR' THEN N'SLM__Validateur'
			END
			WHERE UPPER([ResponsibleRole]) IN (N'SRVREF_ADMIN', N'SRVREF_TECHNICIEN', N'SRVREF_EXPLOITATION', N'SRVREF_DEMANDEUR', N'SRVREF_VALIDATEUR');
			""");
	}

	protected override void Down(MigrationBuilder migrationBuilder) =>
		throw new NotSupportedException("La restauration automatique des anciens noms est impossible sans distinguer les références préexistantes ; restaurez une sauvegarde.");
}
