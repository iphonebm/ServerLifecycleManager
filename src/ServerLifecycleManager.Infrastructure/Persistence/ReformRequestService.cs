using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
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
}
