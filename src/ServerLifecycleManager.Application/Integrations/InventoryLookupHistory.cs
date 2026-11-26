namespace ServerLifecycleManager.Application.Integrations;

public sealed record InventoryLookupPersistenceResult(bool IsPersisted, string Message);

public interface IInventoryLookupHistory
{
	Task<InventoryLookupPersistenceResult> RecordAsync(
		ServerInventoryLookupResult lookup,
		CancellationToken cancellationToken = default);
}
