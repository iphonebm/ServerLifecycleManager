namespace ServerLifecycleManager.Application.Integrations;

public sealed record SqlServerConnectionInfo(
	bool IsConfigured,
	string Server,
	string Database,
	string AuthenticationMode,
	string ConnectionMode);
