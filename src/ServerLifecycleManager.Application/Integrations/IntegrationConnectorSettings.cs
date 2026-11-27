namespace ServerLifecycleManager.Application.Integrations;

public sealed record GlpiRuntimeSettings(string BaseUrl, string ClientId, string ClientSecret, string Username, string Password);

public sealed record MecmRuntimeSettings(string AdminServiceUrl, string Username, string Password);

public sealed record ActiveDirectoryRuntimeSettings(string LdapServer, string SearchBaseDn, string Username, string Password);

public sealed record VCenterRuntimeSettings(string BaseUrl, string Username, string Password);

public sealed record NutanixRuntimeSettings(string BaseUrl, string Username, string Password);

public sealed record IntegrationRuntimeSettings(
	GlpiRuntimeSettings Glpi,
	MecmRuntimeSettings Mecm,
	ActiveDirectoryRuntimeSettings ActiveDirectory,
	VCenterRuntimeSettings VCenter,
	NutanixRuntimeSettings Nutanix);

public sealed record GlpiConnectorAdminSettings(
	string BaseUrl,
	string ClientId,
	string Username,
	bool HasClientSecret,
	bool HasPassword);

public sealed record MecmConnectorAdminSettings(string AdminServiceUrl, string Username, bool HasPassword);

public sealed record ActiveDirectoryConnectorAdminSettings(string LdapServer, string SearchBaseDn, string Username, bool HasPassword);

public sealed record VCenterConnectorAdminSettings(string BaseUrl, string Username, bool HasPassword);

public sealed record NutanixConnectorAdminSettings(string BaseUrl, string Username, bool HasPassword);

public sealed record IntegrationConnectorsAdminSettings(
	GlpiConnectorAdminSettings Glpi,
	MecmConnectorAdminSettings Mecm,
	ActiveDirectoryConnectorAdminSettings ActiveDirectory,
	VCenterConnectorAdminSettings VCenter,
	NutanixConnectorAdminSettings Nutanix,
	bool CanSaveToDatabase,
	string Message);

public sealed record IntegrationConnectorSettingsResult(bool IsSuccess, string Message);

public interface IIntegrationConnectorSettingsManager
{
	Task<IntegrationRuntimeSettings> GetRuntimeSettingsAsync(CancellationToken cancellationToken = default);

	Task<(IntegrationConnectorsAdminSettings? Settings, IntegrationConnectorSettingsResult Result)> GetForAdministrationAsync(
		CancellationToken cancellationToken = default);

	Task<IntegrationConnectorSettingsResult> SaveGlpiAsync(GlpiRuntimeSettings settings, string modifiedBy, CancellationToken cancellationToken = default);

	Task<IntegrationConnectorSettingsResult> SaveMecmAsync(MecmRuntimeSettings settings, string modifiedBy, CancellationToken cancellationToken = default);

	Task<IntegrationConnectorSettingsResult> SaveActiveDirectoryAsync(ActiveDirectoryRuntimeSettings settings, string modifiedBy, CancellationToken cancellationToken = default);

	Task<IntegrationConnectorSettingsResult> SaveVCenterAsync(VCenterRuntimeSettings settings, string modifiedBy, CancellationToken cancellationToken = default);

	Task<IntegrationConnectorSettingsResult> SaveNutanixAsync(NutanixRuntimeSettings settings, string modifiedBy, CancellationToken cancellationToken = default);
}
