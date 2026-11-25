using System.DirectoryServices.Protocols;
using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class ActiveDirectoryInventoryLookup(IOptions<IntegrationOptions> options)
{
	private static readonly IReadOnlyDictionary<string, string> FieldNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["dNSHostName"] = "Nom DNS AD",
		["sAMAccountName"] = "Compte ordinateur",
		["operatingSystem"] = "Système d’exploitation",
		["operatingSystemVersion"] = "Version du système",
		["operatingSystemServicePack"] = "Service pack du système",
		["description"] = "Description",
		["location"] = "Emplacement",
		["managedBy"] = "Géré par (DN)",
		["canonicalName"] = "Nom canonique AD",
		["memberOf"] = "Groupes AD",
		["whenCreated"] = "Créé le",
		["whenChanged"] = "Modifié le",
		["lastLogonTimestamp"] = "Dernière ouverture de session",
		["pwdLastSet"] = "Dernière modification du mot de passe du compte",
		["distinguishedName"] = "Chemin LDAP",
		["userAccountControl"] = "Indicateurs du compte",
		["primaryGroupID"] = "Groupe principal AD",
		["servicePrincipalName"] = "SPN"
	};

	private readonly ActiveDirectoryOptions _settings = options.Value.ActiveDirectory;

	public Task<InventorySourceResult> LookupAsync(string hostname, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(_settings.LdapServer) || string.IsNullOrWhiteSpace(_settings.SearchBaseDn))
		{
			return Task.FromResult(new InventorySourceResult("Active Directory", false, false, false,
				"Configurez le serveur LDAPS et la base de recherche LDAP dans la configuration de l’hôte.", []));
		}

		if (!TryParseLdapServer(_settings.LdapServer, out var host, out var port))
		{
			return Task.FromResult(new InventorySourceResult("Active Directory", false, false, false,
				"Le serveur Active Directory doit être une URL LDAPS valide.", []));
		}

		return Task.Run(() => Search(host, port, hostname, cancellationToken), cancellationToken);
	}

	private InventorySourceResult Search(string host, int port, string hostname, CancellationToken cancellationToken)
	{
		try
		{
			cancellationToken.ThrowIfCancellationRequested();
			var identifier = new LdapDirectoryIdentifier(host, port, fullyQualifiedDnsHostName: true, connectionless: false);
			using var connection = new LdapConnection(identifier)
			{
				AuthType = AuthType.Negotiate,
				Timeout = TimeSpan.FromSeconds(12)
			};
			connection.SessionOptions.ProtocolVersion = 3;
			connection.SessionOptions.SecureSocketLayer = true;
			connection.SessionOptions.ReferralChasing = ReferralChasingOptions.None;
			connection.Bind();
			cancellationToken.ThrowIfCancellationRequested();

			var shortName = hostname.Split('.', 2)[0];
			var escapedName = EscapeLdapFilter(shortName);
			var escapedFqdn = EscapeLdapFilter(hostname.TrimEnd('.'));
			var filter = $"(&(objectCategory=computer)(|(sAMAccountName={escapedName}$)(dNSHostName={escapedFqdn})))";
			var request = new SearchRequest(
				_settings.SearchBaseDn,
				filter,
				SearchScope.Subtree,
				FieldNames.Keys.ToArray())
			{
				SizeLimit = 5,
				TimeLimit = TimeSpan.FromSeconds(10)
			};

			var response = (SearchResponse)connection.SendRequest(request);
			cancellationToken.ThrowIfCancellationRequested();
			var matches = response.Entries.Cast<SearchResultEntry>()
				.Where(entry => IsExactHostname(entry, shortName, hostname))
				.Take(2)
				.ToArray();

			if (matches.Length == 0)
			{
				return new InventorySourceResult("Active Directory", true, true, false,
					"Aucun compte ordinateur correspondant exactement à ce hostname n’a été trouvé.", []);
			}

			if (matches.Length > 1)
			{
				return new InventorySourceResult("Active Directory", true, false, false,
					"Plusieurs comptes ordinateur correspondent à ce hostname ; vérifiez les doublons AD.", []);
			}

			var fields = MapFields(matches[0]);
			return new InventorySourceResult("Active Directory", true, true, true,
				fields.Count == 0 ? "Compte ordinateur trouvé, mais aucune propriété exploitable n’a été renvoyée." : "Compte ordinateur trouvé via LDAPS avec l’identité Windows du processus.", fields);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (LdapException)
		{
			return new InventorySourceResult("Active Directory", true, false, false,
				"La recherche AD a échoué. Vérifiez LDAPS, le certificat, les droits de lecture et la base de recherche.", []);
		}
		catch (DirectoryOperationException)
		{
			return new InventorySourceResult("Active Directory", true, false, false,
				"Active Directory a refusé la recherche. Vérifiez le filtre et la base de recherche LDAP.", []);
		}
	}

	private static bool IsExactHostname(SearchResultEntry entry, string shortName, string hostname)
	{
		var accountName = GetAttribute(entry, "sAMAccountName");
		var dnsName = GetAttribute(entry, "dNSHostName");
		return string.Equals(accountName, shortName + "$", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(dnsName?.TrimEnd('.'), hostname.TrimEnd('.'), StringComparison.OrdinalIgnoreCase);
	}

	private static IReadOnlyList<InventoryField> MapFields(SearchResultEntry entry)
	{
		var fields = new List<InventoryField>();
		foreach (var (attributeName, displayName) in FieldNames)
		{
			var values = entry.Attributes[attributeName]?.GetValues(typeof(string)).Cast<string>()
				.Where(value => !string.IsNullOrWhiteSpace(value))
				.ToArray();
			if (values is { Length: > 0 })
			{
				fields.Add(new InventoryField(displayName, string.Join(", ", values)));
			}
		}

		return fields;
	}

	private static string? GetAttribute(SearchResultEntry entry, string name) =>
		entry.Attributes[name]?.GetValues(typeof(string)).Cast<string>().FirstOrDefault();

	private static bool TryParseLdapServer(string configured, out string host, out int port)
	{
		host = string.Empty;
		port = 636;
		if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri)
			|| !string.Equals(uri.Scheme, "ldaps", StringComparison.OrdinalIgnoreCase)
			|| !string.IsNullOrEmpty(uri.UserInfo)
			|| !string.IsNullOrEmpty(uri.Query)
			|| !string.IsNullOrEmpty(uri.Fragment)
			|| uri.AbsolutePath != "/")
		{
			return false;
		}

		host = uri.Host;
		port = uri.IsDefaultPort ? 636 : uri.Port;
		return true;
	}

	private static string EscapeLdapFilter(string value)
	{
		var builder = new StringBuilder(value.Length);
		foreach (var character in value)
		{
			_ = character switch
			{
				'\0' => builder.Append("\\00"),
				'(' => builder.Append("\\28"),
				')' => builder.Append("\\29"),
				'*' => builder.Append("\\2a"),
				'\\' => builder.Append("\\5c"),
				_ => builder.Append(character)
			};
		}

		return builder.ToString();
	}
}
