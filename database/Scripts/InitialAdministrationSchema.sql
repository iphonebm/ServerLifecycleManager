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
    ALTER TABLE [ReformRequests] ADD CONSTRAINT [CK_ReformRequests_VmDelayDays]
        CHECK ([VirtualMachineDelayDays] IS NULL OR [VirtualMachineDelayDays] BETWEEN 0 AND 30);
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
