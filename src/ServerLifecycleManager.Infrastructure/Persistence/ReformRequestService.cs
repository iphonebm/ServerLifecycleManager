using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ServerLifecycleManager.Application.Integrations;
using ServerLifecycleManager.Application.Reforms;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public sealed class ReformRequestService(
	ServerLifecycleManagerDbContext dbContext,
	IConfiguration configuration,
	ILogger<ReformRequestService> logger) : IReformRequestService
{
	private static readonly JsonSerializerOptions SnapshotJsonOptions = new(JsonSerializerDefaults.Web);
	private static readonly Regex CaseNumberPattern = new(@"^[A-Za-z0-9][A-Za-z0-9._/-]{0,49}$", RegexOptions.CultureInvariant);
	private static readonly Regex HostnamePattern = new(@"^[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*$", RegexOptions.CultureInvariant);

	public async Task<CreateReformRequestResult> CreateDraftAsync(
		CreateReformRequestCommand command,
		CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(command.CaseNumber)
			|| !CaseNumberPattern.IsMatch(command.CaseNumber.Trim())
			|| string.IsNullOrWhiteSpace(command.Hostname)
			|| command.Hostname.Length > 253
			|| !HostnamePattern.IsMatch(command.Hostname.Trim())
			|| command.Inventory is null
			|| !string.Equals(command.Inventory.Hostname, command.Hostname.Trim(), StringComparison.OrdinalIgnoreCase)
			|| string.IsNullOrWhiteSpace(command.CreatedBy)
			|| command.CreatedBy.Trim().Length > 256)
		{
			return new CreateReformRequestResult(false, null, "Les informations de la fiche sont invalides ou incomplètes.");
		}

		if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager")))
		{
			return new CreateReformRequestResult(false, null, "Configurez d’abord la connexion SQL et appliquez les migrations avant d’enregistrer une fiche.");
		}

		try
		{
			var caseNumber = command.CaseNumber.Trim();
			var hostname = command.Hostname.Trim();
			var caseNumberKey = caseNumber.ToUpperInvariant();
			var hostnameKey = hostname.ToUpperInvariant();
			var exists = await dbContext.ReformRequests.AnyAsync(request =>
				request.CaseNumberKey == caseNumberKey && request.HostnameKey == hostnameKey, cancellationToken);
			if (exists)
			{
				return new CreateReformRequestResult(false, null, "Une fiche existe déjà pour ce numéro de dossier et ce hostname.");
			}

			var snapshot = JsonSerializer.Serialize(command.Inventory, SnapshotJsonOptions);
			if (snapshot.Length > 2_000_000)
			{
				return new CreateReformRequestResult(false, null, "L’instantané d’inventaire dépasse la taille maximale autorisée.");
			}

			var request = new ReformRequestEntity
			{
				Id = Guid.NewGuid(),
				CaseNumber = caseNumber,
				CaseNumberKey = caseNumberKey,
				Hostname = hostname,
				HostnameKey = hostnameKey,
				Status = "Brouillon",
				EnrichmentSnapshotJson = snapshot,
				CreatedAtUtc = DateTimeOffset.UtcNow,
				CreatedBy = command.CreatedBy.Trim()
			};
			dbContext.ReformRequests.Add(request);
			dbContext.AuditLogs.Add(new AuditLogEntity
			{
				Action = "Fiche de réforme créée",
				EntityName = "ReformRequest",
				EntityId = request.Id.ToString("D"),
				UserName = request.CreatedBy,
				CreatedAtUtc = request.CreatedAtUtc
			});

			await dbContext.SaveChangesAsync(cancellationToken);
			return new CreateReformRequestResult(true, request.Id, $"Fiche brouillon enregistrée (identifiant {request.Id:D}). Les informations GLPI, MECM, Active Directory et DNS sont conservées dans l’instantané.");
		}
		catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
		{
			return new CreateReformRequestResult(false, null, "Une fiche existe déjà pour ce numéro de dossier et ce hostname.");
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Reform request could not be saved due to SQL error {ErrorNumber}.", exception.Number);
			return new CreateReformRequestResult(false, null, "L’enregistrement a échoué. Vérifiez la connexion SQL et appliquez les migrations du schéma.");
		}
		catch (DbUpdateException exception)
		{
			logger.LogError("Reform request database update failed: {ExceptionType}", exception.GetType().Name);
			return new CreateReformRequestResult(false, null, "La base a refusé l’enregistrement de la fiche.");
		}
	}

	public async Task<ReformDraftListResult> GetMyDraftsAsync(
		string createdBy,
		CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(createdBy) || createdBy.Trim().Length > 256)
		{
			return new ReformDraftListResult(false, [], "L’identité de l’utilisateur est invalide.");
		}

		if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager")))
		{
			return new ReformDraftListResult(false, [], "La connexion à la base de données n’est pas configurée.");
		}

		try
		{
			var userName = createdBy.Trim();
			var drafts = await dbContext.ReformRequests.AsNoTracking()
				.Where(request => request.Status == "Brouillon" && request.CreatedBy == userName)
				.OrderByDescending(request => request.CreatedAtUtc)
				.Select(request => new ReformDraftSummary(request.Id, request.CaseNumber, request.Hostname, request.CreatedAtUtc))
				.ToListAsync(cancellationToken);
			return new ReformDraftListResult(true, drafts, string.Empty);
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Reform drafts could not be loaded due to SQL error {ErrorNumber}.", exception.Number);
			return new ReformDraftListResult(false, [], "Impossible de charger les brouillons. Vérifiez la connexion SQL et l’état du schéma.");
		}
	}

	public async Task<ReformDraftDetailsResult> GetMyDraftDetailsAsync(
		Guid requestId,
		string createdBy,
		CancellationToken cancellationToken = default)
	{
		if (requestId == Guid.Empty || string.IsNullOrWhiteSpace(createdBy) || createdBy.Trim().Length > 256)
		{
			return new ReformDraftDetailsResult(false, null, "La demande de consultation est invalide.");
		}

		if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager")))
		{
			return new ReformDraftDetailsResult(false, null, "La connexion à la base de données n’est pas configurée.");
		}

		try
		{
			var userName = createdBy.Trim();
			var draft = await dbContext.ReformRequests.AsNoTracking().SingleOrDefaultAsync(
				request => request.Id == requestId && request.Status == "Brouillon" && request.CreatedBy == userName,
				cancellationToken);
			if (draft is null)
			{
				return new ReformDraftDetailsResult(false, null, "Ce brouillon est introuvable ou ne vous appartient pas.");
			}

			var inventory = JsonSerializer.Deserialize<ServerInventoryLookupResult>(draft.EnrichmentSnapshotJson, SnapshotJsonOptions);
			if (inventory is null)
			{
				return new ReformDraftDetailsResult(false, null, "L’instantané d’inventaire de ce brouillon est vide ou invalide.");
			}

			return new ReformDraftDetailsResult(true,
				new ReformDraftDetails(draft.Id, draft.CaseNumber, draft.Hostname, draft.CreatedAtUtc, inventory),
				string.Empty);
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Reform draft {RequestId} details could not be loaded due to SQL error {ErrorNumber}.", requestId, exception.Number);
			return new ReformDraftDetailsResult(false, null, "Impossible de charger les informations du brouillon. Vérifiez la connexion SQL.");
		}
		catch (JsonException exception)
		{
			logger.LogError("Reform draft {RequestId} contains an invalid inventory snapshot: {ErrorMessage}", requestId, exception.Message);
			return new ReformDraftDetailsResult(false, null, "L’instantané d’inventaire de ce brouillon est endommagé et ne peut pas être affiché.");
		}
	}

	public async Task<RecentReformRequestsResult> GetRecentRequestsAsync(
		int count = 10,
		CancellationToken cancellationToken = default)
	{
		if (count is < 1 or > 100)
		{
			return new RecentReformRequestsResult(false, [], "Le nombre de demandes demandé est invalide.");
		}

		if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager")))
		{
			return new RecentReformRequestsResult(false, [], "La connexion à la base de données n’est pas configurée.");
		}

		try
		{
			var requests = await dbContext.ReformRequests.AsNoTracking()
				.OrderByDescending(request => request.CreatedAtUtc)
				.Take(count)
				.Select(request => new RecentReformRequest(
					request.Id,
					request.CaseNumber,
					request.Hostname,
					request.Status,
					request.CreatedAtUtc))
				.ToListAsync(cancellationToken);
			return new RecentReformRequestsResult(true, requests, string.Empty);
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Recent reform requests could not be loaded due to SQL error {ErrorNumber}.", exception.Number);
			return new RecentReformRequestsResult(false, [], "Impossible de charger les dernières demandes. Vérifiez la connexion SQL et l’état du schéma.");
		}
	}

	public async Task<ReformDraftOperationResult> DeleteDraftAsync(
		Guid requestId,
		string createdBy,
		CancellationToken cancellationToken = default)
	{
		if (requestId == Guid.Empty || string.IsNullOrWhiteSpace(createdBy) || createdBy.Trim().Length > 256)
		{
			return new ReformDraftOperationResult(false, "La demande de suppression est invalide.");
		}

		if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager")))
		{
			return new ReformDraftOperationResult(false, "La connexion à la base de données n’est pas configurée.");
		}

		try
		{
			var userName = createdBy.Trim();
			var draft = await dbContext.ReformRequests.SingleOrDefaultAsync(
				request => request.Id == requestId && request.Status == "Brouillon" && request.CreatedBy == userName,
				cancellationToken);
			if (draft is null)
			{
				return new ReformDraftOperationResult(false, "Ce brouillon est introuvable ou ne vous appartient pas.");
			}

			dbContext.ReformRequests.Remove(draft);
			dbContext.AuditLogs.Add(new AuditLogEntity
			{
				Action = "Brouillon de réforme supprimé",
				EntityName = "ReformRequest",
				EntityId = requestId.ToString("D"),
				UserName = userName,
				CreatedAtUtc = DateTimeOffset.UtcNow
			});
			await dbContext.SaveChangesAsync(cancellationToken);
			return new ReformDraftOperationResult(true, "Le brouillon a été supprimé.");
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Reform draft {RequestId} could not be deleted due to SQL error {ErrorNumber}.", requestId, exception.Number);
			return new ReformDraftOperationResult(false, "La suppression a échoué. Vérifiez la connexion SQL et l’état du schéma.");
		}
		catch (DbUpdateException exception)
		{
			logger.LogError("Reform draft {RequestId} deletion failed: {ExceptionType}", requestId, exception.GetType().Name);
			return new ReformDraftOperationResult(false, "La base de données a refusé la suppression du brouillon.");
		}
	}
}
