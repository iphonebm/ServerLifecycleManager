using Microsoft.EntityFrameworkCore;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public sealed class ServerLifecycleManagerDbContext(DbContextOptions<ServerLifecycleManagerDbContext> options) : DbContext(options)
{
	public DbSet<SmtpGatewayConfigurationEntity> SmtpGatewayConfigurations => Set<SmtpGatewayConfigurationEntity>();

	public DbSet<AuditLogEntity> AuditLogs => Set<AuditLogEntity>();

	public DbSet<ReformRequestEntity> ReformRequests => Set<ReformRequestEntity>();

	public DbSet<InventoryLookupSnapshotEntity> InventoryLookupSnapshots => Set<InventoryLookupSnapshotEntity>();

	public DbSet<IntegrationConnectorConfigurationEntity> IntegrationConnectorConfigurations => Set<IntegrationConnectorConfigurationEntity>();

	public DbSet<WorkflowDefinitionEntity> WorkflowDefinitions => Set<WorkflowDefinitionEntity>();

	public DbSet<WorkflowStepEntity> WorkflowSteps => Set<WorkflowStepEntity>();

	public DbSet<ResponsibleRoleEntity> ResponsibleRoles => Set<ResponsibleRoleEntity>();

	public DbSet<ReformRequestStepEntity> ReformRequestSteps => Set<ReformRequestStepEntity>();

	protected override void OnModelCreating(ModelBuilder modelBuilder)
	{
		var role = modelBuilder.Entity<ResponsibleRoleEntity>();
		role.ToTable("ResponsibleRoles");
		role.HasKey(item => item.Id);
		role.Property(item => item.Name).HasMaxLength(50).IsRequired();
		role.Property(item => item.NameKey).HasMaxLength(50).IsRequired();
		role.Property(item => item.PrincipalType).HasMaxLength(10).IsRequired();
		role.Property(item => item.PrincipalName).HasMaxLength(256).IsRequired();
		role.HasIndex(item => item.NameKey).IsUnique();

		var workflow = modelBuilder.Entity<WorkflowDefinitionEntity>();
		workflow.ToTable("WorkflowDefinitions");
		workflow.HasKey(item => item.Id);
		workflow.Property(item => item.Name).HasMaxLength(150).IsRequired();
		workflow.Property(item => item.NameKey).HasMaxLength(150).IsRequired();
		workflow.Property(item => item.Description).HasMaxLength(1000).IsRequired();
		workflow.Property(item => item.MachineType).HasMaxLength(20).IsRequired();
		workflow.Property(item => item.CreatedAtUtc).IsRequired();
		workflow.Property(item => item.CreatedBy).HasMaxLength(256).IsRequired();
		workflow.Property(item => item.ModifiedAtUtc).IsRequired();
		workflow.Property(item => item.ModifiedBy).HasMaxLength(256).IsRequired();
		workflow.HasIndex(item => item.NameKey).IsUnique();
		workflow.HasMany(item => item.Steps).WithOne().HasForeignKey(step => step.WorkflowId).OnDelete(DeleteBehavior.Cascade);

		var workflowStep = modelBuilder.Entity<WorkflowStepEntity>();
		workflowStep.ToTable("WorkflowSteps");
		workflowStep.HasKey(step => step.Id);
		workflowStep.Property(step => step.Name).HasMaxLength(150).IsRequired();
		workflowStep.Property(step => step.Description).HasMaxLength(500).IsRequired();
		workflowStep.Property(step => step.Mode).HasMaxLength(20).IsRequired();
		workflowStep.Property(step => step.ResponsibleRole).HasMaxLength(50).IsRequired();
		workflowStep.HasIndex(step => new { step.WorkflowId, step.StepOrder });


		var connector = modelBuilder.Entity<IntegrationConnectorConfigurationEntity>();
		connector.ToTable("IntegrationConnectorConfigurations");
		connector.HasKey(configuration => configuration.ConnectorKey);
		connector.Property(configuration => configuration.ConnectorKey).HasMaxLength(30).IsRequired();
		connector.Property(configuration => configuration.BaseUrl).HasMaxLength(500).IsRequired();
		connector.Property(configuration => configuration.ClientId).HasMaxLength(256).IsRequired();
		connector.Property(configuration => configuration.Username).HasMaxLength(256).IsRequired();
		connector.Property(configuration => configuration.ProtectedCredentials).HasColumnType("nvarchar(max)").IsRequired();
		connector.Property(configuration => configuration.ModifiedAtUtc).IsRequired();
		connector.Property(configuration => configuration.ModifiedBy).HasMaxLength(256).IsRequired();

		var smtp = modelBuilder.Entity<SmtpGatewayConfigurationEntity>();
		smtp.ToTable("SmtpGatewayConfigurations", table => table.HasCheckConstraint("CK_SmtpGatewayConfigurations_SingletonId", "[Id] = 1"));
		smtp.HasKey(configuration => configuration.Id);
		smtp.Property(configuration => configuration.Id).ValueGeneratedNever();
		smtp.Property(configuration => configuration.Host).HasMaxLength(255).IsRequired();
		smtp.Property(configuration => configuration.Port).IsRequired();
		smtp.Property(configuration => configuration.SenderAddress).HasMaxLength(320).IsRequired();
		smtp.Property(configuration => configuration.SenderName).HasMaxLength(200).IsRequired();
		smtp.Property(configuration => configuration.Username).HasMaxLength(256).IsRequired();
		smtp.Property(configuration => configuration.ProtectedPassword).HasMaxLength(4000).IsRequired();
		smtp.Property(configuration => configuration.TimeoutSeconds).IsRequired();
		smtp.Property(configuration => configuration.ModifiedAtUtc).IsRequired();
		smtp.Property(configuration => configuration.ModifiedBy).HasMaxLength(256).IsRequired();

		var audit = modelBuilder.Entity<AuditLogEntity>();
		audit.ToTable("AuditLogs");
		audit.HasKey(entry => entry.Id);
		audit.Property(entry => entry.Action).HasMaxLength(100).IsRequired();
		audit.Property(entry => entry.EntityName).HasMaxLength(100).IsRequired();
		audit.Property(entry => entry.EntityId).HasMaxLength(100).IsRequired();
		audit.Property(entry => entry.UserName).HasMaxLength(256).IsRequired();
		audit.Property(entry => entry.CreatedAtUtc).IsRequired();
		audit.HasIndex(entry => entry.CreatedAtUtc);

		var reform = modelBuilder.Entity<ReformRequestEntity>();
		reform.ToTable("ReformRequests", table => table.HasCheckConstraint("CK_ReformRequests_VmDelayDays", "[VirtualMachineDelayDays] IS NULL OR [VirtualMachineDelayDays] BETWEEN 0 AND 30"));
		reform.HasKey(request => request.Id);
		reform.Property(request => request.CaseNumber).HasMaxLength(50).IsRequired();
		reform.Property(request => request.CaseNumberKey).HasMaxLength(50).IsRequired();
		reform.Property(request => request.Hostname).HasMaxLength(253).IsRequired();
		reform.Property(request => request.HostnameKey).HasMaxLength(253).IsRequired();
		reform.Property(request => request.Status).HasMaxLength(30).IsRequired();
		reform.Property(request => request.EnrichmentSnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
		reform.Property(request => request.CreatedAtUtc).IsRequired();
		reform.Property(request => request.CreatedBy).HasMaxLength(256).IsRequired();
		reform.HasIndex(request => new { request.CaseNumberKey, request.HostnameKey }).IsUnique();
		reform.HasIndex(request => request.CreatedAtUtc);
		reform.Property(request => request.WorkflowName).HasMaxLength(150);
		reform.HasMany(request => request.Steps).WithOne().HasForeignKey(step => step.ReformRequestId).OnDelete(DeleteBehavior.Cascade);

		var requestStep = modelBuilder.Entity<ReformRequestStepEntity>();
		requestStep.ToTable("ReformRequestSteps");
		requestStep.HasKey(step => step.Id);
		requestStep.Property(step => step.Name).HasMaxLength(150).IsRequired();
		requestStep.Property(step => step.Description).HasMaxLength(500).IsRequired();
		requestStep.Property(step => step.Mode).HasMaxLength(20).IsRequired();
		requestStep.Property(step => step.ResponsibleRole).HasMaxLength(50).IsRequired();
		requestStep.Property(step => step.ConfirmedBy).HasMaxLength(256);
		requestStep.HasIndex(step => new { step.ReformRequestId, step.StepOrder }).IsUnique();

		var inventoryLookup = modelBuilder.Entity<InventoryLookupSnapshotEntity>();
		inventoryLookup.ToTable("InventoryLookupSnapshots");
		inventoryLookup.HasKey(snapshot => snapshot.Id);
		inventoryLookup.Property(snapshot => snapshot.Hostname).HasMaxLength(253).IsRequired();
		inventoryLookup.Property(snapshot => snapshot.CollectedAtUtc).IsRequired();
		inventoryLookup.Property(snapshot => snapshot.SnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
		inventoryLookup.HasIndex(snapshot => new { snapshot.Hostname, snapshot.CollectedAtUtc });
	}
}

public sealed class ResponsibleRoleEntity
{
	public Guid Id { get; set; }
	public string Name { get; set; } = string.Empty;
	public string NameKey { get; set; } = string.Empty;
	public string PrincipalType { get; set; } = string.Empty;
	public string PrincipalName { get; set; } = string.Empty;
}

public sealed class WorkflowDefinitionEntity
{
	public Guid Id { get; set; }
	public string Name { get; set; } = string.Empty;
	public string NameKey { get; set; } = string.Empty;
	public string Description { get; set; } = string.Empty;
	public string MachineType { get; set; } = "Tous";
	public bool IsActive { get; set; } = true;
	public DateTimeOffset CreatedAtUtc { get; set; }
	public string CreatedBy { get; set; } = string.Empty;
	public DateTimeOffset ModifiedAtUtc { get; set; }
	public string ModifiedBy { get; set; } = string.Empty;
	public List<WorkflowStepEntity> Steps { get; set; } = [];
}

public sealed class WorkflowStepEntity
{
	public Guid Id { get; set; }
	public Guid WorkflowId { get; set; }
	public int StepOrder { get; set; }
	public string Name { get; set; } = string.Empty;
	public string Description { get; set; } = string.Empty;
	public string Mode { get; set; } = "Manuel";
	public bool IsRequired { get; set; } = true;
	public string ResponsibleRole { get; set; } = ServerLifecycleManager.Application.Workflows.WorkflowRoles.Technicien;
}

public sealed class ReformRequestStepEntity
{
	public Guid Id { get; set; }
	public Guid ReformRequestId { get; set; }
	public int StepOrder { get; set; }
	public string Name { get; set; } = string.Empty;
	public string Description { get; set; } = string.Empty;
	public string Mode { get; set; } = "Manuel";
	public bool IsRequired { get; set; } = true;
	public string ResponsibleRole { get; set; } = string.Empty;
	public bool IsShutdownTrigger { get; set; }
	public DateTimeOffset? ConfirmedAtUtc { get; set; }
	public string? ConfirmedBy { get; set; }
}

public sealed class InventoryLookupSnapshotEntity
{
	public long Id { get; set; }
	public string Hostname { get; set; } = string.Empty;
	public DateTimeOffset CollectedAtUtc { get; set; }
	public string SnapshotJson { get; set; } = string.Empty;
}

public sealed class ReformRequestEntity
{
	public Guid Id { get; set; }
	public string CaseNumber { get; set; } = string.Empty;
	public string CaseNumberKey { get; set; } = string.Empty;
	public string Hostname { get; set; } = string.Empty;
	public string HostnameKey { get; set; } = string.Empty;
	public string Status { get; set; } = "Brouillon";
	public string EnrichmentSnapshotJson { get; set; } = string.Empty;
	public int? VirtualMachineDelayDays { get; set; }
	public string? WorkflowName { get; set; }
	public List<ReformRequestStepEntity> Steps { get; set; } = [];
	public DateTimeOffset? BackupConfirmedAtUtc { get; set; }
	public DateTimeOffset? MonitoringPausedAtUtc { get; set; }
	public DateTimeOffset? ShutdownConfirmedAtUtc { get; set; }
	public DateTimeOffset? PlacementConfirmedAtUtc { get; set; }
	public DateTimeOffset CreatedAtUtc { get; set; }
	public string CreatedBy { get; set; } = string.Empty;
}

public sealed class AuditLogEntity
{
	public long Id { get; set; }
	public string Action { get; set; } = string.Empty;
	public string EntityName { get; set; } = string.Empty;
	public string EntityId { get; set; } = string.Empty;
	public string UserName { get; set; } = string.Empty;
	public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class IntegrationConnectorConfigurationEntity
{
	public string ConnectorKey { get; set; } = string.Empty;
	public string BaseUrl { get; set; } = string.Empty;
	public string ClientId { get; set; } = string.Empty;
	public string Username { get; set; } = string.Empty;
	public string ProtectedCredentials { get; set; } = string.Empty;
	public DateTimeOffset ModifiedAtUtc { get; set; }
	public string ModifiedBy { get; set; } = string.Empty;
}

public sealed class SmtpGatewayConfigurationEntity
{
	public int Id { get; set; }
	public string Host { get; set; } = string.Empty;
	public int Port { get; set; }
	public bool UseSslOnConnect { get; set; }
	public string SenderAddress { get; set; } = string.Empty;
	public string SenderName { get; set; } = string.Empty;
	public string Username { get; set; } = string.Empty;
	public string ProtectedPassword { get; set; } = string.Empty;
	public int TimeoutSeconds { get; set; }
	public DateTimeOffset ModifiedAtUtc { get; set; }
	public string ModifiedBy { get; set; } = string.Empty;
}
