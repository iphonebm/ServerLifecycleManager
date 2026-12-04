using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ServerLifecycleManager.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ServerLifecycleManagerDbContext))]
[Migration("20261204173000_CorrectBuiltInRoleNames")]
public sealed class CorrectBuiltInRoleNames : Migration
{
	protected override void Up(MigrationBuilder migrationBuilder)
	{
		migrationBuilder.Sql("""
			IF EXISTS (SELECT 1 FROM [ResponsibleRoles] WHERE [NameKey] IN
				(N'SLM_ADMIN', N'SLM_TECHNICIEN', N'SLM_EXPLOITATION', N'SLM_DEMANDEUR', N'SLM_VALIDATEUR',
				 N'SLM__ADMIN', N'SLM__TECHNICIEN', N'SLM__EXPLOITATION', N'SLM__DEMANDEUR', N'SLM__VALIDATEUR'))
				THROW 51000, 'Un role personnalise entre en conflit avec un role SLM. Corrigez le conflit avant la migration.', 1;

			UPDATE [WorkflowSteps]
			SET [ResponsibleRole] = CASE UPPER([ResponsibleRole])
				WHEN N'SLM__ADMIN' THEN N'SLM_Admin'
				WHEN N'SLM__TECHNICIEN' THEN N'SLM_Technicien'
				WHEN N'SLM__EXPLOITATION' THEN N'SLM_Exploitation'
				WHEN N'SLM__DEMANDEUR' THEN N'SLM_Demandeur'
				WHEN N'SLM__VALIDATEUR' THEN N'SLM_Validateur'
			END
			WHERE UPPER([ResponsibleRole]) IN (N'SLM__ADMIN', N'SLM__TECHNICIEN', N'SLM__EXPLOITATION', N'SLM__DEMANDEUR', N'SLM__VALIDATEUR');

			UPDATE [ReformRequestSteps]
			SET [ResponsibleRole] = CASE UPPER([ResponsibleRole])
				WHEN N'SLM__ADMIN' THEN N'SLM_Admin'
				WHEN N'SLM__TECHNICIEN' THEN N'SLM_Technicien'
				WHEN N'SLM__EXPLOITATION' THEN N'SLM_Exploitation'
				WHEN N'SLM__DEMANDEUR' THEN N'SLM_Demandeur'
				WHEN N'SLM__VALIDATEUR' THEN N'SLM_Validateur'
			END
			WHERE UPPER([ResponsibleRole]) IN (N'SLM__ADMIN', N'SLM__TECHNICIEN', N'SLM__EXPLOITATION', N'SLM__DEMANDEUR', N'SLM__VALIDATEUR');
			""");
	}

	protected override void Down(MigrationBuilder migrationBuilder) =>
		throw new NotSupportedException("La restauration automatique des anciens noms est impossible sans distinguer les références préexistantes ; restaurez une sauvegarde.");
}
