using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ServerLifecycleManager.Application.Integrations;
using ServerLifecycleManager.Infrastructure.Persistence;

namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class IntegrationConnectorSettingsManager(
	ServerLifecycleManagerDbContext dbContext,
	IOptions<IntegrationOptions> fallbackOptions,
	IDataProtectionProvider dataProtectionProvider,
	IConfiguration configuration,
	ILogger<IntegrationConnectorSettingsManager> logger) : IIntegrationConnectorSettingsManager
{
	private const string GlpiKey = "GLPI";
	private const string MecmKey = "MECM";
	private const string ActiveDirectoryKey = "ActiveDirectory";
	private const string VCenterKey = "vCenter";
	private const string NutanixKey = "Nutanix";
	private readonly IntegrationOptions _fallback = fallbackOptions.Value;
	private readonly bool _hasDatabaseConnection = !string.IsNullOrWhiteSpace(configuration.GetConnectionString("ServerLifecycleManager"));
	private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector("ServerLifecycleManager.IntegrationConnectorCredentials.v1");

	public async Task<IntegrationRuntimeSettings> GetRuntimeSettingsAsync(CancellationToken cancellationToken = default)
	{
		if (!_hasDatabaseConnection)
		{
			return FromFallbackOptions();
		}

		try
		{
			var stored = await dbContext.IntegrationConnectorConfigurations.AsNoTracking().ToDictionaryAsync(
				configuration => configuration.ConnectorKey,
				StringComparer.OrdinalIgnoreCase,
				cancellationToken);
			return MergeStoredSettings(stored);
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Integration connector settings could not be loaded from SQL error {ErrorNumber}; using host configuration until the database schema is available.", exception.Number);
			return FromFallbackOptions();
		}
	}

	public async Task<(IntegrationConnectorsAdminSettings? Settings, IntegrationConnectorSettingsResult Result)> GetForAdministrationAsync(
		CancellationToken cancellationToken = default)
	{
		try
		{
			var stored = _hasDatabaseConnection
				? await dbContext.IntegrationConnectorConfigurations.AsNoTracking().ToDictionaryAsync(
					configuration => configuration.ConnectorKey,
					StringComparer.OrdinalIgnoreCase,
					cancellationToken)
				: new Dictionary<string, IntegrationConnectorConfigurationEntity>(StringComparer.OrdinalIgnoreCase);
			var runtime = MergeStoredSettings(stored);
			var settings = new IntegrationConnectorsAdminSettings(
				new GlpiConnectorAdminSettings(runtime.Glpi.BaseUrl, runtime.Glpi.ClientId, runtime.Glpi.Username,
					HasSecret(stored, GlpiKey, "clientSecret", _fallback.Glpi.ClientSecret),
					HasSecret(stored, GlpiKey, "password", _fallback.Glpi.Password)),
				new MecmConnectorAdminSettings(runtime.Mecm.AdminServiceUrl, runtime.Mecm.Username,
					HasSecret(stored, MecmKey, "password", _fallback.Mecm.Password)),
				new ActiveDirectoryConnectorAdminSettings(runtime.ActiveDirectory.LdapServer, runtime.ActiveDirectory.SearchBaseDn,
					runtime.ActiveDirectory.Username,
					HasSecret(stored, ActiveDirectoryKey, "password", _fallback.ActiveDirectory.Password)),
				new VCenterConnectorAdminSettings(runtime.VCenter.BaseUrl, runtime.VCenter.Username,
					HasSecret(stored, VCenterKey, "password", _fallback.VCenter.Password)),
				new NutanixConnectorAdminSettings(runtime.Nutanix.BaseUrl, runtime.Nutanix.Username,
					HasSecret(stored, NutanixKey, "password", _fallback.Nutanix.Password)),
				_hasDatabaseConnection,
				_hasDatabaseConnection
					? string.Empty
					: "Configuration hôte chargée. Une base SQL est requise pour enregistrer les changements.");
			return (settings, new IntegrationConnectorSettingsResult(true, string.Empty));
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Integration connector settings could not be loaded due to SQL error {ErrorNumber}.", exception.Number);
			return (null, new IntegrationConnectorSettingsResult(false, "Impossible de lire les paramètres des connecteurs. Vérifiez la connexion SQL et appliquez les migrations du schéma."));
		}
		catch (CryptographicException)
		{
			logger.LogError("Stored integration connector credentials could not be decrypted.");
			return (null, new IntegrationConnectorSettingsResult(false, "Un secret de connecteur ne peut pas être déchiffré. Vérifiez la conservation des clés de protection des données."));
		}
		catch (JsonException exception)
		{
			logger.LogError("Stored integration connector credentials are invalid JSON: {ErrorMessage}", exception.Message);
			return (null, new IntegrationConnectorSettingsResult(false, "Les secrets enregistrés des connecteurs sont invalides."));
		}
	}

	public Task<IntegrationConnectorSettingsResult> SaveGlpiAsync(GlpiRuntimeSettings settings, string modifiedBy, CancellationToken cancellationToken = default)
	{
		if (!TryValidateEndpoint(settings.BaseUrl, "GLPI", modifiedBy, out var error)
			|| string.IsNullOrWhiteSpace(settings.ClientId)
			|| settings.ClientId.Trim().Length > 256
			|| string.IsNullOrWhiteSpace(settings.Username)
			|| settings.Username.Trim().Length > 256
			|| settings.ClientSecret.Length > 2000
			|| settings.Password.Length > 2000)
		{
			return Task.FromResult(new IntegrationConnectorSettingsResult(false, error ?? "Complétez l’URL, l’identifiant client et le nom d’utilisateur GLPI. Les secrets ne doivent pas dépasser 2 000 caractères."));
		}

		return SaveAsync(GlpiKey, settings.BaseUrl, settings.ClientId, settings.Username,
			new Dictionary<string, string?> { ["clientSecret"] = settings.ClientSecret, ["password"] = settings.Password },
			modifiedBy, cancellationToken);
	}

	public Task<IntegrationConnectorSettingsResult> SaveMecmAsync(MecmRuntimeSettings settings, string modifiedBy, CancellationToken cancellationToken = default)
	{
		var username = settings.Username?.Trim() ?? string.Empty;
		var password = settings.Password ?? string.Empty;
		if (!TryValidateEndpoint(settings.AdminServiceUrl, "MECM", modifiedBy, out var error)
			|| username.Length > 256
			|| password.Length > 2000)
		{
			return Task.FromResult(new IntegrationConnectorSettingsResult(false, error ?? "L'URL AdminService est requise. Le login et le mot de passe ne doivent pas dépasser 256 et 2 000 caractères respectivement."));
		}

		return SaveAsync(MecmKey, settings.AdminServiceUrl, string.Empty, username,
			new Dictionary<string, string?> { ["password"] = password },
			modifiedBy, cancellationToken);
	}

	public Task<IntegrationConnectorSettingsResult> SaveActiveDirectoryAsync(ActiveDirectoryRuntimeSettings settings, string modifiedBy, CancellationToken cancellationToken = default)
	{
		if (!TryValidateLdapEndpoint(settings.LdapServer, out var error)
			|| string.IsNullOrWhiteSpace(settings.SearchBaseDn)
			|| settings.SearchBaseDn.Trim().Length > 2048
			|| settings.Username.Trim().Length > 256
			|| settings.Password.Length > 2000
			|| (!string.IsNullOrWhiteSpace(settings.Password) && string.IsNullOrWhiteSpace(settings.Username))
			|| string.IsNullOrWhiteSpace(modifiedBy)
			|| modifiedBy.Trim().Length > 256)
		{
			return Task.FromResult(new IntegrationConnectorSettingsResult(false,
				error ?? "Saisissez une URL LDAP/LDAPS valide et une base de recherche. Pour utiliser un compte LDAP, renseignez son identifiant et son mot de passe."));
		}

		return SaveAsync(ActiveDirectoryKey, settings.LdapServer, settings.SearchBaseDn, settings.Username,
			new Dictionary<string, string?> { ["password"] = settings.Password }, modifiedBy, cancellationToken);
	}

	public Task<IntegrationConnectorSettingsResult> SaveVCenterAsync(VCenterRuntimeSettings settings, string modifiedBy, CancellationToken cancellationToken = default)
	{
		if (!TryValidateEndpoint(settings.BaseUrl, "vCenter", modifiedBy, out var error)
			|| string.IsNullOrWhiteSpace(settings.Username)
			|| settings.Username.Trim().Length > 256
			|| settings.Password.Length > 2000)
		{
			return Task.FromResult(new IntegrationConnectorSettingsResult(false, error ?? "Complétez l’URL HTTPS et le nom d’utilisateur vCenter."));
		}

		return SaveAsync(VCenterKey, settings.BaseUrl, string.Empty, settings.Username,
			new Dictionary<string, string?> { ["password"] = settings.Password }, modifiedBy, cancellationToken);
	}

	public Task<IntegrationConnectorSettingsResult> SaveNutanixAsync(NutanixRuntimeSettings settings, string modifiedBy, CancellationToken cancellationToken = default)
	{
		if (!TryValidateEndpoint(settings.BaseUrl, "Nutanix", modifiedBy, out var error)
			|| string.IsNullOrWhiteSpace(settings.Username)
			|| settings.Username.Trim().Length > 256
			|| settings.Password.Length > 2000)
		{
			return Task.FromResult(new IntegrationConnectorSettingsResult(false, error ?? "Complétez l’URL HTTPS et le nom d’utilisateur Prism Central."));
		}

		return SaveAsync(NutanixKey, settings.BaseUrl, string.Empty, settings.Username,
			new Dictionary<string, string?> { ["password"] = settings.Password }, modifiedBy, cancellationToken);
	}

	private async Task<IntegrationConnectorSettingsResult> SaveAsync(
		string connectorKey,
		string baseUrl,
		string clientId,
		string username,
		Dictionary<string, string?>? submittedSecrets,
		string modifiedBy,
		CancellationToken cancellationToken)
	{
		if (!_hasDatabaseConnection)
		{
			return new IntegrationConnectorSettingsResult(false, "Configurez d’abord la connexion SQL pour enregistrer les paramètres des connecteurs.");
		}

		if (string.IsNullOrWhiteSpace(modifiedBy) || modifiedBy.Trim().Length > 256)
		{
			return new IntegrationConnectorSettingsResult(false, "L’identité de l’administrateur est invalide.");
		}

		try
		{
			await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
			var entity = await dbContext.IntegrationConnectorConfigurations.SingleOrDefaultAsync(
				configuration => configuration.ConnectorKey == connectorKey, cancellationToken);
			var credentials = entity is null || string.IsNullOrWhiteSpace(entity.ProtectedCredentials)
				? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
				: JsonSerializer.Deserialize<Dictionary<string, string?>>(_protector.Unprotect(entity.ProtectedCredentials))
					?? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

			if (submittedSecrets is not null)
			{
				foreach (var (key, value) in submittedSecrets)
				{
					if (!string.IsNullOrWhiteSpace(value))
					{
						credentials[key] = value;
					}
				}
			}

			if (connectorKey == ActiveDirectoryKey
				&& !string.IsNullOrWhiteSpace(username)
				&& string.IsNullOrWhiteSpace(credentials.GetValueOrDefault("password"))
				&& string.IsNullOrWhiteSpace(_fallback.ActiveDirectory.Password))
			{
				return new IntegrationConnectorSettingsResult(false, "Un mot de passe est requis pour le compte LDAP. Laissez le champ vide uniquement pour conserver un mot de passe déjà enregistré ou fourni par l’hôte.");
			}

			if (connectorKey == MecmKey
				&& !string.IsNullOrWhiteSpace(username)
				&& string.IsNullOrWhiteSpace(credentials.GetValueOrDefault("password"))
				&& string.IsNullOrWhiteSpace(_fallback.Mecm.Password))
			{
				return new IntegrationConnectorSettingsResult(false, "Un mot de passe est requis pour le compte MECM. Laissez le champ vide uniquement pour conserver un mot de passe déjà enregistré ou fourni par l’hôte.");
			}

			if (connectorKey == GlpiKey
				&& (string.IsNullOrWhiteSpace(credentials.GetValueOrDefault("clientSecret")) && string.IsNullOrWhiteSpace(_fallback.Glpi.ClientSecret)
					|| string.IsNullOrWhiteSpace(credentials.GetValueOrDefault("password")) && string.IsNullOrWhiteSpace(_fallback.Glpi.Password)))
			{
				return new IntegrationConnectorSettingsResult(false, "Les deux secrets OAuth2 (secret client et mot de passe) sont requis. Laissez un champ vide uniquement pour conserver un secret déjà enregistré ou fourni par l’hôte.");
			}

			if (connectorKey == VCenterKey && string.IsNullOrWhiteSpace(credentials.GetValueOrDefault("password")) && string.IsNullOrWhiteSpace(_fallback.VCenter.Password))
			{
				return new IntegrationConnectorSettingsResult(false, "Le mot de passe vCenter est requis. Laissez le champ vide uniquement pour conserver le secret existant.");
			}

			if (connectorKey == NutanixKey && string.IsNullOrWhiteSpace(credentials.GetValueOrDefault("password")) && string.IsNullOrWhiteSpace(_fallback.Nutanix.Password))
			{
				return new IntegrationConnectorSettingsResult(false, "Le mot de passe Nutanix est requis. Laissez le champ vide uniquement pour conserver le secret existant.");
			}

			if (entity is null)
			{
				entity = new IntegrationConnectorConfigurationEntity { ConnectorKey = connectorKey };
				dbContext.IntegrationConnectorConfigurations.Add(entity);
			}

			entity.BaseUrl = baseUrl.Trim();
			entity.ClientId = clientId.Trim();
			entity.Username = username.Trim();
			entity.ProtectedCredentials = credentials.Count == 0 ? string.Empty : _protector.Protect(JsonSerializer.Serialize(credentials));
			entity.ModifiedAtUtc = DateTimeOffset.UtcNow;
			entity.ModifiedBy = modifiedBy.Trim();
			dbContext.AuditLogs.Add(new AuditLogEntity
			{
				Action = $"Configuration connecteur {connectorKey} modifiée",
				EntityName = "IntegrationConnectorConfiguration",
				EntityId = connectorKey,
				UserName = entity.ModifiedBy,
				CreatedAtUtc = entity.ModifiedAtUtc
			});
			await dbContext.SaveChangesAsync(cancellationToken);
			await transaction.CommitAsync(cancellationToken);
			return new IntegrationConnectorSettingsResult(true, $"La configuration {connectorKey} a été enregistrée et journalisée.");
		}
		catch (SqlException exception)
		{
			logger.LogWarning("Connector {ConnectorKey} settings could not be saved due to SQL error {ErrorNumber}.", connectorKey, exception.Number);
			return new IntegrationConnectorSettingsResult(false, "L’enregistrement a échoué. Vérifiez la connexion SQL et que le schéma est à jour.");
		}
		catch (DbUpdateException exception)
		{
			logger.LogError("Connector {ConnectorKey} settings database update failed: {ExceptionType}", connectorKey, exception.GetType().Name);
			return new IntegrationConnectorSettingsResult(false, "La base a refusé l’enregistrement des paramètres du connecteur.");
		}
		catch (CryptographicException)
		{
			logger.LogError("Stored credentials for connector {ConnectorKey} could not be decrypted.", connectorKey);
			return new IntegrationConnectorSettingsResult(false, "Le secret enregistré ne peut pas être déchiffré. Vérifiez la conservation des clés de protection des données.");
		}
		catch (JsonException exception)
		{
			logger.LogError("Stored credentials for connector {ConnectorKey} are invalid JSON: {ErrorMessage}", connectorKey, exception.Message);
			return new IntegrationConnectorSettingsResult(false, "Les secrets enregistrés du connecteur sont invalides.");
		}
	}

	private IntegrationRuntimeSettings MergeStoredSettings(IReadOnlyDictionary<string, IntegrationConnectorConfigurationEntity> stored)
	{
		var glpiCredentials = GetCredentials(stored, GlpiKey);
		var mecmCredentials = GetCredentials(stored, MecmKey);
		var vCenterCredentials = GetCredentials(stored, VCenterKey);
		var nutanixCredentials = GetCredentials(stored, NutanixKey);
		return new IntegrationRuntimeSettings(
			new GlpiRuntimeSettings(
				GetValue(stored, GlpiKey, entity => entity.BaseUrl, _fallback.Glpi.BaseUrl),
				GetValue(stored, GlpiKey, entity => entity.ClientId, _fallback.Glpi.ClientId),
				glpiCredentials.GetValueOrDefault("clientSecret") ?? _fallback.Glpi.ClientSecret,
				GetValue(stored, GlpiKey, entity => entity.Username, _fallback.Glpi.Username),
				glpiCredentials.GetValueOrDefault("password") ?? _fallback.Glpi.Password),
			new MecmRuntimeSettings(
				GetValue(stored, MecmKey, entity => entity.BaseUrl, _fallback.Mecm.AdminServiceUrl),
				GetValue(stored, MecmKey, entity => entity.Username, _fallback.Mecm.Username),
				mecmCredentials.GetValueOrDefault("password") ?? _fallback.Mecm.Password),
			new ActiveDirectoryRuntimeSettings(
				GetValue(stored, ActiveDirectoryKey, entity => entity.BaseUrl, _fallback.ActiveDirectory.LdapServer),
				GetValue(stored, ActiveDirectoryKey, entity => entity.ClientId, _fallback.ActiveDirectory.SearchBaseDn),
				GetValue(stored, ActiveDirectoryKey, entity => entity.Username, _fallback.ActiveDirectory.Username),
				GetCredentials(stored, ActiveDirectoryKey).GetValueOrDefault("password") ?? _fallback.ActiveDirectory.Password),
			new VCenterRuntimeSettings(
				GetValue(stored, VCenterKey, entity => entity.BaseUrl, _fallback.VCenter.BaseUrl),
				GetValue(stored, VCenterKey, entity => entity.Username, _fallback.VCenter.Username),
				vCenterCredentials.GetValueOrDefault("password") ?? _fallback.VCenter.Password),
			new NutanixRuntimeSettings(
				GetValue(stored, NutanixKey, entity => entity.BaseUrl, _fallback.Nutanix.BaseUrl),
				GetValue(stored, NutanixKey, entity => entity.Username, _fallback.Nutanix.Username),
				nutanixCredentials.GetValueOrDefault("password") ?? _fallback.Nutanix.Password));
	}

	private IntegrationRuntimeSettings FromFallbackOptions() => new(
		new GlpiRuntimeSettings(_fallback.Glpi.BaseUrl, _fallback.Glpi.ClientId, _fallback.Glpi.ClientSecret, _fallback.Glpi.Username, _fallback.Glpi.Password),
		new MecmRuntimeSettings(_fallback.Mecm.AdminServiceUrl, _fallback.Mecm.Username, _fallback.Mecm.Password),
		new ActiveDirectoryRuntimeSettings(_fallback.ActiveDirectory.LdapServer, _fallback.ActiveDirectory.SearchBaseDn,
			_fallback.ActiveDirectory.Username, _fallback.ActiveDirectory.Password),
		new VCenterRuntimeSettings(_fallback.VCenter.BaseUrl, _fallback.VCenter.Username, _fallback.VCenter.Password),
		new NutanixRuntimeSettings(_fallback.Nutanix.BaseUrl, _fallback.Nutanix.Username, _fallback.Nutanix.Password));

	private Dictionary<string, string?> GetCredentials(
		IReadOnlyDictionary<string, IntegrationConnectorConfigurationEntity> stored,
		string connectorKey)
	{
		if (!stored.TryGetValue(connectorKey, out var entity) || string.IsNullOrWhiteSpace(entity.ProtectedCredentials))
		{
			return new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
		}

		return JsonSerializer.Deserialize<Dictionary<string, string?>>(_protector.Unprotect(entity.ProtectedCredentials))
			?? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
	}

	private static string GetValue(
		IReadOnlyDictionary<string, IntegrationConnectorConfigurationEntity> stored,
		string key,
		Func<IntegrationConnectorConfigurationEntity, string> selector,
		string fallback) =>
		stored.TryGetValue(key, out var entity) && !string.IsNullOrWhiteSpace(selector(entity))
			? selector(entity)
			: fallback;

	private bool HasSecret(
		IReadOnlyDictionary<string, IntegrationConnectorConfigurationEntity> stored,
		string key,
		string credentialName,
		string fallback) =>
		!string.IsNullOrWhiteSpace(GetCredentials(stored, key).GetValueOrDefault(credentialName))
		|| !string.IsNullOrWhiteSpace(fallback);

	private static bool TryValidateLdapEndpoint(string endpoint, out string? error)
	{
		if (string.IsNullOrWhiteSpace(endpoint)
			|| endpoint.Trim().Length > 500
			|| !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
			|| (!string.Equals(uri.Scheme, "ldap", StringComparison.OrdinalIgnoreCase)
				&& !string.Equals(uri.Scheme, "ldaps", StringComparison.OrdinalIgnoreCase))
			|| !string.IsNullOrEmpty(uri.UserInfo)
			|| !string.IsNullOrEmpty(uri.Query)
			|| !string.IsNullOrEmpty(uri.Fragment)
			|| uri.AbsolutePath != "/")
		{
			error = "Le serveur doit être une URL LDAP ou LDAPS valide, par exemple ldap://ad.exemple.intra:389 ou ldaps://ad.exemple.intra:636.";
			return false;
		}

		error = null;
		return true;
	}

	private static bool TryValidateEndpoint(string endpoint, string connectorName, string modifiedBy, out string? error)
	{
		if (string.IsNullOrWhiteSpace(endpoint)
			|| endpoint.Trim().Length > 500
			|| !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
			|| uri.Scheme != Uri.UriSchemeHttps
			|| !string.IsNullOrEmpty(uri.UserInfo)
			|| !string.IsNullOrEmpty(uri.Query)
			|| !string.IsNullOrEmpty(uri.Fragment))
		{
			error = $"L’URL {connectorName} doit être une URL HTTPS valide (sans identifiants, paramètres ni fragment).";
			return false;
		}

		if (string.IsNullOrWhiteSpace(modifiedBy) || modifiedBy.Trim().Length > 256)
		{
			error = "L’identité de l’administrateur est invalide.";
			return false;
		}

		error = null;
		return true;
	}
}
