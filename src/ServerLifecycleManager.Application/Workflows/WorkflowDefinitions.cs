using System.Security.Claims;

namespace ServerLifecycleManager.Application.Workflows;

public static class WorkflowRoles
{
	public const string Admin = "SLM_Admin";
	public const string Technicien = "SLM_Technicien";
	public const string Exploitation = "SLM_Exploitation";
	public const string Demandeur = "SLM_Demandeur";
	public const string Validateur = "SLM_Validateur";

	public static readonly IReadOnlyList<string> All = [Admin, Technicien, Exploitation, Demandeur, Validateur];

	public static string? ResolveBuiltIn(string role) => role.ToUpperInvariant() switch
	{
		"SRVREF_ADMIN" or "SLM__ADMIN" or "SLM_ADMIN" => Admin,
		"SRVREF_TECHNICIEN" or "SLM__TECHNICIEN" or "SLM_TECHNICIEN" => Technicien,
		"SRVREF_EXPLOITATION" or "SLM__EXPLOITATION" or "SLM_EXPLOITATION" => Exploitation,
		"SRVREF_DEMANDEUR" or "SLM__DEMANDEUR" or "SLM_DEMANDEUR" => Demandeur,
		"SRVREF_VALIDATEUR" or "SLM__VALIDATEUR" or "SLM_VALIDATEUR" => Validateur,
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
