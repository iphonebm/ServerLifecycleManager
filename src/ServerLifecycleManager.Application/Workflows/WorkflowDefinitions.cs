using System.Security.Claims;

namespace ServerLifecycleManager.Application.Workflows;

public static class WorkflowRoles
{
	public static readonly IReadOnlyList<string> All =
	[
		"SRVREF_DEMANDEUR",
		"SRVREF_TECHNICIEN",
		"SRVREF_VALIDATEUR",
		"SRVREF_EXPLOITATION",
		"SRVREF_ADMIN"
	];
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
