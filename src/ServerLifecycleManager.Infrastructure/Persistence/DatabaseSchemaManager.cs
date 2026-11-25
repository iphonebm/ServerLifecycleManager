using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ServerLifecycleManager.Application.Database;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public sealed class DatabaseSchemaManager(
	ServerLifecycleManagerDbContext dbContext,
	IConfiguration configuration,
	ILogger<DatabaseSchemaManager> logger) : IDatabaseSchemaManager
{
	public async Task<DatabaseSchemaUpdateResult> ApplyMigrationsAsync(CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager")))
		{
			return new DatabaseSchemaUpdateResult(false, "La connexion SQL Server n’est pas configurée.");
		}

		try
		{
			await dbContext.Database.MigrateAsync(cancellationToken);
			return new DatabaseSchemaUpdateResult(true, "Le schéma de la base de données est à jour.");
		}
		catch (SqlException exception)
		{
			logger.LogError("Database schema migration failed with SQL error {ErrorNumber}.", exception.Number);
			return new DatabaseSchemaUpdateResult(false, "La base a refusé la mise à jour. Vérifiez la connexion, les droits de création/modification du schéma et les journaux serveur.");
		}
		catch (InvalidOperationException exception)
		{
			logger.LogError("Database schema migration failed: {ErrorMessage}", exception.Message);
			return new DatabaseSchemaUpdateResult(false, "La configuration Entity Framework ou le schéma de migrations est invalide.");
		}
	}
}
