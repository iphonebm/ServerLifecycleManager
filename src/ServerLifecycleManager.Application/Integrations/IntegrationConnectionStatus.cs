namespace ServerLifecycleManager.Application.Integrations;

public sealed record IntegrationConnectionStatus(
	string SystemName,
	bool IsSuccess,
	string Message,
	DateTimeOffset CheckedAt);

public interface IIntegrationConnectionTester
{
	Task<IntegrationConnectionStatus> TestGlpiAsync(CancellationToken cancellationToken = default);

	Task<IntegrationConnectionStatus> TestMecmAsync(CancellationToken cancellationToken = default);

	Task<IntegrationConnectionStatus> TestActiveDirectoryAsync(ActiveDirectoryRuntimeSettings settings, CancellationToken cancellationToken = default);

	Task<IntegrationConnectionStatus> TestVCenterAsync(CancellationToken cancellationToken = default);

	Task<IntegrationConnectionStatus> TestNutanixAsync(CancellationToken cancellationToken = default);

	SqlServerConnectionInfo GetSqlServerConnectionInfo();

	Task<IntegrationConnectionStatus> TestSqlServerAsync(CancellationToken cancellationToken = default);
}
