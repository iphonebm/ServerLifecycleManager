using System.Net;
using System.Net.Sockets;
using DnsClient;
using DnsClient.Protocol;
using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class DnsInventoryLookup
{
	private static readonly LookupClient Client = new();
	private static readonly QueryType[] RecordTypes =
	[
		QueryType.A,
		QueryType.AAAA,
		QueryType.CNAME,
		QueryType.MX,
		QueryType.TXT,
		QueryType.SRV,
		QueryType.NS,
		QueryType.SOA,
		QueryType.CAA,
		QueryType.SSHFP,
		QueryType.TLSA,
		QueryType.NAPTR
	];

	public async Task<InventorySourceResult> LookupAsync(string hostname, CancellationToken cancellationToken = default)
	{
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(8));

		try
		{
			var namesToQuery = new Queue<string>();
			var discoveredNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var cnameChain = new List<string>();
			var records = new List<DnsResourceRecord>();
			var hostnameToQuery = hostname.TrimEnd('.');
			discoveredNames.Add(hostnameToQuery);
			namesToQuery.Enqueue(hostnameToQuery);

			for (var depth = 0; depth < 8 && namesToQuery.Count > 0; depth++)
			{
				var currentNames = new List<string>();
				while (namesToQuery.TryDequeue(out var name))
				{
					currentNames.Add(name);
				}

				var lookups = await Task.WhenAll(currentNames.Select(async name =>
					(name, Responses: await Task.WhenAll(RecordTypes.Select(type => QueryAsync(Client, name, type, timeout.Token))))));

				foreach (var lookup in lookups)
				{
					var answers = lookup.Responses.SelectMany(response => response?.Answers ?? Enumerable.Empty<DnsResourceRecord>()).ToArray();
					records.AddRange(answers);
					foreach (var target in lookup.Responses
						.Where(response => response is not null)
						.SelectMany(response => response!.Answers.CnameRecords())
						.Select(record => record.CanonicalName.ToString().TrimEnd('.'))
						.Where(target => !string.IsNullOrWhiteSpace(target)))
					{
						if (discoveredNames.Add(target))
						{
							cnameChain.Add($"{lookup.name} → {target}");
							namesToQuery.Enqueue(target);
						}
					}
				}
			}

			var addresses = records
				.SelectMany(record => record switch
				{
					ARecord ipv4 => [ipv4.Address],
					AaaaRecord ipv6 => [ipv6.Address],
					_ => Array.Empty<IPAddress>()
				})
				.ToHashSet();
			var reverseLookups = await Task.WhenAll(addresses.Select(async address =>
				(Address: address, Response: await QueryAsync(Client, CreateReverseLookupName(address), QueryType.PTR, timeout.Token))));
			var ptrRecords = reverseLookups
				.Where(lookup => lookup.Response is not null)
				.SelectMany(lookup => lookup.Response!.Answers)
				.ToArray();
			records.AddRange(ptrRecords);

			var fields = new List<InventoryField>();
			if (cnameChain.Count > 0)
			{
				fields.Add(new InventoryField("Chaîne d’alias DNS (CNAME)", string.Join(" ; ", cnameChain.Distinct(StringComparer.OrdinalIgnoreCase))));
			}

			if (addresses.Count > 0)
			{
				fields.Add(new InventoryField("Adresses IP DNS", string.Join(", ", addresses.Select(address => address.ToString()))));
			}

			foreach (var lookup in reverseLookups)
			{
				var ptrNames = lookup.Response?.Answers.PtrRecords()
					.Select(record => record.PtrDomainName.ToString().TrimEnd('.'))
					.Where(name => !string.IsNullOrWhiteSpace(name))
					.Distinct(StringComparer.OrdinalIgnoreCase)
					.ToArray() ?? [];
				if (ptrNames.Length > 0)
				{
					fields.Add(new InventoryField($"Nom(s) DNS inverse(s) de {lookup.Address}", string.Join(", ", ptrNames)));
				}
			}

			foreach (var group in records
				.GroupBy(record => record.RecordType)
				.OrderBy(group => group.Key.ToString(), StringComparer.Ordinal))
			{
				var values = group.Select(record => record.ToString())
					.Distinct(StringComparer.OrdinalIgnoreCase)
					.OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
					.ToArray();
				if (values.Length > 0)
				{
					fields.Add(new InventoryField($"Enregistrements DNS {group.Key}", string.Join("\n", values)));
				}
			}

			return new InventorySourceResult("DNS", true, true, records.Count > 0,
				records.Count == 0
					? "Aucun enregistrement DNS trouvé pour ce hostname sur le résolveur configuré."
					: "Enregistrements DNS du hostname, des cibles CNAME et des adresses IP (PTR) collectés.",
				fields);
		}
		catch (DnsResponseException)
		{
			return new InventorySourceResult("DNS", true, false, false, "Le résolveur DNS n’a pas pu répondre à la recherche des enregistrements.", []);
		}
		catch (SocketException)
		{
			return new InventorySourceResult("DNS", true, false, false, "Le résolveur DNS est injoignable depuis le serveur applicatif.", []);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return new InventorySourceResult("DNS", true, false, false, "Le délai de consultation des enregistrements DNS est dépassé.", []);
		}
	}

	private static async Task<IDnsQueryResponse?> QueryAsync(LookupClient client, string name, QueryType type, CancellationToken cancellationToken)
	{
		try
		{
			return await client.QueryAsync(name, type, QueryClass.IN, cancellationToken);
		}
		catch (DnsResponseException)
		{
			return null;
		}
	}

	private static string CreateReverseLookupName(IPAddress address)
	{
		var bytes = address.GetAddressBytes();
		if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
		{
			return string.Join('.', bytes.Reverse()) + ".in-addr.arpa";
		}

		var nibbles = bytes.Reverse()
			.SelectMany(value => new[] { value & 0x0F, value >> 4 })
			.Select(value => value.ToString("x"));
		return string.Join('.', nibbles) + ".ip6.arpa";
	}
}
