using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Application.Reforms;

public sealed record CreateReformRequestCommand(
	string CaseNumber,
	string Hostname,
	ServerInventoryLookupResult Inventory,
	string CreatedBy);

public sealed record CreateReformRequestResult(
	bool IsSuccess,
	Guid? RequestId,
	string Message);

public interface IReformRequestService
{
	Task<CreateReformRequestResult> CreateDraftAsync(
		CreateReformRequestCommand command,
		CancellationToken cancellationToken = default);
}
