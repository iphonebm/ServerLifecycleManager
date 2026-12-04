using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ServerLifecycleManager.Application.Workflows;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public sealed class WorkflowAdministrationService(ServerLifecycleManagerDbContext dbContext) : IWorkflowAdministrationService
{
	private const int MaxSteps = 30;

	public async Task<IReadOnlyList<WorkflowInfo>> GetWorkflowsAsync(CancellationToken cancellationToken = default)
	{
		var workflows = await dbContext.WorkflowDefinitions
			.AsNoTracking()
			.Include(workflow => workflow.Steps)
			.OrderBy(workflow => workflow.Name)
			.ToListAsync(cancellationToken);

		return workflows
			.Select(workflow => new WorkflowInfo(
				workflow.Id, workflow.Name, workflow.Description, workflow.MachineType, workflow.IsActive,
				workflow.Steps.OrderBy(step => step.StepOrder)
					.Select(step => new WorkflowStepInfo(step.Id, step.StepOrder, step.Name, step.Description, step.Mode, step.IsRequired, step.ResponsibleRole))
					.ToArray()))
			.ToArray();
	}

	public async Task<WorkflowOperationResult> SaveWorkflowAsync(WorkflowInput input, ClaimsPrincipal user, CancellationToken cancellationToken = default)
	{
		var userName = GetAdministratorName(user);
		if (userName is null)
		{
			return new WorkflowOperationResult(false, "La gestion des workflows est réservée aux administrateurs.");
		}

		var validation = Validate(input);
		if (validation is not null)
		{
			return new WorkflowOperationResult(false, validation);
		}

		var name = input.Name.Trim();
		var nameKey = name.ToUpperInvariant();
		var now = DateTimeOffset.UtcNow;

		await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
		var customRoles = await dbContext.ResponsibleRoles.Select(role => role.Name).ToListAsync(cancellationToken);
		if (input.Steps.Any(step => !WorkflowRoles.All.Contains(step.ResponsibleRole) && !customRoles.Contains(step.ResponsibleRole, StringComparer.Ordinal)))
		{
			return new WorkflowOperationResult(false, "Un rôle responsable n’existe plus. Actualisez la liste des rôles.");
		}
		var workflow = input.Id is { } id
			? await dbContext.WorkflowDefinitions.Include(item => item.Steps).FirstOrDefaultAsync(item => item.Id == id, cancellationToken)
			: null;
		if (input.Id.HasValue && workflow is null)
		{
			return new WorkflowOperationResult(false, "Ce workflow n’existe plus. Actualisez la liste.");
		}

		if (await dbContext.WorkflowDefinitions.AnyAsync(item => item.NameKey == nameKey && item.Id != (workflow == null ? Guid.Empty : workflow.Id), cancellationToken))
		{
			return new WorkflowOperationResult(false, "Un workflow porte déjà ce nom.");
		}

		var isNew = workflow is null;
		if (workflow is null)
		{
			workflow = new WorkflowDefinitionEntity { Id = Guid.NewGuid(), CreatedAtUtc = now, CreatedBy = userName };
			dbContext.WorkflowDefinitions.Add(workflow);
		}

		workflow.Name = name;
		workflow.NameKey = nameKey;
		workflow.Description = input.Description.Trim();
		workflow.MachineType = input.MachineType;
		workflow.IsActive = input.IsActive;
		workflow.ModifiedAtUtc = now;
		workflow.ModifiedBy = userName;

		if (!isNew)
		{
			dbContext.WorkflowSteps.RemoveRange(workflow.Steps);
		}

		var order = 1;
		foreach (var step in input.Steps)
		{
			dbContext.WorkflowSteps.Add(new WorkflowStepEntity
			{
				Id = Guid.NewGuid(),
				WorkflowId = workflow.Id,
				StepOrder = order++,
				Name = step.Name.Trim(),
				Description = step.Description.Trim(),
				Mode = step.Mode,
				IsRequired = step.IsRequired,
				ResponsibleRole = step.ResponsibleRole
			});
		}

		dbContext.AuditLogs.Add(new AuditLogEntity
		{
			Action = isNew ? "Workflow créé" : "Workflow modifié",
			EntityName = "WorkflowDefinition",
			EntityId = workflow.Id.ToString("D"),
			UserName = userName,
			CreatedAtUtc = now
		});

		await dbContext.SaveChangesAsync(cancellationToken);
		await transaction.CommitAsync(cancellationToken);
		return new WorkflowOperationResult(true, isNew ? "Workflow créé." : "Workflow enregistré.", workflow.Id);
	}

	public async Task<WorkflowOperationResult> DeleteWorkflowAsync(Guid workflowId, ClaimsPrincipal user, CancellationToken cancellationToken = default)
	{
		var userName = GetAdministratorName(user);
		if (userName is null)
		{
			return new WorkflowOperationResult(false, "La gestion des workflows est réservée aux administrateurs.");
		}

		await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
		var workflow = await dbContext.WorkflowDefinitions.FirstOrDefaultAsync(item => item.Id == workflowId, cancellationToken);
		if (workflow is null)
		{
			return new WorkflowOperationResult(false, "Ce workflow n’existe plus.");
		}

		dbContext.WorkflowDefinitions.Remove(workflow);
		dbContext.AuditLogs.Add(new AuditLogEntity
		{
			Action = "Workflow supprimé",
			EntityName = "WorkflowDefinition",
			EntityId = workflowId.ToString("D"),
			UserName = userName,
			CreatedAtUtc = DateTimeOffset.UtcNow
		});
		await dbContext.SaveChangesAsync(cancellationToken);
		await transaction.CommitAsync(cancellationToken);
		return new WorkflowOperationResult(true, "Workflow supprimé.");
	}

	private static string? GetAdministratorName(ClaimsPrincipal user)
	{
		var userName = user.Identity?.Name?.Trim();
		return user.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(userName) && userName.Length <= 256 && user.IsInRole(WorkflowRoles.Admin)
			? userName
			: null;
	}

	private static string? Validate(WorkflowInput input)
	{
		if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 150)
		{
			return "Le nom du workflow est obligatoire (150 caractères maximum).";
		}

		if ((input.Description ?? string.Empty).Length > 1000)
		{
			return "La description du workflow est limitée à 1000 caractères.";
		}

		if (!WorkflowMachineTypes.All.Contains(input.MachineType))
		{
			return "Le type de machine est invalide.";
		}

		if (input.Steps.Count is 0 or > MaxSteps)
		{
			return $"Un workflow doit contenir de 1 à {MaxSteps} étapes.";
		}

		foreach (var step in input.Steps)
		{
			if (string.IsNullOrWhiteSpace(step.Name) || step.Name.Trim().Length > 150)
			{
				return "Chaque étape doit avoir un nom (150 caractères maximum).";
			}

			if ((step.Description ?? string.Empty).Length > 500)
			{
				return "La description d’une étape est limitée à 500 caractères.";
			}

			if (!WorkflowStepModes.All.Contains(step.Mode) || string.IsNullOrWhiteSpace(step.ResponsibleRole) || step.ResponsibleRole.Length > 50)
			{
				return "Le mode ou le rôle responsable d’une étape est invalide.";
			}
		}

		return null;
	}
}
