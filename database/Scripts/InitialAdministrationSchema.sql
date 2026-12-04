IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125174713_InitialAdministrationSchema'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] bigint NOT NULL IDENTITY,
        [Action] nvarchar(100) NOT NULL,
        [EntityName] nvarchar(100) NOT NULL,
        [EntityId] nvarchar(100) NOT NULL,
        [UserName] nvarchar(256) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125174713_InitialAdministrationSchema'
)
BEGIN
    CREATE TABLE [SmtpGatewayConfigurations] (
        [Id] int NOT NULL,
        [Host] nvarchar(255) NOT NULL,
        [Port] int NOT NULL,
        [UseSslOnConnect] bit NOT NULL,
        [SenderAddress] nvarchar(320) NOT NULL,
        [SenderName] nvarchar(200) NOT NULL,
        [Username] nvarchar(256) NOT NULL,
        [ProtectedPassword] nvarchar(4000) NOT NULL,
        [TimeoutSeconds] int NOT NULL,
        [ModifiedAtUtc] datetimeoffset NOT NULL,
        [ModifiedBy] nvarchar(256) NOT NULL,
        CONSTRAINT [PK_SmtpGatewayConfigurations] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_SmtpGatewayConfigurations_SingletonId] CHECK ([Id] = 1)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125174713_InitialAdministrationSchema'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_CreatedAtUtc] ON [AuditLogs] ([CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125174713_InitialAdministrationSchema'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261125174713_InitialAdministrationSchema', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125175837_AddReformRequestSnapshot'
)
BEGIN
    CREATE TABLE [ReformRequests] (
        [Id] uniqueidentifier NOT NULL,
        [CaseNumber] nvarchar(50) NOT NULL,
        [CaseNumberKey] nvarchar(50) NOT NULL,
        [Hostname] nvarchar(253) NOT NULL,
        [HostnameKey] nvarchar(253) NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [EnrichmentSnapshotJson] nvarchar(max) NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [CreatedBy] nvarchar(256) NOT NULL,
        CONSTRAINT [PK_ReformRequests] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125175837_AddReformRequestSnapshot'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ReformRequests_CaseNumberKey_HostnameKey] ON [ReformRequests] ([CaseNumberKey], [HostnameKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125175837_AddReformRequestSnapshot'
)
BEGIN
    CREATE INDEX [IX_ReformRequests_CreatedAtUtc] ON [ReformRequests] ([CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125175837_AddReformRequestSnapshot'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261125175837_AddReformRequestSnapshot', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125183309_AddVCenterInventoryLookupHistory'
)
BEGIN
    CREATE TABLE [InventoryLookupSnapshots] (
        [Id] bigint NOT NULL IDENTITY,
        [Hostname] nvarchar(253) NOT NULL,
        [CollectedAtUtc] datetimeoffset NOT NULL,
        [SnapshotJson] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_InventoryLookupSnapshots] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125183309_AddVCenterInventoryLookupHistory'
)
BEGIN
    CREATE INDEX [IX_InventoryLookupSnapshots_Hostname_CollectedAtUtc] ON [InventoryLookupSnapshots] ([Hostname], [CollectedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125183309_AddVCenterInventoryLookupHistory'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261125183309_AddVCenterInventoryLookupHistory', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126120000_AddIntegrationConnectorConfigurations'
)
BEGIN
    CREATE TABLE [IntegrationConnectorConfigurations] (
        [ConnectorKey] nvarchar(30) NOT NULL,
        [BaseUrl] nvarchar(500) NOT NULL,
        [ClientId] nvarchar(256) NOT NULL,
        [Username] nvarchar(256) NOT NULL,
        [ProtectedCredentials] nvarchar(max) NOT NULL,
        [ModifiedAtUtc] datetimeoffset NOT NULL,
        [ModifiedBy] nvarchar(256) NOT NULL,
        CONSTRAINT [PK_IntegrationConnectorConfigurations] PRIMARY KEY ([ConnectorKey])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126120000_AddIntegrationConnectorConfigurations'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261126120000_AddIntegrationConnectorConfigurations', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261130153553_AddVirtualMachineStageOne')
BEGIN
    ALTER TABLE [ReformRequests] ADD [BackupConfirmedAtUtc] datetimeoffset NULL,
        [MonitoringPausedAtUtc] datetimeoffset NULL,
        [PlacementConfirmedAtUtc] datetimeoffset NULL,
        [ShutdownConfirmedAtUtc] datetimeoffset NULL,
        [VirtualMachineDelayDays] int NULL;
    EXEC(N'ALTER TABLE [ReformRequests] ADD CONSTRAINT [CK_ReformRequests_VmDelayDays]
        CHECK ([VirtualMachineDelayDays] IS NULL OR [VirtualMachineDelayDays] BETWEEN 0 AND 30)');
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130153553_AddVirtualMachineStageOne', N'10.0.12');
END;
COMMIT;
GO


BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261130155001_AddWorkflowDefinitions')
BEGIN
    CREATE TABLE [WorkflowDefinitions] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [NameKey] nvarchar(150) NOT NULL,
        [Description] nvarchar(1000) NOT NULL,
        [MachineType] nvarchar(20) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [CreatedBy] nvarchar(256) NOT NULL,
        [ModifiedAtUtc] datetimeoffset NOT NULL,
        [ModifiedBy] nvarchar(256) NOT NULL,
        CONSTRAINT [PK_WorkflowDefinitions] PRIMARY KEY ([Id])
    );
    CREATE TABLE [WorkflowSteps] (
        [Id] uniqueidentifier NOT NULL,
        [WorkflowId] uniqueidentifier NOT NULL,
        [StepOrder] int NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [Description] nvarchar(500) NOT NULL,
        [Mode] nvarchar(20) NOT NULL,
        [IsRequired] bit NOT NULL,
        [ResponsibleRole] nvarchar(50) NOT NULL,
        CONSTRAINT [PK_WorkflowSteps] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_WorkflowSteps_WorkflowDefinitions_WorkflowId] FOREIGN KEY ([WorkflowId]) REFERENCES [WorkflowDefinitions] ([Id]) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX [IX_WorkflowDefinitions_NameKey] ON [WorkflowDefinitions] ([NameKey]);
    CREATE INDEX [IX_WorkflowSteps_WorkflowId_StepOrder] ON [WorkflowSteps] ([WorkflowId], [StepOrder]);
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130155001_AddWorkflowDefinitions', N'10.0.12');
END;
COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261130161209_SeedDefaultVirtualMachineWorkflow')
BEGIN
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
    END;
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130161209_SeedDefaultVirtualMachineWorkflow', N'10.0.12');
END;
COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261201152950_AddResponsibleRoles')
BEGIN
    CREATE TABLE [ResponsibleRoles] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(50) NOT NULL,
        [NameKey] nvarchar(50) NOT NULL,
        [PrincipalType] nvarchar(10) NOT NULL,
        [PrincipalName] nvarchar(256) NOT NULL,
        CONSTRAINT [PK_ResponsibleRoles] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_ResponsibleRoles_NameKey] ON [ResponsibleRoles] ([NameKey]);
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261201152950_AddResponsibleRoles', N'10.0.12');
END;
COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261201161541_AddReformRequestWorkflowSteps')
BEGIN
    ALTER TABLE [ReformRequests] ADD [WorkflowName] nvarchar(150) NULL;
    CREATE TABLE [ReformRequestSteps] (
        [Id] uniqueidentifier NOT NULL,
        [ReformRequestId] uniqueidentifier NOT NULL,
        [StepOrder] int NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        [Description] nvarchar(500) NOT NULL,
        [Mode] nvarchar(20) NOT NULL,
        [IsRequired] bit NOT NULL,
        [ResponsibleRole] nvarchar(50) NOT NULL,
        [IsShutdownTrigger] bit NOT NULL,
        [ConfirmedAtUtc] datetimeoffset NULL,
        [ConfirmedBy] nvarchar(256) NULL,
        CONSTRAINT [PK_ReformRequestSteps] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ReformRequestSteps_ReformRequests_ReformRequestId] FOREIGN KEY ([ReformRequestId]) REFERENCES [ReformRequests] ([Id]) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX [IX_ReformRequestSteps_ReformRequestId_StepOrder] ON [ReformRequestSteps] ([ReformRequestId], [StepOrder]);
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261201161541_AddReformRequestWorkflowSteps', N'10.0.12');
END;
COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261204170000_RenameBuiltInWorkflowRoles')
BEGIN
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
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261204170000_RenameBuiltInWorkflowRoles', N'10.0.12');
END;
COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261204173000_CorrectBuiltInRoleNames')
BEGIN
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
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261204173000_CorrectBuiltInRoleNames', N'10.0.12');
END;
COMMIT;
GO