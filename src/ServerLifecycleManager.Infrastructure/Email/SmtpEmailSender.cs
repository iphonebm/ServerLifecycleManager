using System.IO;
using System.Net;
using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using MimeKit;
using ServerLifecycleManager.Application.Email;

namespace ServerLifecycleManager.Infrastructure.Email;

public sealed class SmtpEmailSender(
	ISmtpGatewaySettingsManager settingsManager,
	ILogger<SmtpEmailSender> logger) : IEmailSender
{
	public async Task<EmailDeliveryResult> SendAsync(
		string recipient,
		string subject,
		string body,
		CancellationToken cancellationToken = default)
	{
		SmtpGatewaySettings settings;
		try
		{
			settings = await settingsManager.GetForSendingAsync(cancellationToken);
		}
		catch (SqlException exception)
		{
			logger.LogWarning("SMTP settings could not be loaded due to SQL error {ErrorNumber}.", exception.Number);
			return EmailDeliveryResult.Failure("La configuration SMTP est inaccessible. Vérifiez la base et appliquez les migrations avant l’envoi.");
		}
		catch (InvalidOperationException exception)
		{
			logger.LogError("SMTP settings could not be loaded: {ErrorMessage}", exception.Message);
			return EmailDeliveryResult.Failure(exception.Message);
		}

		if (!TryValidateOptions(settings, out var from, out var validationMessage))
		{
			return EmailDeliveryResult.Failure(validationMessage);
		}

		if (!TryParseMailbox(recipient, out var to))
		{
			return EmailDeliveryResult.Failure("L’adresse du destinataire est invalide.");
		}

		if (string.IsNullOrWhiteSpace(subject)
			|| subject.Length > 500
			|| subject.IndexOfAny(['\r', '\n']) >= 0)
		{
			return EmailDeliveryResult.Failure("L’objet du courriel est obligatoire et ne doit pas dépasser 500 caractères ni contenir de saut de ligne.");
		}

		if (body is { Length: > 1_000_000 })
		{
			return EmailDeliveryResult.Failure("Le contenu du courriel dépasse la taille maximale autorisée.");
		}

		var message = new MimeMessage();
		message.From.Add(from);
		message.To.Add(to);
		message.Subject = subject;
		message.Body = new TextPart("plain") { Text = body ?? string.Empty };

		try
		{
			using var client = new SmtpClient
			{
				Timeout = settings.TimeoutSeconds * 1000
			};

			var socketOptions = settings.UseSslOnConnect
				? SecureSocketOptions.SslOnConnect
				: SecureSocketOptions.StartTls;

			await client.ConnectAsync(settings.Host.Trim(), settings.Port, socketOptions, cancellationToken);
			if (!string.IsNullOrWhiteSpace(settings.Username))
			{
				await client.AuthenticateAsync(settings.Username, settings.Password, cancellationToken);
			}

			var sendResult = await client.SendAsync(message, cancellationToken);
			if (!sendResult.AcceptedRecipients.Any(accepted =>
				string.Equals(accepted.Address, to.Address, StringComparison.OrdinalIgnoreCase)))
			{
				return EmailDeliveryResult.Failure("La passerelle SMTP n’a accepté aucun destinataire.");
			}

			return EmailDeliveryResult.Success();
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			logger.LogWarning("SMTP delivery timed out after {TimeoutSeconds} seconds.", settings.TimeoutSeconds);
			return EmailDeliveryResult.Failure("Le délai d’envoi vers la passerelle SMTP est dépassé.");
		}
		catch (CommandException exception)
		{
			return SmtpFailure(exception);
		}
		catch (ProtocolException exception)
		{
			return SmtpFailure(exception);
		}
		catch (AuthenticationException exception)
		{
			return SmtpFailure(exception);
		}
		catch (SslHandshakeException exception)
		{
			return SmtpFailure(exception);
		}
		catch (ServiceNotConnectedException exception)
		{
			return SmtpFailure(exception);
		}
		catch (ServiceNotAuthenticatedException exception)
		{
			return SmtpFailure(exception);
		}
		catch (SocketException exception)
		{
			logger.LogError("SMTP network connection failed with {ExceptionType}.", exception.GetType().Name);
			return EmailDeliveryResult.Failure("La passerelle SMTP est injoignable. Vérifiez son nom, son port et le réseau.");
		}
		catch (IOException exception)
		{
			logger.LogError("SMTP I/O failed with {ExceptionType}.", exception.GetType().Name);
			return EmailDeliveryResult.Failure("La communication avec la passerelle SMTP a échoué.");
		}
	}

	private EmailDeliveryResult SmtpFailure(Exception exception)
	{
		logger.LogError("SMTP delivery failed with {ExceptionType}.", exception.GetType().Name);
		return EmailDeliveryResult.Failure("La passerelle SMTP a refusé ou interrompu l’envoi. Vérifiez sa configuration et ses journaux.");
	}

	private static bool TryValidateOptions(SmtpGatewaySettings settings, out MailboxAddress sender, out string message)
	{
		sender = new MailboxAddress(string.Empty, "noreply@example.invalid");
		if (string.IsNullOrWhiteSpace(settings.Host)
			|| Uri.CheckHostName(settings.Host.Trim()) == UriHostNameType.Unknown
			|| settings.Port is < 1 or > 65535
			|| settings.TimeoutSeconds is < 1 or > 120)
		{
			message = "La passerelle SMTP n’est pas correctement configurée (hôte, port ou délai).";
			return false;
		}

		if (!TryParseMailbox(settings.SenderAddress, out sender))
		{
			message = "L’adresse d’expéditeur configurée est invalide.";
			return false;
		}

		var hasUsername = !string.IsNullOrWhiteSpace(settings.Username);
		var hasPassword = !string.IsNullOrWhiteSpace(settings.Password);
		if (hasUsername != hasPassword)
		{
			message = "La configuration SMTP doit fournir à la fois un identifiant et un mot de passe, ou aucun des deux.";
			return false;
		}

		sender.Name = settings.SenderName;
		message = string.Empty;
		return true;
	}

	private static bool TryParseMailbox(string? value, out MailboxAddress mailbox)
	{
		mailbox = new MailboxAddress(string.Empty, "invalid@example.invalid");
		if (string.IsNullOrWhiteSpace(value)
			|| !System.Net.Mail.MailAddress.TryCreate(value.Trim(), out var parsed)
			|| !string.Equals(parsed.Address, value.Trim(), StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		mailbox = new MailboxAddress(parsed.DisplayName, parsed.Address);
		return true;
	}
}
