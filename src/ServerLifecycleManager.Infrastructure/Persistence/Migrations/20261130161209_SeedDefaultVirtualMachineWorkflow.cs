using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServerLifecycleManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeedDefaultVirtualMachineWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @WorkflowId uniqueidentifier = '12e8b872-eec6-41f0-bf64-66fa4070e306';
                DECLARE @Name nvarchar(150) = N'Étape 1 — machine virtuelle (manuel)';
                IF NOT EXISTS (SELECT 1 FROM [WorkflowDefinitions] WHERE [Id] = @WorkflowId)
                BEGIN
                    IF EXISTS (SELECT 1 FROM [WorkflowDefinitions] WHERE [NameKey] = UPPER(@Name))
                        SET @Name = @Name + N' - ' + CONVERT(nvarchar(36), @WorkflowId);
                    INSERT INTO [WorkflowDefinitions] ([Id], [Name], [NameKey], [Description], [MachineType], [IsActive], [CreatedAtUtc], [CreatedBy], [ModifiedAtUtc], [ModifiedBy])
                    VALUES (@WorkflowId, @Name, UPPER(@Name), N'Suivi manuel. Automatisation : WorkInProgress. Délai de 0 à 30 jours après la confirmation de l’extinction, paramétré à la création ; aucune suppression automatique.', N'Virtuelle', 1, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'), N'Migration', TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'), N'Migration');
                    INSERT INTO [WorkflowSteps] ([Id], [WorkflowId], [StepOrder], [Name], [Description], [Mode], [IsRequired], [ResponsibleRole]) VALUES
                    ('754e7c7c-4c28-4c4a-9c2a-c59cf10a9f01', @WorkflowId, 1, N'Sauvegarder le serveur', N'Confirmer la sauvegarde réalisée manuellement.', N'Manuel', 1, N'SRVREF_TECHNICIEN'),
                    ('754e7c7c-4c28-4c4a-9c2a-c59cf10a9f02', @WorkflowId, 2, N'Mettre la supervision en pause', N'Confirmer la mise en pause de la supervision.', N'Manuel', 1, N'SRVREF_TECHNICIEN'),
                    ('754e7c7c-4c28-4c4a-9c2a-c59cf10a9f03', @WorkflowId, 3, N'Éteindre le serveur', N'Confirmer l’extinction ; le délai commence à la confirmation.', N'Manuel', 1, N'SRVREF_TECHNICIEN'),
                    ('754e7c7c-4c28-4c4a-9c2a-c59cf10a9f04', @WorkflowId, 4, N'Déplacer la VM et mettre à jour sa note', N'Déplacer la VM dans ReformeEnCours et indiquer le dossier, la date d’extinction et la date de suppression prévue.', N'Manuel', 1, N'SRVREF_TECHNICIEN');
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Preserve a definition that administrators may have edited after migration.
        }
    }
}
