namespace ServerLifecycleManager.Application.Email;

public sealed record SmtpGatewaySettings(
	string Host,
	int Port,
	bool UseSslOnConnect,
	string SenderAddress,
	string SenderName,
	string Username,
	string Password,
	int TimeoutSeconds);

public sealed record SmtpGatewayAdminSettings(
	string Host,
	int Port,
	bool UseSslOnConnect,
	string SenderAddress,
	string SenderName,
	string Username,
	bool HasCredentials,
	int TimeoutSeconds,
	bool IsConfigured);

public sealed record SmtpSettingsOperationResult(bool IsSuccess, string Message);

public interface ISmtpGatewaySettingsManager
{
	Task<SmtpGatewaySettings> GetForSendingAsync(CancellationToken cancellationToken = default);

	Task<(SmtpGatewayAdminSettings? Settings, SmtpSettingsOperationResult Result)> GetForAdministrationAsync(
		CancellationToken cancellationToken = default);

	Task<SmtpSettingsOperationResult> SaveAsync(
		SmtpGatewaySettings settings,
		string modifiedBy,
		CancellationToken cancellationToken = default);
}
