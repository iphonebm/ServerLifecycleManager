using System.Security.Claims;

namespace ServerLifecycleManager.Application.Workflows;

public static class WorkflowRoles
{
	public const string Admin = "SLM__Admin";
	public const string Technicien = "SLM__Technicien";
	public const string Exploitation = "SLM__Exploitation";
	public const string Demandeur = "SLM__Demandeur";
	public const string Validateur = "SLM__Validateur";

	public static readonly IReadOnlyList<string> All = [Admin, Technicien, Exploitation, Demandeur, Validateur];

	public static string? ResolveBuiltIn(string role) => role.ToUpperInvariant() switch
	{
		"SRVREF_ADMIN" or "SLM__ADMIN" => Admin,
		"SRVREF_TECHNICIEN" or "SLM__TECHNICIEN" => Technicien,
		"SRVREF_EXPLOITATION" or "SLM__EXPLOITATION" => Exploitation,
		"SRVREF_DEMANDEUR" or "SLM__DEMANDEUR" => Demandeur,
		"SRVREF_VALIDATEUR" or "SLM__VALIDATEUR" => Validateur,
		_ => null
	};
}

public static class WorkflowMachineTypes
{
	public const string Any = "Tous";
	public const string Virtual = "Virtuelle";
	public const string Physical = "Physique";

	public static readonly IReadOnlyList<string> All = [Any, Virtual, Physical];
}

public static class WorkflowStepModes
{
	public const string Manual = "Manuel";
	public const string Automatic = "Automatique";

	public static readonly IReadOnlyList<string> All = [Manual, Automatic];
}

public sealed record WorkflowStepInfo(
	Guid Id,
	int Order,
	string Name,
	string Description,
	string Mode,
	bool IsRequired,
	string ResponsibleRole);

public sealed record WorkflowInfo(
	Guid Id,
	string Name,
	string Description,
	string MachineType,
	bool IsActive,
	IReadOnlyList<WorkflowStepInfo> Steps);

public sealed record WorkflowStepInput(
	Guid? Id,
	string Name,
	string Description,
	string Mode,
	bool IsRequired,
	string ResponsibleRole);

public sealed record WorkflowInput(
	Guid? Id,
	string Name,
	string Description,
	string MachineType,
	bool IsActive,
	IReadOnlyList<WorkflowStepInput> Steps);

public sealed record WorkflowOperationResult(bool IsSuccess, string Message, Guid? WorkflowId = null);

public interface IWorkflowAdministrationService
{
	Task<IReadOnlyList<WorkflowInfo>> GetWorkflowsAsync(CancellationToken cancellationToken = default);

	Task<WorkflowOperationResult> SaveWorkflowAsync(WorkflowInput input, ClaimsPrincipal user, CancellationToken cancellationToken = default);

	Task<WorkflowOperationResult> DeleteWorkflowAsync(Guid workflowId, ClaimsPrincipal user, CancellationToken cancellationToken = default);
}
