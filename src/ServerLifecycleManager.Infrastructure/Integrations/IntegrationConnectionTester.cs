using System.Data;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ServerLifecycleManager.Application.Integrations;
using ServerLifecycleManager.Infrastructure.Persistence;

namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class IntegrationConnectionTester(
	IHttpClientFactory httpClientFactory,
	IIntegrationConnectorSettingsManager connectorSettingsManager,
	IConfiguration configuration,
	IHostEnvironment environment,
	ActiveDirectoryInventoryLookup activeDirectoryInventoryLookup,
	VCenterInventoryLookup vCenterInventoryLookup,
	NutanixInventoryLookup nutanixInventoryLookup,
	ILogger<IntegrationConnectionTester> logger) : IIntegrationConnectionTester
{
	private const string SqlServerConnectionStringName = "ServerLifecycleManager";

	public async Task<IntegrationConnectionStatus> TestGlpiAsync(CancellationToken cancellationToken = default)
	{
		var glpi = (await connectorSettingsManager.GetRuntimeSettingsAsync(cancellationToken)).Glpi;
		if (!TryCreateHttpsUri(glpi.BaseUrl, "api.php/token", out var tokenUri)
			|| !TryCreateHttpsUri(glpi.BaseUrl, "api.php/v2/Computer?limit=1", out var computerUri))
		{
			return Failure("GLPI", "L’URL de base est absente ou invalide. Une URL HTTPS est requise.");
		}

		if (string.IsNullOrWhiteSpace(glpi.ClientId)
			|| string.IsNullOrWhiteSpace(glpi.ClientSecret)
			|| string.IsNullOrWhiteSpace(glpi.Username)
			|| string.IsNullOrWhiteSpace(glpi.Password))
		{
			return Failure("GLPI", "La configuration OAuth2 est incomplète. Vérifiez les paramètres de l’hôte.");
		}

		try
		{
			var client = httpClientFactory.CreateClient("GLPI");
			using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, tokenUri)
			{
				Content = new FormUrlEncodedContent(new Dictionary<string, string>
				{
					["grant_type"] = "password",
					["client_id"] = glpi.ClientId,
					["client_secret"] = glpi.ClientSecret,
					["username"] = glpi.Username,
					["password"] = glpi.Password,
					["scope"] = "api"
				})
			};

			using var tokenResponse = await client.SendAsync(tokenRequest, cancellationToken);
			if (!tokenResponse.IsSuccessStatusCode)
			{
				return Failure("GLPI", DescribeHttpFailure("GLPI", tokenResponse.StatusCode));
			}

			var token = await tokenResponse.Content.ReadFromJsonAsync<GlpiTokenResponse>(cancellationToken);
			if (string.IsNullOrWhiteSpace(token?.AccessToken))
			{
				return Failure("GLPI", "GLPI n’a pas retourné de jeton OAuth2 valide.");
			}

			using var inventoryRequest = new HttpRequestMessage(HttpMethod.Get, computerUri);
			inventoryRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
			using var inventoryResponse = await client.SendAsync(inventoryRequest, cancellationToken);
			return inventoryResponse.IsSuccessStatusCode
				? Success("GLPI", "Connexion OAuth2 et accès en lecture à l’inventaire vérifiés.")
				: Failure("GLPI", DescribeHttpFailure("GLPI", inventoryResponse.StatusCode));
		}
		catch (HttpRequestException)
		{
			return Failure("GLPI", "Connexion impossible. Vérifiez le réseau, le certificat TLS et l’URL GLPI.");
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return Failure("GLPI", "Le délai de connexion à GLPI est dépassé.");
		}
		catch (JsonException)
		{
			return Failure("GLPI", "La réponse OAuth2 de GLPI est invalide.");
		}
	}

	public async Task<IntegrationConnectionStatus> TestActiveDirectoryAsync(
		ActiveDirectoryRuntimeSettings settings,
		CancellationToken cancellationToken = default) =>
		await activeDirectoryInventoryLookup.TestConnectionAsync(settings, cancellationToken);

	public async Task<IntegrationConnectionStatus> TestVCenterAsync(CancellationToken cancellationToken = default) =>
		await vCenterInventoryLookup.TestConnectionAsync(
			(await connectorSettingsManager.GetRuntimeSettingsAsync(cancellationToken)).VCenter,
			cancellationToken);

	public async Task<IntegrationConnectionStatus> TestNutanixAsync(CancellationToken cancellationToken = default) =>
		await nutanixInventoryLookup.TestConnectionAsync(
			(await connectorSettingsManager.GetRuntimeSettingsAsync(cancellationToken)).Nutanix,
			cancellationToken);

	public SqlServerConnectionInfo GetSqlServerConnectionInfo()
	{
		var connectionString = configuration.GetConnectionString(SqlServerConnectionStringName);
		if (string.IsNullOrWhiteSpace(connectionString))
		{
			return new SqlServerConnectionInfo(false, string.Empty, string.Empty, string.Empty, string.Empty);
		}

		try
		{
			var builder = new SqlConnectionStringBuilder(connectionString);
			var isWid = IsWidNamedPipe(builder.DataSource);
			var isConfigured = !string.IsNullOrWhiteSpace(builder.DataSource)
				&& !string.IsNullOrWhiteSpace(builder.InitialCatalog)
				&& (!isWid || builder.IntegratedSecurity);

			return new SqlServerConnectionInfo(
				isConfigured,
				builder.DataSource,
				builder.InitialCatalog,
				builder.IntegratedSecurity ? "Windows" : "SQL Server",
				isWid ? "WID local (canal nommé)" : "SQL Server (TLS)");
		}
		catch (ArgumentException)
		{
			return new SqlServerConnectionInfo(false, string.Empty, string.Empty, "Configuration invalide", string.Empty);
		}
	}

	public async Task<IntegrationConnectionStatus> TestSqlServerAsync(CancellationToken cancellationToken = default)
	{
		var connectionString = configuration.GetConnectionString(SqlServerConnectionStringName);
		if (string.IsNullOrWhiteSpace(connectionString))
		{
			return Failure("SQL Server", "La chaîne de connexion n’est pas configurée sur l’hôte.");
		}

		var isWid = false;
		try
		{
			var builder = new SqlConnectionStringBuilder(connectionString);
			if (string.IsNullOrWhiteSpace(builder.DataSource) || string.IsNullOrWhiteSpace(builder.InitialCatalog))
			{
				return Failure("SQL Server", "Le serveur et le nom de la base doivent être configurés.");
			}

			isWid = IsWidNamedPipe(builder.DataSource);
			if (isWid && !builder.IntegratedSecurity)
			{
				return Failure("Windows Internal Database", "WID requiert l’authentification Windows via son canal nommé local.");
			}

			builder = new SqlConnectionStringBuilder(DatabaseConnectionStringPolicy.EnforceTransportSecurity(builder.ConnectionString, environment.IsStaging()));
			builder.ConnectTimeout = Math.Clamp(builder.ConnectTimeout, 1, 30);

			await using var connection = new SqlConnection(builder.ConnectionString);
			await connection.OpenAsync(cancellationToken);
			await using var command = connection.CreateCommand();
			command.CommandText = "SELECT 1";
			command.CommandType = CommandType.Text;
			command.CommandTimeout = 10;
			var result = await command.ExecuteScalarAsync(cancellationToken);

			return result is int value && value == 1
				? Success("SQL Server", isWid
					? "Connexion locale à WID par canal nommé avec authentification Windows vérifiée. Le canal local ne transporte pas de session TLS."
					: builder.TrustServerCertificate
						? "Connexion SQL Server chiffrée sans validation du certificat en Staging ; requête de test exécutée."
						: "Connexion SQL Server chiffrée avec validation du certificat et requête de test exécutée.")
				: Failure("SQL Server", "La connexion a répondu, mais la requête de test n’a pas retourné le résultat attendu.");
		}
		catch (SqlException exception)
		{
			logger.LogWarning("SQL Server connection test failed with SQL error {ErrorNumber}.", exception.Number);
			return Failure("SQL Server", isWid
				? "Connexion WID impossible. Vérifiez que WID est installé sur ce serveur et que l’identité de l’application a accès au canal nommé et à la base."
				: "Connexion refusée ou impossible. Vérifiez le serveur, la base, les droits et la chaîne de certificats TLS.");
		}
		catch (ArgumentException)
		{
			return Failure("SQL Server", "La chaîne de connexion SQL Server est invalide.");
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return Failure("SQL Server", "Le délai de connexion à SQL Server est dépassé.");
		}
	}

	public async Task<IntegrationConnectionStatus> TestMecmAsync(CancellationToken cancellationToken = default)
	{
		var mecm = (await connectorSettingsManager.GetRuntimeSettingsAsync(cancellationToken)).Mecm;
		if (!TryCreateHttpsUri(mecm.AdminServiceUrl, "wmi/SMS_Site?$top=1", out var siteUri))
		{
			return Failure("MECM", "L’URL AdminService est absente ou invalide. Une URL HTTPS est requise.");
		}

		try
		{
			using var client = MecmAdminServiceHttpClient.Create(mecm);
			using var request = new HttpRequestMessage(HttpMethod.Get, siteUri);
			using var response = await client.SendAsync(request, cancellationToken);
			return response.IsSuccessStatusCode
				? Success("MECM", "Connexion à AdminService et accès en lecture à SMS_Site vérifiés.")
				: Failure("MECM", DescribeHttpFailure("MECM", response.StatusCode));
		}
		catch (HttpRequestException)
		{
			return Failure("MECM", "Connexion impossible. Vérifiez le réseau, le certificat TLS et l’URL AdminService.");
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return Failure("MECM", "Le délai de connexion à AdminService est dépassé.");
		}
	}

	private static bool IsWidNamedPipe(string dataSource) =>
		DatabaseConnectionStringPolicy.IsWidNamedPipe(dataSource);

	private static bool TryCreateHttpsUri(string baseUrl, string relativePath, out Uri uri)
	{
		uri = new Uri("https://localhost/");
		if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri)
			|| baseUri.Scheme != Uri.UriSchemeHttps
			|| !string.IsNullOrEmpty(baseUri.UserInfo)
			|| !string.IsNullOrEmpty(baseUri.Query)
			|| !string.IsNullOrEmpty(baseUri.Fragment))
		{
			return false;
		}

		uri = new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/" + relativePath, UriKind.Absolute);
		return true;
	}

	private static IntegrationConnectionStatus Success(string systemName, string message) =>
		new(systemName, true, message, DateTimeOffset.UtcNow);

	private static IntegrationConnectionStatus Failure(string systemName, string message) =>
		new(systemName, false, message, DateTimeOffset.UtcNow);

	private static string DescribeHttpFailure(string systemName, HttpStatusCode statusCode) => statusCode switch
	{
		HttpStatusCode.Unauthorized => $"{systemName} a refusé l’authentification (HTTP 401).",
		HttpStatusCode.Forbidden => $"Le compte configuré n’a pas les droits de lecture requis ({systemName}, HTTP 403).",
		_ => $"{systemName} a répondu avec le code HTTP {(int)statusCode}."
	};

	private sealed class GlpiTokenResponse
	{
		[JsonPropertyName("access_token")]
		public string? AccessToken { get; init; }
	}
}
