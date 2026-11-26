using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class NutanixInventoryLookup(IHttpClientFactory httpClientFactory)
{
	private static readonly JsonSerializerOptions RequestJsonOptions = new(JsonSerializerDefaults.Web);

	private static readonly IReadOnlyDictionary<string, string> FieldNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["uuid"] = "UUID VM Nutanix",
		["name"] = "Nom de la machine virtuelle",
		["power_state"] = "État d’alimentation",
		["num_vcpus"] = "Nombre de processeurs virtuels",
		["num_threads_per_core"] = "Threads par cœur",
		["memory_size_mib"] = "Mémoire (MiB)",
		["disk_list"] = "Disques virtuels",
		["hypervisor_type"] = "Hyperviseur",
		["cluster_name"] = "Cluster",
		["host_name"] = "Hôte",
		["guest_os"] = "Système d’exploitation invité"
	};

	public async Task<InventorySourceResult> LookupAsync(
		string hostname,
		NutanixRuntimeSettings settings,
		CancellationToken cancellationToken = default)
	{
		if (!TryGetApiUri(settings, out var apiUri, out var configurationMessage))
		{
			return new InventorySourceResult("Nutanix", false, false, false, configurationMessage, []);
		}

		try
		{
			using var response = await SendListRequestAsync(apiUri, settings, hostname, 100, cancellationToken);
			if (!response.IsSuccessStatusCode)
			{
				return new InventorySourceResult("Nutanix", true, false, false, DescribeHttpFailure(response.StatusCode), []);
			}

			using var document = await JsonDocument.ParseAsync(
				await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
			var entities = GetEntities(document.RootElement);
			var matches = entities
				.Where(entity => string.Equals(GetVmName(entity), hostname, StringComparison.OrdinalIgnoreCase))
				.Take(2)
				.ToArray();
			if (matches.Length == 0)
			{
				return new InventorySourceResult("Nutanix", true, true, false,
					"Aucune machine virtuelle correspondant exactement à ce hostname n’a été trouvée.", []);
			}

			if (matches.Length > 1)
			{
				return new InventorySourceResult("Nutanix", true, false, false,
					"Plusieurs machines virtuelles portent ce nom dans Nutanix ; vérifiez les doublons.", []);
			}

			var fields = MapFields(matches[0]);
			return new InventorySourceResult("Nutanix", true, true, true,
				fields.Count == 0 ? "Machine virtuelle trouvée, mais aucune propriété exploitable n’a été renvoyée." : "Machine virtuelle trouvée via Prism Central en lecture seule.", fields);
		}
		catch (HttpRequestException)
		{
			return new InventorySourceResult("Nutanix", true, false, false,
				"Prism Central est injoignable ou son certificat HTTPS n’est pas approuvé.", []);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return new InventorySourceResult("Nutanix", true, false, false, "Le délai de réponse de Nutanix est dépassé.", []);
		}
		catch (JsonException)
		{
			return new InventorySourceResult("Nutanix", true, false, false, "Prism Central a renvoyé un inventaire JSON invalide.", []);
		}
	}

	public async Task<IntegrationConnectionStatus> TestConnectionAsync(
		NutanixRuntimeSettings settings,
		CancellationToken cancellationToken = default)
	{
		if (!TryGetApiUri(settings, out var apiUri, out var configurationMessage))
		{
			return new IntegrationConnectionStatus("Nutanix", false, configurationMessage, DateTimeOffset.UtcNow);
		}

		try
		{
			using var response = await SendListRequestAsync(apiUri, settings, filter: null, 1, cancellationToken);
			return response.IsSuccessStatusCode
				? new IntegrationConnectionStatus("Nutanix", true, "Authentification et accès en lecture à l’inventaire des machines virtuelles vérifiés.", DateTimeOffset.UtcNow)
				: new IntegrationConnectionStatus("Nutanix", false, DescribeHttpFailure(response.StatusCode), DateTimeOffset.UtcNow);
		}
		catch (HttpRequestException)
		{
			return new IntegrationConnectionStatus("Nutanix", false, "Connexion à Prism Central impossible. Vérifiez le réseau, les identifiants et le certificat TLS.", DateTimeOffset.UtcNow);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return new IntegrationConnectionStatus("Nutanix", false, "Le délai de connexion à Nutanix est dépassé.", DateTimeOffset.UtcNow);
		}
		catch (JsonException)
		{
			return new IntegrationConnectionStatus("Nutanix", false, "Prism Central a renvoyé une réponse JSON invalide.", DateTimeOffset.UtcNow);
		}
	}

	private static bool TryGetApiUri(NutanixRuntimeSettings settings, out Uri apiUri, out string message)
	{
		apiUri = new Uri("https://localhost/");
		message = "Configurez l’URL HTTPS de Prism Central et un compte de lecture dans l’administration ou la configuration sécurisée de l’hôte.";
		if (string.IsNullOrWhiteSpace(settings.BaseUrl)
			|| string.IsNullOrWhiteSpace(settings.Username)
			|| string.IsNullOrWhiteSpace(settings.Password))
		{
			return false;
		}

		if (!Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out var baseUri)
			|| baseUri.Scheme != Uri.UriSchemeHttps
			|| !string.IsNullOrEmpty(baseUri.UserInfo)
			|| !string.IsNullOrEmpty(baseUri.Query)
			|| !string.IsNullOrEmpty(baseUri.Fragment))
		{
			message = "L’URL Prism Central doit être une URL HTTPS valide sans identifiants intégrés.";
			return false;
		}

		apiUri = new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/api/nutanix/v3/vms/list", UriKind.Absolute);
		message = string.Empty;
		return true;
	}

	private async Task<HttpResponseMessage> SendListRequestAsync(
		Uri apiUri,
		NutanixRuntimeSettings settings,
		string? filter,
		int length,
		CancellationToken cancellationToken)
	{
		var payload = JsonSerializer.Serialize(new NutanixVmListRequest(
			"vm",
			length,
			0,
			filter is null ? null : $"vm_name=={EscapeFilterValue(filter)}"), RequestJsonOptions);
		using var request = new HttpRequestMessage(HttpMethod.Post, apiUri)
		{
			Content = new StringContent(payload, Encoding.UTF8, "application/json")
		};
		var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.Username}:{settings.Password}"));
		request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
		return await httpClientFactory.CreateClient("Nutanix").SendAsync(request, cancellationToken);
	}

	private static IEnumerable<JsonElement> GetEntities(JsonElement root) =>
		root.ValueKind == JsonValueKind.Object
		&& TryGetProperty(root, "entities", out var entities)
		&& entities.ValueKind == JsonValueKind.Array
			? entities.EnumerateArray().ToArray()
			: [];

	private static string? GetVmName(JsonElement entity) =>
		TryGetProperty(entity, "spec", out var spec)
		&& TryGetProperty(spec, "name", out var name)
		&& name.ValueKind == JsonValueKind.String
			? name.GetString()
			: null;

	private static IReadOnlyList<InventoryField> MapFields(JsonElement entity)
	{
		var fields = new List<InventoryField>();
		if (TryGetProperty(entity, "metadata", out var metadata)
			&& TryGetProperty(metadata, "uuid", out var uuid))
		{
			AddField(fields, "uuid", uuid);
		}

		if (TryGetProperty(entity, "spec", out var spec)
			&& TryGetProperty(spec, "name", out var name))
		{
			AddField(fields, "name", name);
		}

		if (TryGetProperty(entity, "status", out var status)
			&& TryGetProperty(status, "resources", out var resources))
		{
			if (!TryGetProperty(resources, "power_state", out var powerState)
				&& TryGetProperty(entity, "spec", out var powerSpec)
				&& TryGetProperty(powerSpec, "resources", out var specResources))
			{
				_ = TryGetProperty(specResources, "power_state", out powerState);
			}

			if (powerState.ValueKind != JsonValueKind.Undefined)
			{
				AddField(fields, "power_state", powerState);
			}

			if (TryGetProperty(resources, "guest_tools", out var guestTools)
				&& TryGetProperty(guestTools, "guest_os", out var guestOs))
			{
				AddField(fields, "guest_os", guestOs);
			}

			if (TryGetProperty(resources, "hypervisor_type", out var hypervisor))
			{
				AddField(fields, "hypervisor_type", hypervisor);
			}

			var config = TryGetProperty(resources, "config", out var statusConfig)
				? statusConfig
				: TryGetProperty(entity, "spec", out var configSpec)
					&& TryGetProperty(configSpec, "resources", out var specConfigResources)
					&& TryGetProperty(specConfigResources, "config", out var specConfig)
						? specConfig
						: resources;
			foreach (var propertyName in new[] { "num_vcpus", "num_threads_per_core", "memory_size_mib" })
			{
				if (TryGetProperty(config, propertyName, out var value))
				{
					AddField(fields, propertyName, value);
				}
			}

			if (TryGetProperty(config, "disk_list", out var diskList))
			{
				AddDiskSummary(fields, diskList);
			}

			if (TryGetProperty(resources, "cluster_reference", out var cluster)
				&& TryGetProperty(cluster, "name", out var clusterName))
			{
				AddField(fields, "cluster_name", clusterName);
			}

			if (TryGetProperty(resources, "host_reference", out var host)
				&& TryGetProperty(host, "name", out var hostName))
			{
				AddField(fields, "host_name", hostName);
			}
		}

		return fields;
	}

	private static void AddDiskSummary(ICollection<InventoryField> fields, JsonElement diskList)
	{
		if (diskList.ValueKind != JsonValueKind.Array)
		{
			AddField(fields, "disk_list", diskList);
			return;
		}

		var disks = diskList.EnumerateArray().ToArray();
		if (disks.Length == 0)
		{
			return;
		}

		var sizes = disks
			.Select(disk => TryGetProperty(disk, "disk_size_mib", out var size) ? ScalarValue(size) : null)
			.Where(size => long.TryParse(size, out _))
			.Select(size => long.Parse(size!, System.Globalization.CultureInfo.InvariantCulture))
			.ToArray();
		var value = sizes.Length == disks.Length
			? $"{disks.Length} disque(s), {sizes.Sum()} MiB au total"
			: $"{disks.Length} disque(s)";
		fields.Add(new InventoryField(FieldNames["disk_list"], value));
	}

	private static void AddField(ICollection<InventoryField> fields, string propertyName, JsonElement value)
	{
		if (FieldNames.TryGetValue(propertyName, out var displayName)
			&& ScalarValue(value) is { Length: > 0 } displayValue)
		{
			fields.Add(new InventoryField(displayName, displayValue));
		}
	}

	private static string? ScalarValue(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.String => value.GetString(),
		JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.ToString(),
		JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(ScalarValue).Where(item => !string.IsNullOrWhiteSpace(item))),
		JsonValueKind.Object when TryGetProperty(value, "data", out var data) => ScalarValue(data),
		_ => null
	};

	private static bool TryGetProperty(JsonElement element, string propertyName, out JsonElement value)
	{
		if (element.ValueKind == JsonValueKind.Object)
		{
			foreach (var property in element.EnumerateObject())
			{
				if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
				{
					value = property.Value;
					return true;
				}
			}
		}

		value = default;
		return false;
	}

	private static string EscapeFilterValue(string value) =>
		value.Replace("\\", "\\\\", StringComparison.Ordinal)
			.Replace("'", "\\'", StringComparison.Ordinal)
			.Replace("=", "\\=", StringComparison.Ordinal);

	private static string DescribeHttpFailure(HttpStatusCode statusCode) => statusCode switch
	{
		HttpStatusCode.Unauthorized => "Prism Central a refusé l’authentification (HTTP 401).",
		HttpStatusCode.Forbidden => "Le compte Nutanix n’a pas les droits de lecture sur les machines virtuelles (HTTP 403).",
		_ => $"Prism Central a répondu avec le code HTTP {(int)statusCode}."
	};

	private sealed record NutanixVmListRequest(string Kind, int Length, int Offset, string? Filter);
}
