using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class ServerInventoryLookup(
	IHttpClientFactory httpClientFactory,
	IIntegrationConnectorSettingsManager connectorSettingsManager,
	ActiveDirectoryInventoryLookup activeDirectoryLookup,
	DnsInventoryLookup dnsInventoryLookup,
	VCenterInventoryLookup vCenterInventoryLookup,
	NutanixInventoryLookup nutanixInventoryLookup,
	IInventoryLookupHistory inventoryLookupHistory) : IServerInventoryLookup
{
	private static readonly IReadOnlyDictionary<string, string> GlpiFieldNames =
		new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			["name"] = "Nom",
			["serial"] = "Numéro de série",
			["otherserial"] = "N° d’inventaire",
			["uuid"] = "UUID matériel",
			["ipaddress"] = "Adresse IP",
			["cpu"] = "Processeur",
			["memory"] = "Mémoire (Mo)",
			["harddrive"] = "Stockage",
			["comment"] = "Commentaire",
			["contact"] = "Contact technique",
			["contact_num"] = "Téléphone du contact",
			["locations_id"] = "Site / emplacement",
			["manufacturers_id"] = "Constructeur",
			["computermodels_id"] = "Modèle",
			["computertypes_id"] = "Type",
			["operatingsystems_id"] = "Système d’exploitation",
			["operatingsystemversions_id"] = "Version du système",
			["operatingsystemservicepacks_id"] = "Service pack du système",
			["domains_id"] = "Domaine",
			["users_id"] = "Utilisateur associé",
			["groups_id"] = "Groupe associé",
			["states_id"] = "État GLPI",
			["date_creation"] = "Créé le",
			["date_mod"] = "Dernière mise à jour"
		};

	private static readonly IReadOnlyDictionary<string, string> MecmFieldNames =
		new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			["Name"] = "Nom",
			["ResourceId"] = "Identifiant de ressource",
			["ResourceType"] = "Type de ressource MECM",
			["SMSID"] = "Identifiant SMS",
			["Domain"] = "Domaine",
			["FullDomainName"] = "Nom DNS du domaine",
			["OperatingSystemNameandVersion"] = "Système d’exploitation",
			["LastLogonUserName"] = "Dernier utilisateur connecté",
			["LastLogonUserDomain"] = "Domaine du dernier utilisateur",
			["UserName"] = "Utilisateur inventorié",
			["UserDomain"] = "Domaine de l’utilisateur inventorié",
			["Client"] = "Client MECM installé",
			["ClientVersion"] = "Version du client MECM",
			["Active"] = "Ressource active",
			["IsVirtualMachine"] = "Machine virtuelle",
			["MACAddresses"] = "Adresses MAC",
			["SiteCode"] = "Code de site MECM",
			["DistinguishedName"] = "Chemin LDAP",
			["CreationDate"] = "Date de création de l’inventaire"
		};

	public async Task<ServerInventoryLookupResult> LookupAsync(
		string hostname,
		CancellationToken cancellationToken = default)
	{
		var settings = await connectorSettingsManager.GetRuntimeSettingsAsync(cancellationToken);
		var glpiTask = LookupGlpiAsync(hostname, settings.Glpi, cancellationToken);
		var mecmTask = LookupMecmAsync(hostname, settings.Mecm, cancellationToken);
		var activeDirectoryTask = activeDirectoryLookup.LookupAsync(hostname, cancellationToken);
		var dnsTask = dnsInventoryLookup.LookupAsync(hostname, cancellationToken);
		var vCenterTask = vCenterInventoryLookup.LookupAsync(hostname, settings.VCenter, cancellationToken);
		var nutanixTask = nutanixInventoryLookup.LookupAsync(hostname, settings.Nutanix, cancellationToken);
		await Task.WhenAll(glpiTask, mecmTask, activeDirectoryTask, dnsTask, vCenterTask, nutanixTask);

		var result = new ServerInventoryLookupResult(
			hostname,
			DateTimeOffset.UtcNow,
			await glpiTask,
			await mecmTask,
			await activeDirectoryTask,
			await dnsTask,
			await vCenterTask,
			await nutanixTask);
		var persistence = await inventoryLookupHistory.RecordAsync(result, cancellationToken);
		return result with { Persistence = persistence };
	}

	private async Task<InventorySourceResult> LookupGlpiAsync(
		string hostname,
		GlpiRuntimeSettings glpi,
		CancellationToken cancellationToken)
	{
		if (!TryCreateHttpsUri(glpi.BaseUrl, out var baseUri))
		{
			return Unconfigured("GLPI", "L’URL GLPI n’est pas configurée ou n’utilise pas HTTPS.");
		}

		if (string.IsNullOrWhiteSpace(glpi.ClientId)
			|| string.IsNullOrWhiteSpace(glpi.ClientSecret)
			|| string.IsNullOrWhiteSpace(glpi.Username)
			|| string.IsNullOrWhiteSpace(glpi.Password))
		{
			return Unconfigured("GLPI", "Les identifiants OAuth2 GLPI ne sont pas configurés sur l’hôte.");
		}

		try
		{
			var client = httpClientFactory.CreateClient("GLPI");
			using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "api.php/token"))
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
				return Failed("GLPI", DescribeHttpFailure(tokenResponse.StatusCode));
			}

			var token = await tokenResponse.Content.ReadFromJsonAsync<GlpiTokenResponse>(cancellationToken);
			if (string.IsNullOrWhiteSpace(token?.AccessToken))
			{
				return Failed("GLPI", "La réponse OAuth2 ne contient pas de jeton valide.");
			}

			var filter = Uri.EscapeDataString($"name=={hostname}");
			var computerUri = new Uri(baseUri, $"api.php/v2/Computer?filter={filter}&limit=5");
			using var inventoryRequest = new HttpRequestMessage(HttpMethod.Get, computerUri);
			inventoryRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
			using var response = await client.SendAsync(inventoryRequest, cancellationToken);
			if (!response.IsSuccessStatusCode)
			{
				return Failed("GLPI", DescribeHttpFailure(response.StatusCode));
			}

			using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
			var matches = GetItems(document.RootElement)
				.Where(item => string.Equals(GetString(item, "name"), hostname, StringComparison.OrdinalIgnoreCase))
				.Take(2)
				.ToArray();

			if (matches.Length == 0)
			{
				return FoundNone("GLPI", "Aucun ordinateur correspondant exactement à ce hostname n’a été trouvé.");
			}

			if (matches.Length > 1)
			{
				return Failed("GLPI", "Plusieurs ordinateurs correspondent à ce hostname. Corrigez les doublons dans GLPI avant de continuer.");
			}

			return Found("GLPI", MapFields(matches[0], GlpiFieldNames));
		}
		catch (HttpRequestException)
		{
			return Failed("GLPI", "GLPI est injoignable ou son certificat HTTPS n’est pas approuvé.");
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return Failed("GLPI", "Le délai de réponse de GLPI est dépassé.");
		}
		catch (JsonException)
		{
			return Failed("GLPI", "GLPI a renvoyé une réponse JSON invalide.");
		}
	}

	private async Task<InventorySourceResult> LookupMecmAsync(
		string hostname,
		MecmRuntimeSettings mecm,
		CancellationToken cancellationToken)
	{
		if (!TryCreateHttpsUri(mecm.AdminServiceUrl, out var baseUri))
		{
			return Unconfigured("MECM", "L’URL AdminService MECM n’est pas configurée ou n’utilise pas HTTPS.");
		}

		try
		{
			var filter = Uri.EscapeDataString($"Name eq '{hostname}'");
			var resourceUri = new Uri(baseUri, $"wmi/SMS_R_System?$filter={filter}&$top=5");
			using var client = MecmAdminServiceHttpClient.Create(mecm);
			using var request = new HttpRequestMessage(HttpMethod.Get, resourceUri);
			using var response = await client.SendAsync(request, cancellationToken);
			if (!response.IsSuccessStatusCode)
			{
				return Failed("MECM", DescribeHttpFailure(response.StatusCode));
			}

			using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
			var matches = GetItems(document.RootElement)
				.Where(item => string.Equals(GetString(item, "Name"), hostname, StringComparison.OrdinalIgnoreCase))
				.Take(2)
				.ToArray();

			if (matches.Length == 0)
			{
				return FoundNone("MECM", "Aucun équipement correspondant exactement à ce hostname n’a été trouvé.");
			}

			if (matches.Length > 1)
			{
				return Failed("MECM", "Plusieurs équipements correspondent à ce hostname. Corrigez les doublons dans MECM avant de continuer.");
			}

			return Found("MECM", MapFields(matches[0], MecmFieldNames));
		}
		catch (HttpRequestException)
		{
			return Failed("MECM", "AdminService est injoignable ou son certificat HTTPS n’est pas approuvé.");
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return Failed("MECM", "Le délai de réponse de MECM est dépassé.");
		}
		catch (JsonException)
		{
			return Failed("MECM", "AdminService a renvoyé une réponse JSON invalide.");
		}
	}

	private static bool TryCreateHttpsUri(string configuredUrl, out Uri baseUri)
	{
		baseUri = new Uri("https://localhost/");
		if (!Uri.TryCreate(configuredUrl, UriKind.Absolute, out var parsed)
			|| parsed.Scheme != Uri.UriSchemeHttps
			|| !string.IsNullOrEmpty(parsed.UserInfo)
			|| !string.IsNullOrEmpty(parsed.Query)
			|| !string.IsNullOrEmpty(parsed.Fragment))
		{
			return false;
		}

		baseUri = new Uri(parsed.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
		return true;
	}

	private static IEnumerable<JsonElement> GetItems(JsonElement root)
	{
		if (root.ValueKind == JsonValueKind.Array)
		{
			return root.EnumerateArray().ToArray();
		}

		if (root.ValueKind == JsonValueKind.Object)
		{
			foreach (var propertyName in new[] { "value", "data", "items" })
			{
				if (root.TryGetProperty(propertyName, out var collection) && collection.ValueKind == JsonValueKind.Array)
				{
					return collection.EnumerateArray().ToArray();
				}
			}

			return [root];
		}

		return [];
	}

	private static string? GetString(JsonElement item, string propertyName)
	{
		if (item.ValueKind != JsonValueKind.Object)
		{
			return null;
		}

		foreach (var property in item.EnumerateObject())
		{
			if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
			{
				return ScalarValue(property.Value);
			}
		}

		return null;
	}

	private static IReadOnlyList<InventoryField> MapFields(
		JsonElement item,
		IReadOnlyDictionary<string, string> displayNames)
	{
		var fields = new List<InventoryField>();
		if (item.ValueKind != JsonValueKind.Object)
		{
			return fields;
		}

		foreach (var property in item.EnumerateObject())
		{
			if (displayNames.TryGetValue(property.Name, out var displayName)
				&& ScalarValue(property.Value) is { Length: > 0 } value)
			{
				fields.Add(new InventoryField(displayName, value));
			}
		}

		return fields;
	}

	private static string? ScalarValue(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.String => value.GetString(),
		JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.ToString(),
		JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(ScalarValue).Where(item => !string.IsNullOrWhiteSpace(item))),
		_ => null
	};

	private static InventorySourceResult Unconfigured(string source, string message) =>
		new(source, false, false, false, message, []);

	private static InventorySourceResult Failed(string source, string message) =>
		new(source, true, false, false, message, []);

	private static InventorySourceResult FoundNone(string source, string message) =>
		new(source, true, true, false, message, []);

	private static InventorySourceResult Found(string source, IReadOnlyList<InventoryField> fields) =>
		new(source, true, true, true, fields.Count == 0 ? "Équipement trouvé, mais aucune propriété exploitable n’a été renvoyée." : "Équipement trouvé.", fields);

	private static string DescribeHttpFailure(HttpStatusCode statusCode) => statusCode switch
	{
		HttpStatusCode.Unauthorized => "L’authentification a été refusée (HTTP 401).",
		HttpStatusCode.Forbidden => "Le compte applicatif n’a pas les droits de lecture requis (HTTP 403).",
		_ => $"La source a répondu avec le code HTTP {(int)statusCode}."
	};

	private sealed class GlpiTokenResponse
	{
		[JsonPropertyName("access_token")]
		public string? AccessToken { get; init; }
	}
}
