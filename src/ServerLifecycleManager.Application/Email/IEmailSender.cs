namespace ServerLifecycleManager.Application.Email;

public interface IEmailSender
{
	Task<EmailDeliveryResult> SendAsync(
		string recipient,
		string subject,
		string body,
		CancellationToken cancellationToken = default);
}
