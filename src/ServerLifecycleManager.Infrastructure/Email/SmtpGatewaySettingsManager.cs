using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ServerLifecycleManager.Application.Email;
using ServerLifecycleManager.Infrastructure.Persistence;

namespace ServerLifecycleManager.Infrastructure.Email;

public sealed class SmtpGatewaySettingsManager(
	ServerLifecycleManagerDbContext dbContext,
	IOptions<EmailGatewayOptions> fallbackOptions,
	IDataProtectionProvider dataProtectionProvider,
	IConfiguration configuration,
	ILogger<SmtpGatewaySettingsManager> logger) : ISmtpGatewaySettingsManager
{
	private readonly EmailGatewayOptions _fallback = fallbackOptions.Value;
	private readonly bool _hasDatabaseConnection = !string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager"));
	private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector("ServerLifecycleManager.Email.SmtpPassword.v1");

	public async Task<SmtpGatewaySettings> GetForSendingAsync(CancellationToken cancellationToken = default)
	{
		if (!_hasDatabaseConnection)
		{
			return FromFallbackOptions();
		}

		var stored = await dbContext.SmtpGatewayConfigurations.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
		if (stored is null)
		{
			return FromFallbackOptions();
		}

		try
		{
			return MapToSettings(stored, string.IsNullOrEmpty(stored.ProtectedPassword)
				? string.Empty
				: _protector.Unprotect(stored.ProtectedPassword));
		}
		catch (CryptographicException exception)
		{
			logger.LogError("Stored SMTP password could not be decrypted. Data Protection keys may have changed.");
			throw new InvalidOperationException("Le secret SMTP stocké ne peut pas être déchiffré. Vérifiez la conservation des clés de protection des données.", exception);
		}
	}

	public async Task<(SmtpGatewayAdminSettings? Settings, SmtpSettingsOperationResult Result)> GetForAdministrationAsync(
		CancellationToken cancellationToken = default)
	{
		if (!_hasDatabaseConnection)
		{
			return (ToAdminSettings(FromFallbackOptions()), new SmtpSettingsOperationResult(true, "Configuration locale chargée ; une base SQL est requise pour enregistrer les changements."));
		}

		try
		{
			var stored = await dbContext.SmtpGatewayConfigurations.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			var settings = stored is null
				? ToAdminSettings(FromFallbackOptions())
				: ToAdminSettings(stored);
			return (settings, new SmtpSettingsOperationResult(true, string.Empty));
		}
		catch (SqlException exception)
		{
			logger.LogWarning("SMTP settings could not be loaded due to SQL error {ErrorNumber}.", exception.Number);
			return (null, new SmtpSettingsOperationResult(false, "Impossible de lire la configuration SMTP. Vérifiez la connexion SQL et appliquez les migrations du schéma."));
		}
		catch (InvalidOperationException exception)
		{
			logger.LogError("SMTP settings could not be loaded: {ErrorMessage}", exception.Message);
			return (null, new SmtpSettingsOperationResult(false, exception.Message));
		}
	}

	public async Task<SmtpSettingsOperationResult> SaveAsync(
		SmtpGatewaySettings settings,
		string modifiedBy,
		CancellationToken cancellationToken = default)
	{
		if (!_hasDatabaseConnection)
		{
			return new SmtpSettingsOperationResult(false, "Configurez d’abord la connexion SQL pour enregistrer les paramètres SMTP.");
		}

		if (!TryValidateSettings(settings, modifiedBy, out var validationMessage))
		{
			return new SmtpSettingsOperationResult(false, validationMessage);
		}

		try
		{
			await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
			var entity = await dbContext.SmtpGatewayConfigurations.SingleOrDefaultAsync(cancellationToken);
			var existingPassword = entity?.ProtectedPassword;
			if (entity is null)
			{
				entity = new SmtpGatewayConfigurationEntity { Id = 1 };
				dbContext.SmtpGatewayConfigurations.Add(entity);
			}

			entity.Host = settings.Host.Trim();
			entity.Port = settings.Port;
			entity.UseSslOnConnect = settings.UseSslOnConnect;
			entity.SenderAddress = settings.SenderAddress.Trim();
			entity.SenderName = settings.SenderName.Trim();
			entity.Username = settings.Username.Trim();
			entity.TimeoutSeconds = settings.TimeoutSeconds;
			entity.ModifiedAtUtc = DateTimeOffset.UtcNow;
			entity.ModifiedBy = modifiedBy.Trim();

			if (!string.IsNullOrEmpty(settings.Username)
				&& string.IsNullOrEmpty(settings.Password)
				&& string.IsNullOrEmpty(existingPassword)
				&& string.IsNullOrEmpty(_fallback.Password))
			{
				return new SmtpSettingsOperationResult(false, "Le mot de passe SMTP est requis pour activer l’authentification.");
			}

			entity.ProtectedPassword = string.IsNullOrEmpty(settings.Username)
				? string.Empty
				: !string.IsNullOrEmpty(settings.Password)
					? _protector.Protect(settings.Password)
					: existingPassword ?? ProtectFallbackPassword();

			dbContext.AuditLogs.Add(new AuditLogEntity
			{
				Action = "Configuration SMTP modifiée",
				EntityName = "SmtpGatewayConfiguration",
				EntityId = "1",
				UserName = entity.ModifiedBy,
				CreatedAtUtc = entity.ModifiedAtUtc
			});
			await dbContext.SaveChangesAsync(cancellationToken);
			await transaction.CommitAsync(cancellationToken);
			return new SmtpSettingsOperationResult(true, "La configuration SMTP a été enregistrée et journalisée.");
		}
		catch (SqlException exception)
		{
			logger.LogWarning("SMTP settings could not be saved due to SQL error {ErrorNumber}.", exception.Number);
			return new SmtpSettingsOperationResult(false, "L’enregistrement SMTP a échoué. Vérifiez la connexion SQL et que le schéma est à jour.");
		}
		catch (DbUpdateException exception)
		{
			logger.LogError("SMTP settings database update failed: {ExceptionType}", exception.GetType().Name);
			return new SmtpSettingsOperationResult(false, "La base a refusé l’enregistrement SMTP. Vérifiez les contraintes et les droits de la base.");
		}
	}

	private static bool TryValidateSettings(SmtpGatewaySettings settings, string modifiedBy, out string message)
	{
		if (string.IsNullOrWhiteSpace(settings.Host)
			|| settings.Host.Trim().Length > 255
			|| Uri.CheckHostName(settings.Host.Trim()) == UriHostNameType.Unknown
			|| settings.Port is < 1 or > 65535
			|| settings.TimeoutSeconds is < 1 or > 120
			|| string.IsNullOrWhiteSpace(settings.SenderName)
			|| settings.SenderName.Trim().Length > 200
			|| !MailAddress.TryCreate(settings.SenderAddress, out var sender)
			|| !string.Equals(sender.Address, settings.SenderAddress.Trim(), StringComparison.OrdinalIgnoreCase)
			|| settings.Username.Trim().Length > 256
			|| settings.Password.Length > 1000
			|| string.IsNullOrWhiteSpace(modifiedBy)
			|| modifiedBy.Trim().Length > 256)
		{
			message = "Les paramètres SMTP sont invalides ou dépassent les longueurs autorisées.";
			return false;
		}

		message = string.Empty;
		return true;
	}

	private SmtpGatewaySettings FromFallbackOptions() => new(
		_fallback.Host,
		_fallback.Port,
		_fallback.UseSslOnConnect,
		_fallback.SenderAddress,
		_fallback.SenderName,
		_fallback.Username,
		_fallback.Password,
		_fallback.TimeoutSeconds);

	private static SmtpGatewaySettings MapToSettings(SmtpGatewayConfigurationEntity entity, string password) => new(
		entity.Host,
		entity.Port,
		entity.UseSslOnConnect,
		entity.SenderAddress,
		entity.SenderName,
		entity.Username,
		password,
		entity.TimeoutSeconds);

	private static SmtpGatewayAdminSettings ToAdminSettings(SmtpGatewaySettings settings) => new(
		settings.Host,
		settings.Port,
		settings.UseSslOnConnect,
		settings.SenderAddress,
		settings.SenderName,
		settings.Username,
		!string.IsNullOrWhiteSpace(settings.Username) && !string.IsNullOrWhiteSpace(settings.Password),
		settings.TimeoutSeconds,
		!string.IsNullOrWhiteSpace(settings.Host) && !string.IsNullOrWhiteSpace(settings.SenderAddress));

	private static SmtpGatewayAdminSettings ToAdminSettings(SmtpGatewayConfigurationEntity settings) => new(
		settings.Host,
		settings.Port,
		settings.UseSslOnConnect,
		settings.SenderAddress,
		settings.SenderName,
		settings.Username,
		!string.IsNullOrWhiteSpace(settings.Username) && !string.IsNullOrWhiteSpace(settings.ProtectedPassword),
		settings.TimeoutSeconds,
		!string.IsNullOrWhiteSpace(settings.Host) && !string.IsNullOrWhiteSpace(settings.SenderAddress));

	private string ProtectFallbackPassword() => string.IsNullOrEmpty(_fallback.Password)
		? string.Empty
		: _protector.Protect(_fallback.Password);
}
