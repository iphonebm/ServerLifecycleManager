namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class IntegrationOptions
{
	public const string SectionName = "Integrations";

	public GlpiOptions Glpi { get; set; } = new();

	public MecmOptions Mecm { get; set; } = new();

	public ActiveDirectoryOptions ActiveDirectory { get; set; } = new();

	public VCenterOptions VCenter { get; set; } = new();

	public NutanixOptions Nutanix { get; set; } = new();
}

public sealed class NutanixOptions
{
	public string BaseUrl { get; set; } = string.Empty;

	public string Username { get; set; } = string.Empty;

	public string Password { get; set; } = string.Empty;
}

public sealed class VCenterOptions
{
	public string BaseUrl { get; set; } = string.Empty;

	public string Username { get; set; } = string.Empty;

	public string Password { get; set; } = string.Empty;
}

public sealed class ActiveDirectoryOptions
{
	public string LdapServer { get; set; } = string.Empty;

	public string SearchBaseDn { get; set; } = string.Empty;

	public string Username { get; set; } = string.Empty;

	public string Password { get; set; } = string.Empty;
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

	public string Username { get; set; } = string.Empty;

	public string Password { get; set; } = string.Empty;
}
