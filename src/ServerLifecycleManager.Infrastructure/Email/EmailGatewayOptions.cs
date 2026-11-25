namespace ServerLifecycleManager.Infrastructure.Email;

public sealed class EmailGatewayOptions
{
	public const string SectionName = "Email";

	public string Host { get; set; } = string.Empty;

	public int Port { get; set; } = 587;

	public bool UseSslOnConnect { get; set; }

	public string SenderAddress { get; set; } = string.Empty;

	public string SenderName { get; set; } = "Server Lifecycle Manager";

	public string Username { get; set; } = string.Empty;

	public string Password { get; set; } = string.Empty;

	public int TimeoutSeconds { get; set; } = 15;
}
