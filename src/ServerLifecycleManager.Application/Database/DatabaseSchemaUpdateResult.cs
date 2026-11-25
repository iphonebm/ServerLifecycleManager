namespace ServerLifecycleManager.Application.Database;

public sealed record DatabaseSchemaUpdateResult(bool IsSuccess, string Message);

public interface IDatabaseSchemaManager
{
	Task<DatabaseSchemaUpdateResult> ApplyMigrationsAsync(CancellationToken cancellationToken = default);
}
