using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Application.Database;

public sealed record SqlServerConnectionSettings(
	string Server,
	string Database,
	string Username,
	string Password,
	bool UseWindowsAuthentication);

public sealed record SqlServerConnectionAdminSettings(
	string Server,
	string Database,
	string Username,
	bool UseWindowsAuthentication,
	bool IsConfigured,
	bool HasPassword,
	string Message,
	bool TrustServerCertificate = false,
	bool HasLoadError = false);

public interface ISqlServerSetupManager
{
	SqlServerConnectionAdminSettings GetSettings();

	Task LoadSavedConnectionAsync(CancellationToken cancellationToken = default);

	Task<IntegrationConnectionStatus> TestConnectionAsync(
		SqlServerConnectionSettings settings,
		bool skipCertificateValidationForTest = false,
		CancellationToken cancellationToken = default);

	Task<DatabaseSchemaUpdateResult> CreateDatabaseAndApplyMigrationsAsync(
		SqlServerConnectionSettings settings,
		bool trustServerCertificate = false,
		CancellationToken cancellationToken = default);
}