using Microsoft.EntityFrameworkCore;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public sealed class ServerLifecycleManagerDbContext(DbContextOptions<ServerLifecycleManagerDbContext> options) : DbContext(options)
{
	public DbSet<SmtpGatewayConfigurationEntity> SmtpGatewayConfigurations => Set<SmtpGatewayConfigurationEntity>();

	public DbSet<AuditLogEntity> AuditLogs => Set<AuditLogEntity>();

	public DbSet<ReformRequestEntity> ReformRequests => Set<ReformRequestEntity>();

	protected override void OnModelCreating(ModelBuilder modelBuilder)
	{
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
		reform.ToTable("ReformRequests");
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
	}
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
