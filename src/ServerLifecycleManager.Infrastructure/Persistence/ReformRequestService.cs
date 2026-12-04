using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ServerLifecycleManager.Application.Integrations;
using ServerLifecycleManager.Application.Reforms;
using ServerLifecycleManager.Application.Workflows;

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
			|| command.VirtualMachineDelayDays is < 0 or > 30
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
			var isDemo = string.Equals(caseNumber, "DEMO", StringComparison.OrdinalIgnoreCase);
			// Le dossier DEMO peut être recréé à volonté pour rejouer la chaîne : sa clé d’unicité est rendue unique.
			var caseNumberKey = isDemo ? $"DEMO#{Guid.NewGuid():N}" : caseNumber.ToUpperInvariant();
			var hostnameKey = hostname.ToUpperInvariant();
			var exists = !isDemo && await dbContext.ReformRequests.AnyAsync(request =>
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
				VirtualMachineDelayDays = command.VirtualMachineDelayDays,
				CreatedAtUtc = DateTimeOffset.UtcNow,
				CreatedBy = command.CreatedBy.Trim()
			};
			var machineType = command.VirtualMachineDelayDays is null ? WorkflowMachineTypes.Physical : WorkflowMachineTypes.Virtual;
			var workflow = (await dbContext.WorkflowDefinitions.AsNoTracking().Include(item => item.Steps)
				.Where(item => item.IsActive && item.Steps.Any() && (item.MachineType == machineType || item.MachineType == WorkflowMachineTypes.Any))
				.ToListAsync(cancellationToken))
				.OrderBy(item => item.MachineType == machineType ? 0 : 1)
				.ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
				.FirstOrDefault();
			if (workflow is not null)
			{
				// Copie figée : les modifications ultérieures du workflow n’affectent pas les demandes existantes.
				request.WorkflowName = workflow.Name;
				request.Steps = workflow.Steps.OrderBy(step => step.StepOrder).Select((step, index) => new ReformRequestStepEntity
				{
					Id = Guid.NewGuid(),
					ReformRequestId = request.Id,
					StepOrder = index + 1,
					Name = step.Name,
					Description = step.Description,
					Mode = step.Mode,
					IsRequired = step.IsRequired,
					ResponsibleRole = step.ResponsibleRole,
					IsShutdownTrigger = ReformWorkflowSteps.IsShutdownStep(step.Name)
				}).ToList();
			}

			dbContext.ReformRequests.Add(request);
			dbContext.AuditLogs.Add(new AuditLogEntity
			{
				Action = isDemo ? "Fiche de réforme DEMO créée" : "Fiche de réforme créée",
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
			var draft = await dbContext.ReformRequests.AsNoTracking().Include(request => request.Steps).SingleOrDefaultAsync(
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

			var hasWorkflow = draft.Steps.Count > 0;
			var stage = !hasWorkflow && draft.VirtualMachineDelayDays is { } delay
				? new VirtualMachineStageOne(delay, draft.BackupConfirmedAtUtc, draft.MonitoringPausedAtUtc, draft.ShutdownConfirmedAtUtc, draft.PlacementConfirmedAtUtc)
				: null;
			var steps = draft.Steps.OrderBy(step => step.StepOrder).Select(step => new ReformRequestStep(
				step.Id, step.StepOrder, step.Name, step.Description, step.Mode, step.IsRequired,
				step.ResponsibleRole, step.IsShutdownTrigger, step.ConfirmedAtUtc, step.ConfirmedBy)).ToList();
			return new ReformDraftDetailsResult(true,
				new ReformDraftDetails(draft.Id, draft.CaseNumber, draft.Hostname, draft.CreatedAtUtc, inventory, stage,
					hasWorkflow ? draft.WorkflowName : null, draft.VirtualMachineDelayDays, steps),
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
					request.CreatedAtUtc,
					request.Steps.Count > 0 ? request.Steps.Count : (request.VirtualMachineDelayDays != null ? 4 : 0),
					request.Steps.Count > 0
						? request.Steps.Count(step => step.ConfirmedAtUtc != null)
						: (request.BackupConfirmedAtUtc != null ? 1 : 0)
							+ (request.MonitoringPausedAtUtc != null ? 1 : 0)
							+ (request.ShutdownConfirmedAtUtc != null ? 1 : 0)
							+ (request.PlacementConfirmedAtUtc != null ? 1 : 0),
					request.VirtualMachineDelayDays,
					request.Steps.Count > 0
						? request.Steps.Where(step => step.IsShutdownTrigger).Select(step => step.ConfirmedAtUtc).FirstOrDefault()
						: request.ShutdownConfirmedAtUtc))
				.ToListAsync(cancellationToken);
			return new RecentReformRequestsResult(true, requests, string.Empty);
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Recent reform requests could not be loaded due to SQL error {ErrorNumber}.", exception.Number);
			return new RecentReformRequestsResult(false, [], "Impossible de charger les dernières demandes. Vérifiez la connexion SQL et l’état du schéma.");
		}
	}

	public async Task<ReformDraftOperationResult> ConfirmVirtualMachineActionAsync(
		Guid requestId,
		VirtualMachineStageOneAction action,
		System.Security.Claims.ClaimsPrincipal user,
		CancellationToken cancellationToken = default)
	{
		var userName = user.Identity?.Name?.Trim();
		if (user.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(userName) || userName.Length > 256
			|| !(user.IsInRole(WorkflowRoles.Technicien) || user.IsInRole(WorkflowRoles.Exploitation) || user.IsInRole(WorkflowRoles.Admin)))
		{
			return new ReformDraftOperationResult(false, "Cette confirmation est réservée aux techniciens, à l’exploitation et aux administrateurs.");
		}

		if (requestId == Guid.Empty || !Enum.IsDefined(action))
		{
			return new ReformDraftOperationResult(false, "L’opération demandée est invalide.");
		}

		if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager")))
		{
			return new ReformDraftOperationResult(false, "La connexion à la base de données n’est pas configurée.");
		}

		try
		{
			await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
			var now = DateTimeOffset.UtcNow;
			var requests = dbContext.ReformRequests.Where(request => request.Id == requestId
				&& request.CreatedBy == userName && request.Status == "Brouillon" && request.VirtualMachineDelayDays != null && !request.Steps.Any());
			var affected = action switch
			{
				VirtualMachineStageOneAction.ConfirmBackup => await requests.Where(r => r.BackupConfirmedAtUtc == null)
					.ExecuteUpdateAsync(s => s.SetProperty(r => r.BackupConfirmedAtUtc, now), cancellationToken),
				VirtualMachineStageOneAction.ConfirmMonitoringPause => await requests.Where(r => r.BackupConfirmedAtUtc != null && r.MonitoringPausedAtUtc == null)
					.ExecuteUpdateAsync(s => s.SetProperty(r => r.MonitoringPausedAtUtc, now), cancellationToken),
				VirtualMachineStageOneAction.ConfirmShutdown => await requests.Where(r => r.MonitoringPausedAtUtc != null && r.ShutdownConfirmedAtUtc == null)
					.ExecuteUpdateAsync(s => s.SetProperty(r => r.ShutdownConfirmedAtUtc, now), cancellationToken),
				VirtualMachineStageOneAction.ConfirmPlacementAndNote => await requests.Where(r => r.ShutdownConfirmedAtUtc != null && r.PlacementConfirmedAtUtc == null)
					.ExecuteUpdateAsync(s => s.SetProperty(r => r.PlacementConfirmedAtUtc, now), cancellationToken),
				_ => 0
			};
			if (affected != 1)
			{
				return new ReformDraftOperationResult(false, "Confirmation impossible : vérifiez que le brouillon vous appartient, que l’étape précédente est confirmée et actualisez la fiche.");
			}

			dbContext.AuditLogs.Add(new AuditLogEntity
			{
				Action = $"Étape VM confirmée : {action}", EntityName = "ReformRequest",
				EntityId = requestId.ToString("D"), UserName = userName, CreatedAtUtc = now
			});
			await dbContext.SaveChangesAsync(cancellationToken);
			await transaction.CommitAsync(cancellationToken);
			return new ReformDraftOperationResult(true, "Opération manuelle confirmée et journalisée.");
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Virtual machine stage confirmation failed due to SQL error {ErrorNumber}.", exception.Number);
			return new ReformDraftOperationResult(false, "Impossible d’enregistrer la confirmation. Vérifiez la connexion SQL et le schéma.");
		}
		catch (DbUpdateException exception)
		{
			logger.LogError("Virtual machine stage confirmation database update failed: {ExceptionType}.", exception.GetType().Name);
			return new ReformDraftOperationResult(false, "La base a refusé la confirmation de l’opération.");
		}
	}

	public async Task<ReformDraftOperationResult> ConfirmWorkflowStepAsync(
		Guid requestId,
		Guid stepId,
		System.Security.Claims.ClaimsPrincipal user,
		CancellationToken cancellationToken = default)
	{
		var userName = user.Identity?.Name?.Trim();
		if (user.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(userName) || userName.Length > 256)
		{
			return new ReformDraftOperationResult(false, "Impossible d’identifier l’utilisateur connecté.");
		}

		if (requestId == Guid.Empty || stepId == Guid.Empty)
		{
			return new ReformDraftOperationResult(false, "L’opération demandée est invalide.");
		}

		if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager")))
		{
			return new ReformDraftOperationResult(false, "La connexion à la base de données n’est pas configurée.");
		}

		try
		{
			await using var transaction = await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
			var steps = await dbContext.ReformRequestSteps.AsNoTracking()
				.Where(step => step.ReformRequestId == requestId)
				.OrderBy(step => step.StepOrder)
				.ToListAsync(cancellationToken);
			var owned = steps.Count > 0 && await dbContext.ReformRequests.AnyAsync(
				request => request.Id == requestId && request.CreatedBy == userName && request.Status == "Brouillon", cancellationToken);
			var target = steps.SingleOrDefault(step => step.Id == stepId);
			if (!owned || target is null)
			{
				return new ReformDraftOperationResult(false, "Cette étape est introuvable ou la fiche ne vous appartient pas.");
			}

			if (target.ConfirmedAtUtc is not null)
			{
				return new ReformDraftOperationResult(false, "Cette étape est déjà confirmée ; actualisez la fiche.");
			}

			if (steps.Any(step => step.StepOrder < target.StepOrder && step.ConfirmedAtUtc is null))
			{
				return new ReformDraftOperationResult(false, "Confirmez d’abord les étapes précédentes.");
			}

			if (!await IsAuthorizedForRoleAsync(user, userName, target.ResponsibleRole, cancellationToken))
			{
				return new ReformDraftOperationResult(false, $"Cette étape est réservée au rôle responsable « {target.ResponsibleRole} » ou aux administrateurs.");
			}

			var now = DateTimeOffset.UtcNow;
			var affected = await dbContext.ReformRequestSteps
				.Where(step => step.Id == stepId && step.ConfirmedAtUtc == null)
				.ExecuteUpdateAsync(setters => setters
					.SetProperty(step => step.ConfirmedAtUtc, now)
					.SetProperty(step => step.ConfirmedBy, userName), cancellationToken);
			if (affected != 1)
			{
				return new ReformDraftOperationResult(false, "Confirmation impossible ; actualisez la fiche.");
			}

			dbContext.AuditLogs.Add(new AuditLogEntity
			{
				Action = "Étape de workflow confirmée", EntityName = "ReformRequest",
				EntityId = requestId.ToString("D"), UserName = userName, CreatedAtUtc = now
			});
			await dbContext.SaveChangesAsync(cancellationToken);
			await transaction.CommitAsync(cancellationToken);
			return new ReformDraftOperationResult(true, "Étape confirmée et journalisée.");
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Workflow step confirmation failed due to SQL error {ErrorNumber}.", exception.Number);
			return new ReformDraftOperationResult(false, "Impossible d’enregistrer la confirmation. Vérifiez la connexion SQL et le schéma.");
		}
		catch (DbUpdateException exception)
		{
			logger.LogError("Workflow step confirmation database update failed: {ExceptionType}.", exception.GetType().Name);
			return new ReformDraftOperationResult(false, "La base a refusé la confirmation de l’étape.");
		}
	}

	private async Task<bool> IsAuthorizedForRoleAsync(
		System.Security.Claims.ClaimsPrincipal user,
		string userName,
		string responsibleRole,
		CancellationToken cancellationToken)
	{
		if (user.IsInRole(WorkflowRoles.Admin))
		{
			return true;
		}

		if (WorkflowRoles.ResolveBuiltIn(responsibleRole) is { } group)
		{
			var key = responsibleRole.ToUpperInvariant();
			var groupKey = group.ToUpperInvariant();
			if (await dbContext.ResponsibleRoles.AsNoTracking().AnyAsync(item => item.NameKey == key || item.NameKey == groupKey, cancellationToken))
			{
				logger.LogError("Le rôle intégré {Role} entre en conflit avec un rôle personnalisé ; accès refusé.", responsibleRole);
				return false;
			}
			return user.IsInRole(group);
		}

		var roleKey = responsibleRole.ToUpperInvariant();
		var role = await dbContext.ResponsibleRoles.AsNoTracking().SingleOrDefaultAsync(item => item.NameKey == roleKey, cancellationToken);
		if (role is null)
		{
			return false;
		}

		return string.Equals(role.PrincipalType, DirectoryPrincipalTypes.User, StringComparison.Ordinal)
			? string.Equals(role.PrincipalName, userName, StringComparison.OrdinalIgnoreCase)
			: user.IsInRole(role.PrincipalName);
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
