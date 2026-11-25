namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class IntegrationOptions
{
	public const string SectionName = "Integrations";

	public GlpiOptions Glpi { get; set; } = new();

	public MecmOptions Mecm { get; set; } = new();
}

public sealed class GlpiOptions
{
	public string BaseUrl { get; set; } = string.Empty;

	public string ClientId { get; set; } = string.Empty;

	public string ClientSecret { get; set; } = string.Empty;

	public string Username { get; set; } = string.Empty;

	public string Password { get; set; } = string.Empty;
}

public sealed class MecmOptions
{
	public string AdminServiceUrl { get; set; } = string.Empty;
}
