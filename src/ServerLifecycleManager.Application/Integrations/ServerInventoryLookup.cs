namespace ServerLifecycleManager.Application.Integrations;

public sealed record InventoryField(string Name, string Value);

public sealed record InventorySourceResult(
	string SourceName,
	bool IsConfigured,
	bool IsSuccess,
	bool IsFound,
	string Message,
	IReadOnlyList<InventoryField> Fields);

public sealed record ServerInventoryLookupResult(
	string Hostname,
	DateTimeOffset CollectedAtUtc,
	InventorySourceResult Glpi,
	InventorySourceResult Mecm,
	InventorySourceResult ActiveDirectory,
	InventorySourceResult Dns,
	InventorySourceResult VCenter,
	InventorySourceResult Nutanix,
	InventoryLookupPersistenceResult? Persistence = null);

public interface IServerInventoryLookup
{
	Task<ServerInventoryLookupResult> LookupAsync(
		string hostname,
		CancellationToken cancellationToken = default);
}
