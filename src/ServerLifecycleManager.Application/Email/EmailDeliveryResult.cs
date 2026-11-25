namespace ServerLifecycleManager.Application.Email;

public sealed record EmailDeliveryResult(bool IsSuccess, string Message)
{
	public static EmailDeliveryResult Success() => new(true, "Le courriel a été transmis à la passerelle SMTP.");

	public static EmailDeliveryResult Failure(string message) => new(false, message);
}
