using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Application.Reforms;

public sealed record CreateReformRequestCommand(
	string CaseNumber,
	string Hostname,
	ServerInventoryLookupResult Inventory,
	string CreatedBy,
	int? VirtualMachineDelayDays = null);

public sealed record CreateReformRequestResult(
	bool IsSuccess,
	Guid? RequestId,
	string Message);

public sealed record ReformDraftSummary(
	Guid Id,
	string CaseNumber,
	string Hostname,
	DateTimeOffset CreatedAtUtc);

public sealed record RecentReformRequest(
	Guid Id,
	string CaseNumber,
	string Hostname,
	string Status,
	DateTimeOffset CreatedAtUtc,
	int TotalSteps = 0,
	int CompletedSteps = 0,
	int? VirtualMachineDelayDays = null,
	DateTimeOffset? ShutdownConfirmedAtUtc = null)
{
	public int ProgressPercent => TotalSteps == 0 ? 0 : CompletedSteps * 100 / TotalSteps;
	public DateTimeOffset? PlannedDeletionAtUtc => VirtualMachineStageOne.CalculatePlannedDeletionAtUtc(ShutdownConfirmedAtUtc, VirtualMachineDelayDays);
}

public sealed record RecentReformRequestsResult(
	bool IsSuccess,
	IReadOnlyList<RecentReformRequest> Requests,
	string Message);

public sealed record ReformDraftListResult(
	bool IsSuccess,
	IReadOnlyList<ReformDraftSummary> Drafts,
	string Message);

public sealed record ReformDraftDetails(
	Guid Id,
	string CaseNumber,
	string Hostname,
	DateTimeOffset CreatedAtUtc,
	ServerInventoryLookupResult Inventory,
	VirtualMachineStageOne? VirtualMachineStageOne);

public sealed record VirtualMachineStageOne(
	int DelayDays,
	DateTimeOffset? BackupConfirmedAtUtc,
	DateTimeOffset? MonitoringPausedAtUtc,
	DateTimeOffset? ShutdownConfirmedAtUtc,
	DateTimeOffset? PlacementConfirmedAtUtc)
{
	public DateTimeOffset? PlannedDeletionAtUtc => CalculatePlannedDeletionAtUtc(ShutdownConfirmedAtUtc, DelayDays);

	public static DateTimeOffset? CalculatePlannedDeletionAtUtc(DateTimeOffset? shutdownConfirmedAtUtc, int? delayDays) =>
		delayDays is { } delay ? shutdownConfirmedAtUtc?.AddDays(delay) : null;
}

public enum VirtualMachineStageOneAction
{
	ConfirmBackup,
	ConfirmMonitoringPause,
	ConfirmShutdown,
	ConfirmPlacementAndNote
}

public sealed record ReformDraftDetailsResult(
	bool IsSuccess,
	ReformDraftDetails? Draft,
	string Message);

public sealed record ReformDraftOperationResult(bool IsSuccess, string Message);

public interface IReformRequestService
{
	Task<CreateReformRequestResult> CreateDraftAsync(
		CreateReformRequestCommand command,
		CancellationToken cancellationToken = default);

	Task<ReformDraftListResult> GetMyDraftsAsync(
		string createdBy,
		CancellationToken cancellationToken = default);

	Task<ReformDraftDetailsResult> GetMyDraftDetailsAsync(
		Guid requestId,
		string createdBy,
		CancellationToken cancellationToken = default);

	Task<RecentReformRequestsResult> GetRecentRequestsAsync(
		int count = 10,
		CancellationToken cancellationToken = default);

	Task<ReformDraftOperationResult> ConfirmVirtualMachineActionAsync(
		Guid requestId,
		VirtualMachineStageOneAction action,
		System.Security.Claims.ClaimsPrincipal user,
		CancellationToken cancellationToken = default);

	Task<ReformDraftOperationResult> DeleteDraftAsync(
		Guid requestId,
		string createdBy,
		CancellationToken cancellationToken = default);
}
