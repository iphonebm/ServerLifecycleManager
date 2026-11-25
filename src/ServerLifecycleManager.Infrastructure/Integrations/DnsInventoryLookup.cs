using System.Net;
using System.Net.Sockets;
using DnsClient;
using DnsClient.Protocol;
using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class DnsInventoryLookup
{
	private static readonly LookupClient Client = new();

	public async Task<InventorySourceResult> LookupAsync(string hostname, CancellationToken cancellationToken = default)
	{
		try
		{
			var entry = await Dns.GetHostEntryAsync(hostname, cancellationToken);
			var fields = new List<InventoryField>();
			if (!string.IsNullOrWhiteSpace(entry.HostName))
			{
				fields.Add(new InventoryField("Nom canonique", entry.HostName));
			}

			var cnameChain = await GetCnameChainAsync(hostname, cancellationToken);
			if (cnameChain.Count > 0)
			{
				fields.Add(new InventoryField("Chaîne d’alias DNS (CNAME)", string.Join(" ; ", cnameChain)));
			}

			var aliases = entry.Aliases
				.Where(alias => !string.IsNullOrWhiteSpace(alias))
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToArray();
			if (aliases.Length > 0)
			{
				fields.Add(new InventoryField("Alias DNS (CNAME)", string.Join(", ", aliases)));
			}

			var addresses = entry.AddressList
				.Select(address => address.ToString())
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToArray();
			if (addresses.Length > 0)
			{
				fields.Add(new InventoryField("Adresses IP DNS", string.Join(", ", addresses)));
			}

			return new InventorySourceResult("DNS", true, true, true,
				fields.Count == 0 ? "Résolution terminée, aucune donnée DNS exploitable." : "Résolution DNS réussie via le résolveur configuré sur le serveur applicatif.", fields);
		}
		catch (SocketException)
		{
			return new InventorySourceResult("DNS", true, true, false, "Aucun enregistrement DNS résolvable pour ce hostname depuis le serveur applicatif.", []);
		}
		catch (DnsResponseException)
		{
			return new InventorySourceResult("DNS", true, true, false, "Le serveur DNS n’a pas trouvé d’enregistrement pour ce hostname.", []);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return new InventorySourceResult("DNS", true, false, false, "Le délai de résolution DNS est dépassé.", []);
		}
	}

	private static async Task<IReadOnlyList<string>> GetCnameChainAsync(string hostname, CancellationToken cancellationToken)
	{
		var chain = new List<string>();
		var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { hostname.TrimEnd('.') };
		var currentName = hostname.TrimEnd('.');
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(4));

		for (var depth = 0; depth < 8; depth++)
		{
			IDnsQueryResponse response;
			try
			{
				response = await Client.QueryAsync(currentName, QueryType.CNAME, QueryClass.IN, timeout.Token);
			}
			catch (DnsResponseException)
			{
				break;
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				break;
			}

			var targetName = response.Answers.CnameRecords()
				.Select(record => record.CanonicalName.ToString().TrimEnd('.'))
				.FirstOrDefault(name => !string.IsNullOrWhiteSpace(name));
			if (targetName is null || !visited.Add(targetName))
			{
				break;
			}

			chain.Add($"{currentName} → {targetName}");
			currentName = targetName;
		}

		return chain;
	}
}
