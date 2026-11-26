using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public sealed class InventoryLookupHistoryService(
	ServerLifecycleManagerDbContext dbContext,
	IConfiguration configuration,
	ILogger<InventoryLookupHistoryService> logger) : IInventoryLookupHistory
{
	private static readonly JsonSerializerOptions SnapshotJsonOptions = new(JsonSerializerDefaults.Web);

	public async Task<InventoryLookupPersistenceResult> RecordAsync(
		ServerInventoryLookupResult lookup,
		CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager")))
		{
			return new InventoryLookupPersistenceResult(false,
				"Collecte terminée, mais non horodatée en base : configurez SQL Server et appliquez les migrations.");
		}

		var snapshot = JsonSerializer.Serialize(lookup, SnapshotJsonOptions);
		if (snapshot.Length > 2_000_000)
		{
			return new InventoryLookupPersistenceResult(false,
				"Collecte terminée, mais non enregistrée : l’instantané dépasse la taille maximale autorisée.");
		}

		var record = new InventoryLookupSnapshotEntity
		{
			Hostname = lookup.Hostname,
			CollectedAtUtc = lookup.CollectedAtUtc,
			SnapshotJson = snapshot
		};

		dbContext.InventoryLookupSnapshots.Add(record);
		try
		{
			await dbContext.SaveChangesAsync(cancellationToken);
			return new InventoryLookupPersistenceResult(true, "Collecte horodatée et enregistrée en base de données.");
		}
		catch (DbUpdateException exception) when (exception.InnerException is SqlException sqlException)
		{
			logger.LogError("Inventory lookup history could not be saved due to SQL error {ErrorNumber}.", sqlException.Number);
			dbContext.Entry(record).State = EntityState.Detached;
			return new InventoryLookupPersistenceResult(false,
				"Collecte terminée, mais l’horodatage n’a pas pu être enregistré en base. Vérifiez la connexion et les migrations SQL.");
		}
		catch (SqlException exception)
		{
			logger.LogError("Inventory lookup history could not be saved due to SQL error {ErrorNumber}.", exception.Number);
			dbContext.Entry(record).State = EntityState.Detached;
			return new InventoryLookupPersistenceResult(false,
				"Collecte terminée, mais l’horodatage n’a pas pu être enregistré en base. Vérifiez la connexion et les migrations SQL.");
		}
	}
}
