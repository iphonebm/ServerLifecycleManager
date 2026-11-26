using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class VCenterInventoryLookup(
	IHttpClientFactory httpClientFactory,
	ILogger<VCenterInventoryLookup> logger)
{
	private static readonly IReadOnlyDictionary<string, string> FieldNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["vm"] = "Identifiant VM vCenter",
		["name"] = "Nom de la machine virtuelle",
		["power_state"] = "État d’alimentation",
		["cpu_count"] = "Nombre de processeurs virtuels",
		["memory_size_MiB"] = "Mémoire (MiB)",
		["guest_OS"] = "Système d’exploitation invité",
		["hardware_version"] = "Version matérielle virtuelle"
	};

	public async Task<InventorySourceResult> LookupAsync(
		string hostname,
		VCenterRuntimeSettings settings,
		CancellationToken cancellationToken = default)
	{
		if (!TryGetBaseUri(settings, out var baseUri, out var configurationMessage))
		{
			return new InventorySourceResult("vCenter", false, false, false, configurationMessage, []);
		}

		VCenterApiSession session;
		try
		{
			session = await CreateSessionAsync(baseUri, settings, cancellationToken);
		}
		catch (HttpRequestException)
		{
			return new InventorySourceResult("vCenter", true, false, false,
				"Connexion à vCenter impossible. Vérifiez le réseau, les identifiants et le certificat TLS.", []);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return new InventorySourceResult("vCenter", true, false, false, "Le délai de réponse de vCenter est dépassé.", []);
		}
		catch (JsonException)
		{
			return new InventorySourceResult("vCenter", true, false, false, "vCenter a renvoyé une réponse de session invalide.", []);
		}
		catch (VCenterApiException exception)
		{
			return new InventorySourceResult("vCenter", true, false, false, exception.Message, []);
		}

		try
		{
			using var request = new HttpRequestMessage(HttpMethod.Get, CreateVmQueryUri(baseUri, session.ApiPrefix, hostname));
			request.Headers.Add("vmware-api-session-id", session.Id);
			using var response = await httpClientFactory.CreateClient("VCenter").SendAsync(request, cancellationToken);
			if (!response.IsSuccessStatusCode)
			{
				return new InventorySourceResult("vCenter", true, false, false, DescribeHttpFailure(response.StatusCode), []);
			}

			using var document = await JsonDocument.ParseAsync(
				await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
			var matches = GetItems(document.RootElement)
				.Where(item => string.Equals(GetString(item, "name"), hostname, StringComparison.OrdinalIgnoreCase))
				.Take(2)
				.ToArray();
			if (matches.Length == 0)
			{
				return new InventorySourceResult("vCenter", true, true, false,
					"Aucune machine virtuelle correspondant exactement à ce hostname n’a été trouvée.", []);
			}

			if (matches.Length > 1)
			{
				return new InventorySourceResult("vCenter", true, false, false,
					"Plusieurs machines virtuelles portent ce nom dans vCenter ; vérifiez les doublons.", []);
			}

			var fields = MapFields(matches[0]);
			return new InventorySourceResult("vCenter", true, true, true,
				fields.Count == 0 ? "Machine virtuelle trouvée, mais aucune propriété exploitable n’a été renvoyée." : "Machine virtuelle trouvée via l’API vCenter en lecture seule.", fields);
		}
		catch (HttpRequestException)
		{
			return new InventorySourceResult("vCenter", true, false, false, "La requête d’inventaire vCenter a échoué. Vérifiez le réseau et le certificat TLS.", []);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return new InventorySourceResult("vCenter", true, false, false, "Le délai de réponse de vCenter est dépassé.", []);
		}
		catch (JsonException)
		{
			return new InventorySourceResult("vCenter", true, false, false, "vCenter a renvoyé un inventaire JSON invalide.", []);
		}
		finally
		{
			await RevokeSessionAsync(baseUri, session);
		}
	}

	public async Task<IntegrationConnectionStatus> TestConnectionAsync(
		VCenterRuntimeSettings settings,
		CancellationToken cancellationToken = default)
	{
		if (!TryGetBaseUri(settings, out var baseUri, out var configurationMessage))
		{
			return new IntegrationConnectionStatus("vCenter", false, configurationMessage, DateTimeOffset.UtcNow);
		}

		try
		{
			var session = await CreateSessionAsync(baseUri, settings, cancellationToken);
			try
			{
				using var request = new HttpRequestMessage(HttpMethod.Get, CreateVmQueryUri(baseUri, session.ApiPrefix, "slm-read-access-check.invalid"));
				request.Headers.Add("vmware-api-session-id", session.Id);
				using var response = await httpClientFactory.CreateClient("VCenter").SendAsync(request, cancellationToken);
				return response.IsSuccessStatusCode
					? new IntegrationConnectionStatus("vCenter", true, "Authentification et accès en lecture à l’inventaire des machines virtuelles vérifiés.", DateTimeOffset.UtcNow)
					: new IntegrationConnectionStatus("vCenter", false, DescribeHttpFailure(response.StatusCode), DateTimeOffset.UtcNow);
			}
			finally
			{
				await RevokeSessionAsync(baseUri, session);
			}
		}
		catch (HttpRequestException)
		{
			return new IntegrationConnectionStatus("vCenter", false, "Connexion à vCenter impossible. Vérifiez le réseau, les identifiants et le certificat TLS.", DateTimeOffset.UtcNow);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return new IntegrationConnectionStatus("vCenter", false, "Le délai de connexion à vCenter est dépassé.", DateTimeOffset.UtcNow);
		}
		catch (JsonException)
		{
			return new IntegrationConnectionStatus("vCenter", false, "vCenter a renvoyé une réponse de session invalide.", DateTimeOffset.UtcNow);
		}
		catch (VCenterApiException exception)
		{
			return new IntegrationConnectionStatus("vCenter", false, exception.Message, DateTimeOffset.UtcNow);
		}
	}

	private static bool TryGetBaseUri(VCenterRuntimeSettings settings, out Uri baseUri, out string message)
	{
		baseUri = new Uri("https://localhost/");
		message = "Configurez l’URL HTTPS, le nom d’utilisateur et le mot de passe vCenter dans l’administration ou la configuration sécurisée de l’hôte.";
		if (string.IsNullOrWhiteSpace(settings.BaseUrl)
			|| string.IsNullOrWhiteSpace(settings.Username)
			|| string.IsNullOrWhiteSpace(settings.Password))
		{
			return false;
		}

		if (!Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out var parsed)
			|| parsed.Scheme != Uri.UriSchemeHttps
			|| !string.IsNullOrEmpty(parsed.UserInfo)
			|| !string.IsNullOrEmpty(parsed.Query)
			|| !string.IsNullOrEmpty(parsed.Fragment))
		{
			message = "L’URL vCenter doit être une URL HTTPS valide sans identifiants intégrés.";
			return false;
		}

		baseUri = new Uri(parsed.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
		message = string.Empty;
		return true;
	}

	private async Task<VCenterApiSession> CreateSessionAsync(
		Uri baseUri,
		VCenterRuntimeSettings settings,
		CancellationToken cancellationToken)
	{
		var client = httpClientFactory.CreateClient("VCenter");
		using var currentRequest = CreateSessionRequest(new Uri(baseUri, "api/session"), settings);
		using var currentResponse = await client.SendAsync(currentRequest, cancellationToken);
		if (currentResponse.StatusCode == HttpStatusCode.NotFound)
		{
			using var legacyRequest = CreateSessionRequest(new Uri(baseUri, "rest/com/vmware/cis/session"), settings);
			using var legacyResponse = await client.SendAsync(legacyRequest, cancellationToken);
			return await ReadSessionAsync(legacyResponse, "rest/", "rest/com/vmware/cis/session", cancellationToken);
		}

		return await ReadSessionAsync(currentResponse, "api/", "api/session", cancellationToken);
	}

	private static HttpRequestMessage CreateSessionRequest(Uri uri, VCenterRuntimeSettings settings)
	{
		var request = new HttpRequestMessage(HttpMethod.Post, uri);
		var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.Username}:{settings.Password}"));
		request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
		return request;
	}

	private static async Task<VCenterApiSession> ReadSessionAsync(
		HttpResponseMessage response,
		string apiPrefix,
		string sessionPath,
		CancellationToken cancellationToken)
	{
		if (!response.IsSuccessStatusCode)
		{
			throw new VCenterApiException(DescribeHttpFailure(response.StatusCode));
		}

		using var document = await JsonDocument.ParseAsync(
			await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
		var root = document.RootElement;
		var sessionId = root.ValueKind == JsonValueKind.String
			? root.GetString()
			: root.ValueKind == JsonValueKind.Object && root.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.String
				? value.GetString()
				: null;
		return !string.IsNullOrWhiteSpace(sessionId)
			? new VCenterApiSession(sessionId, apiPrefix, sessionPath)
			: throw new JsonException("vCenter n’a pas retourné d’identifiant de session.");
	}

	private async Task RevokeSessionAsync(Uri baseUri, VCenterApiSession session)
	{
		try
		{
			using var request = new HttpRequestMessage(HttpMethod.Delete, new Uri(baseUri, session.SessionPath));
			request.Headers.Add("vmware-api-session-id", session.Id);
			using var response = await httpClientFactory.CreateClient("VCenter").SendAsync(request, CancellationToken.None);
			if (!response.IsSuccessStatusCode)
			{
				logger.LogWarning("vCenter session cleanup returned HTTP {StatusCode}.", (int)response.StatusCode);
			}
		}
		catch (HttpRequestException)
		{
			logger.LogWarning("Could not revoke the temporary vCenter API session.");
		}
		catch (OperationCanceledException)
		{
			logger.LogWarning("Timed out while revoking the temporary vCenter API session.");
		}
	}

	private static Uri CreateVmQueryUri(Uri baseUri, string apiPrefix, string hostname) =>
		new(baseUri, $"{apiPrefix}vcenter/vm?filter.names={Uri.EscapeDataString(hostname)}");

	private static IEnumerable<JsonElement> GetItems(JsonElement root)
	{
		if (root.ValueKind == JsonValueKind.Array)
		{
			return root.EnumerateArray().ToArray();
		}

		if (root.ValueKind == JsonValueKind.Object
			&& TryGetProperty(root, "value", out var values)
			&& values.ValueKind == JsonValueKind.Array)
		{
			return values.EnumerateArray().ToArray();
		}

		return [];
	}

	private static IReadOnlyList<InventoryField> MapFields(JsonElement item) =>
		item.ValueKind == JsonValueKind.Object
			? item.EnumerateObject()
				.Where(property => FieldNames.TryGetValue(property.Name, out _))
				.Select(property => new InventoryField(FieldNames[property.Name], ScalarValue(property.Value)))
				.Where(field => !string.IsNullOrWhiteSpace(field.Value))
				.ToArray()
			: [];

	private static string? GetString(JsonElement item, string propertyName) =>
		item.ValueKind == JsonValueKind.Object && TryGetProperty(item, propertyName, out var property)
			? ScalarValue(property)
			: null;

	private static bool TryGetProperty(JsonElement element, string propertyName, out JsonElement value)
	{
		foreach (var property in element.EnumerateObject())
		{
			if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
			{
				value = property.Value;
				return true;
			}
		}

		value = default;
		return false;
	}

	private static string ScalarValue(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.String => value.GetString() ?? string.Empty,
		JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.ToString(),
		_ => string.Empty
	};

	private static string DescribeHttpFailure(HttpStatusCode statusCode) => statusCode switch
	{
		HttpStatusCode.Unauthorized => "vCenter a refusé l’authentification (HTTP 401).",
		HttpStatusCode.Forbidden => "Le compte vCenter n’a pas les droits de lecture sur l’inventaire (HTTP 403).",
		_ => $"vCenter a répondu avec le code HTTP {(int)statusCode}."
	};

	private sealed record VCenterApiSession(string Id, string ApiPrefix, string SessionPath);

	private sealed class VCenterApiException(string message) : Exception(message)
	{
	}
}
