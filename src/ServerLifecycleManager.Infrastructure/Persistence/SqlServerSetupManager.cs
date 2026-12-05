using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ServerLifecycleManager.Application.Database;
using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public sealed class SqlServerSetupManager(
	IConfiguration configuration,
	IDataProtectionProvider dataProtectionProvider,
	IHostEnvironment environment,
	ILogger<SqlServerSetupManager> logger) : ISqlServerSetupManager
{
	private const string ConnectionStringName = "ServerLifecycleManager";
	private const string ConnectionStringConfigurationKey = "ConnectionStrings:ServerLifecycleManager";
	private const string WindowsSettingsPrefix = "SLM-WINDOWS-CONNECTION-1\n";
	private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector("ServerLifecycleManager.DatabaseConnection.v1");
	private readonly SemaphoreSlim _settingsLock = new(1, 1);
	private string? _loadError;

	public SqlServerConnectionAdminSettings GetSettings()
	{
		var connectionString = configuration.GetConnectionString(ConnectionStringName);
		if (string.IsNullOrWhiteSpace(connectionString))
		{
			return new SqlServerConnectionAdminSettings(string.Empty, "ServerLifecycleManager", string.Empty, false, false, false,
				_loadError ?? "Saisissez les paramètres SQL Server pour configurer la base.", HasLoadError: _loadError is not null);
		}

		try
		{
			var builder = new SqlConnectionStringBuilder(connectionString);
			return new SqlServerConnectionAdminSettings(
				builder.DataSource,
				builder.InitialCatalog,
				builder.UserID,
				builder.IntegratedSecurity,
				!string.IsNullOrWhiteSpace(builder.DataSource) && !string.IsNullOrWhiteSpace(builder.InitialCatalog),
				!builder.IntegratedSecurity && !string.IsNullOrWhiteSpace(builder.Password),
				_loadError ?? string.Empty,
				environment.IsStaging() && !DatabaseConnectionStringPolicy.IsWidNamedPipe(builder.DataSource) && builder.TrustServerCertificate,
				HasLoadError: _loadError is not null);
		}
		catch (ArgumentException)
		{
			return new SqlServerConnectionAdminSettings(string.Empty, "ServerLifecycleManager", string.Empty, false, false, false,
				_loadError ?? "La chaîne de connexion SQL configurée sur l’hôte est invalide.", HasLoadError: _loadError is not null);
		}
	}

	public async Task LoadSavedConnectionAsync(CancellationToken cancellationToken = default)
	{
		var path = GetSettingsFilePath();
		if (!File.Exists(path))
		{
			return;
		}

		try
		{
			var savedSettings = await File.ReadAllTextAsync(path, cancellationToken);
			var connectionString = ReadSavedConnectionString(savedSettings);
			configuration[ConnectionStringConfigurationKey] = connectionString;
			_loadError = null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException or JsonException or InvalidDataException)
		{
			_loadError = "Les paramètres SQL enregistrés sont illisibles, invalides ou ne peuvent pas être déchiffrés. Vérifiez les droits du compte de service et les clés de protection des données.";
			logger.LogError("Saved SQL Server connection settings could not be loaded: {ExceptionType}", exception.GetType().Name);
		}
	}

	public async Task<IntegrationConnectionStatus> TestConnectionAsync(
		SqlServerConnectionSettings settings,
		bool skipCertificateValidationForTest = false,
		CancellationToken cancellationToken = default)
	{
		if (skipCertificateValidationForTest && !environment.IsDevelopment() && !environment.IsStaging())
		{
			return Failure("Le test sans validation du certificat est réservé aux environnements Development et Staging.");
		}
		if (!TryBuildConnectionStrings(settings, out var databaseConnectionString, out var error))
		{
			return Failure(error!);
		}
		if (skipCertificateValidationForTest && DatabaseConnectionStringPolicy.IsWidNamedPipe(settings.Server))
		{
			return Failure("La validation du certificat ne s’applique pas au canal nommé local WID ; désactivez cette option.");
		}

		try
		{
			var masterConnectionString = GetMasterConnectionString(databaseConnectionString);
			if (skipCertificateValidationForTest)
			{
				logger.LogWarning("SQL Server connection test requested without server certificate validation.");
				masterConnectionString = new SqlConnectionStringBuilder(masterConnectionString) { TrustServerCertificate = true }.ConnectionString;
			}
			await TestSqlConnectionAsync(masterConnectionString, cancellationToken);
			return new IntegrationConnectionStatus("SQL Server", true,
				skipCertificateValidationForTest
					? environment.IsStaging()
						? "Test réussi avec TLS sans vérification de l’identité du serveur. Vous pouvez installer le schéma avec cette dérogation en préproduction."
						: "Test réussi avec TLS sans vérification de l’identité du serveur. En développement, ce test ne permet pas d’enregistrer la connexion."
					: "Connexion au serveur SQL et authentification vérifiées. Vous pouvez maintenant créer la base et appliquer son schéma.", DateTimeOffset.UtcNow);
		}
		catch (SqlException exception)
		{
			logger.LogWarning("SQL Server setup connection test failed with SQL error {ErrorNumber}.", exception.Number);
			return Failure($"Connexion refusée par SQL Server (erreur {exception.Number}). Vérifiez le serveur, l’authentification, le mot de passe et le certificat TLS.");
		}
		catch (ArgumentException)
		{
			return Failure("Les paramètres de connexion SQL Server sont invalides.");
		}
	}

	public async Task<DatabaseSchemaUpdateResult> CreateDatabaseAndApplyMigrationsAsync(
		SqlServerConnectionSettings settings,
		bool trustServerCertificate = false,
		CancellationToken cancellationToken = default)
	{
		if (trustServerCertificate && !environment.IsStaging())
		{
			return new DatabaseSchemaUpdateResult(false, "La création sans validation du certificat est réservée à l’environnement Staging.");
		}
		if (!TryBuildConnectionStrings(settings, out var databaseConnectionString, out var error))
		{
			return new DatabaseSchemaUpdateResult(false, error!);
		}
		if (trustServerCertificate && DatabaseConnectionStringPolicy.IsWidNamedPipe(settings.Server))
		{
			return new DatabaseSchemaUpdateResult(false, "La validation du certificat ne s’applique pas au canal nommé local WID ; désactivez cette option.");
		}
		if (trustServerCertificate)
		{
			logger.LogWarning("SQL Server database setup requested without certificate validation in Staging.");
			databaseConnectionString = new SqlConnectionStringBuilder(databaseConnectionString) { TrustServerCertificate = true }.ConnectionString;
		}

		try
		{
			var masterConnectionString = GetMasterConnectionString(databaseConnectionString);
			await TestSqlConnectionAsync(masterConnectionString, cancellationToken);

			var databaseName = settings.Database.Trim();
			await using (var connection = new SqlConnection(masterConnectionString))
			{
				await connection.OpenAsync(cancellationToken);
				await using var command = connection.CreateCommand();
				command.CommandText = $"IF DB_ID(@databaseName) IS NULL CREATE DATABASE {QuoteIdentifier(databaseName)};";
				command.Parameters.AddWithValue("@databaseName", databaseName);
				await command.ExecuteNonQueryAsync(cancellationToken);
			}

			var options = new DbContextOptionsBuilder<ServerLifecycleManagerDbContext>()
				.UseSqlServer(databaseConnectionString)
				.Options;
			await using (var dbContext = new ServerLifecycleManagerDbContext(options))
			{
				await dbContext.Database.MigrateAsync(cancellationToken);
			}

			try
			{
				await SaveConnectionStringAsync(databaseConnectionString, cancellationToken);
			}
			catch (DatabaseSettingsSaveException exception)
			{
				logger.LogError("SQL Server connection settings save failed during {Stage}: {ExceptionType}, HResult {HResult:X8}.",
					exception.Stage, exception.InnerException!.GetType().Name, exception.InnerException.HResult);
				return new DatabaseSchemaUpdateResult(false,
					"La base a été initialisée et les migrations appliquées, mais la connexion n’a pas été enregistrée. " + exception.UserMessage);
			}
			configuration[ConnectionStringConfigurationKey] = databaseConnectionString;
			_loadError = null;
			return new DatabaseSchemaUpdateResult(true,
				$"La base « {databaseName} » est prête : elle a été créée si nécessaire et toutes les migrations ont été appliquées. Redémarrez l’application pour que tous les services utilisent cette connexion."
				+ (trustServerCertificate ? " En Staging, le certificat SQL ne sera pas vérifié pour cette connexion." : string.Empty));
		}
		catch (SqlException exception)
		{
			logger.LogError("SQL Server database creation or migration failed with SQL error {ErrorNumber}.", exception.Number);
			return new DatabaseSchemaUpdateResult(false,
				$"SQL Server a refusé la création de la base ou l’application des migrations (erreur {exception.Number}). Vérifiez les droits CREATE DATABASE et les droits de modification du schéma.");
		}
		catch (InvalidOperationException exception)
		{
			logger.LogError("SQL Server database migration failed: {ErrorMessage}", exception.Message);
			return new DatabaseSchemaUpdateResult(false, "La configuration Entity Framework ou le schéma de migrations est invalide.");
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
		{
			logger.LogError("SQL Server database setup failed: {ExceptionType}, HResult {HResult:X8}.", exception.GetType().Name, exception.HResult);
			return new DatabaseSchemaUpdateResult(false, "L’installation a échoué avant confirmation de l’enregistrement de la connexion. Vérifiez les journaux du serveur et l’état des migrations avant de réessayer.");
		}
	}

	private bool TryBuildConnectionStrings(
		SqlServerConnectionSettings settings,
		out string databaseConnectionString,
		out string? error)
	{
		databaseConnectionString = string.Empty;
		error = null;
		var server = settings.Server?.Trim() ?? string.Empty;
		var database = settings.Database?.Trim() ?? string.Empty;
		var username = settings.Username?.Trim() ?? string.Empty;
		var password = settings.Password ?? string.Empty;

		if (string.IsNullOrWhiteSpace(server) || server.Length > 256
			|| string.IsNullOrWhiteSpace(database) || database.Length > 128
			|| username.Length > 128 || password.Length > 2000
			|| (!settings.UseWindowsAuthentication && string.IsNullOrWhiteSpace(username)))
		{
			error = "Saisissez un serveur, un nom de base et des identifiants SQL valides (ou sélectionnez l’authentification Windows).";
			return false;
		}

		if (!settings.UseWindowsAuthentication && string.IsNullOrEmpty(password))
		{
			password = GetExistingPassword(server, database, username);
			if (string.IsNullOrEmpty(password))
			{
				error = "Le mot de passe SQL est requis. Pour conserver le mot de passe déjà configuré, laissez le champ vide sans modifier le serveur, la base ni le login.";
				return false;
			}
		}

		try
		{
			var builder = new SqlConnectionStringBuilder
			{
				DataSource = server,
				InitialCatalog = database,
				IntegratedSecurity = settings.UseWindowsAuthentication,
				Encrypt = !DatabaseConnectionStringPolicy.IsWidNamedPipe(server),
				TrustServerCertificate = false,
				ConnectTimeout = 15,
				PersistSecurityInfo = false,
				ApplicationName = "ServerLifecycleManager"
			};
			if (!settings.UseWindowsAuthentication)
			{
				builder.UserID = username;
				builder.Password = password;
			}

			databaseConnectionString = DatabaseConnectionStringPolicy.EnforceTransportSecurity(builder.ConnectionString);
			return true;
		}
		catch (ArgumentException)
		{
			error = "Les paramètres de connexion SQL Server sont invalides.";
			return false;
		}
	}

	private string GetExistingPassword(string server, string database, string username)
	{
		var existingConnectionString = configuration.GetConnectionString(ConnectionStringName);
		if (string.IsNullOrWhiteSpace(existingConnectionString))
		{
			return string.Empty;
		}

		try
		{
			var existing = new SqlConnectionStringBuilder(existingConnectionString);
			return !existing.IntegratedSecurity
				&& string.Equals(existing.DataSource, server, StringComparison.OrdinalIgnoreCase)
				&& string.Equals(existing.InitialCatalog, database, StringComparison.OrdinalIgnoreCase)
				&& string.Equals(existing.UserID, username, StringComparison.OrdinalIgnoreCase)
				? existing.Password
				: string.Empty;
		}
		catch (ArgumentException)
		{
			return string.Empty;
		}
	}

	private string ReadSavedConnectionString(string savedSettings)
	{
		if (string.IsNullOrWhiteSpace(savedSettings))
		{
			throw new InvalidDataException("The SQL Server connection settings file is empty.");
		}

		if (!savedSettings.StartsWith(WindowsSettingsPrefix, StringComparison.Ordinal))
		{
			var protectedConnectionString = _protector.Unprotect(savedSettings);
			_ = new SqlConnectionStringBuilder(protectedConnectionString);
			return protectedConnectionString;
		}

		var settings = JsonSerializer.Deserialize<WindowsConnectionSettings>(savedSettings[WindowsSettingsPrefix.Length..]);
		if (settings is null || string.IsNullOrWhiteSpace(settings.Server) || settings.Server.Length > 256
			|| string.IsNullOrWhiteSpace(settings.Database) || settings.Database.Length > 128)
		{
			throw new InvalidDataException("The Windows SQL Server connection settings are invalid.");
		}

		var builder = new SqlConnectionStringBuilder
		{
			DataSource = settings.Server,
			InitialCatalog = settings.Database,
			IntegratedSecurity = true,
			TrustServerCertificate = settings.TrustServerCertificate,
			ConnectTimeout = 15,
			PersistSecurityInfo = false,
			ApplicationName = "ServerLifecycleManager"
		};
		return DatabaseConnectionStringPolicy.EnforceTransportSecurity(builder.ConnectionString, environment.IsStaging());
	}

	private sealed record WindowsConnectionSettings(string Server, string Database, bool TrustServerCertificate);

	private string FormatSavedConnectionString(string connectionString)
	{
		var builder = new SqlConnectionStringBuilder(connectionString);
		if (builder.IntegratedSecurity)
		{
			return WindowsSettingsPrefix + JsonSerializer.Serialize(new WindowsConnectionSettings(
				builder.DataSource, builder.InitialCatalog, builder.TrustServerCertificate));
		}

		try
		{
			return _protector.Protect(connectionString);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException)
		{
			throw new DatabaseSettingsSaveException("protection", $"La protection des données a échoué ({exception.GetType().Name}, code 0x{exception.HResult:X8}). Vérifiez la persistance des clés Data Protection, le profil et les droits de l’identité du pool IIS ; consultez les journaux du serveur.", exception);
		}
	}

	private async Task SaveConnectionStringAsync(string connectionString, CancellationToken cancellationToken)
	{
		await _settingsLock.WaitAsync(cancellationToken);
		try
		{
			var savedSettings = FormatSavedConnectionString(connectionString);
			await WriteProtectedConnectionStringAsync(GetSettingsFilePath(), savedSettings, cancellationToken);
		}
		finally
		{
			_settingsLock.Release();
		}
	}

	private async Task WriteProtectedConnectionStringAsync(string path, string protectedConnectionString, CancellationToken cancellationToken)
	{
		var directory = Path.GetDirectoryName(path)!;
		var temporaryPath = path + ".tmp";
		try
		{
			Directory.CreateDirectory(directory);
			await File.WriteAllTextAsync(temporaryPath, protectedConnectionString, cancellationToken);
			File.Move(temporaryPath, path, overwrite: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new DatabaseSettingsSaveException("storage", $"Écriture impossible dans « {directory} » ({exception.GetType().Name}, code 0x{exception.HResult:X8}). Vérifiez les droits de modification de l’identité du pool IIS et l’espace disque.", exception);
		}
		finally
		{
			try
			{
				if (File.Exists(temporaryPath))
				{
					File.Delete(temporaryPath);
				}
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				logger.LogWarning("Temporary SQL settings file could not be removed: {ExceptionType}, HResult {HResult:X8}.", exception.GetType().Name, exception.HResult);
			}
		}
	}

	private sealed class DatabaseSettingsSaveException(string stage, string userMessage, Exception innerException)
		: Exception(userMessage, innerException)
	{
		public string Stage { get; } = stage;
		public string UserMessage { get; } = userMessage;
	}

	private static string GetSettingsFilePath()
	{
		var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		var settingsDirectory = string.IsNullOrWhiteSpace(localAppData) ? AppContext.BaseDirectory : localAppData;
		return Path.Combine(settingsDirectory, "ServerLifecycleManager", "database-connection.protected");
	}

	private static async Task TestSqlConnectionAsync(string connectionString, CancellationToken cancellationToken)
	{
		await using var connection = new SqlConnection(connectionString);
		await connection.OpenAsync(cancellationToken);
		await using var command = connection.CreateCommand();
		command.CommandText = "SELECT 1";
		command.CommandTimeout = 10;
		_ = await command.ExecuteScalarAsync(cancellationToken);
	}

	private static string GetMasterConnectionString(string databaseConnectionString)
	{
		var builder = new SqlConnectionStringBuilder(databaseConnectionString) { InitialCatalog = "master" };
		return builder.ConnectionString;
	}

	private static string QuoteIdentifier(string value) => $"[{value.Replace("]", "]]", StringComparison.Ordinal)}]";

	private static IntegrationConnectionStatus Failure(string message) =>
		new("SQL Server", false, message, DateTimeOffset.UtcNow);
}