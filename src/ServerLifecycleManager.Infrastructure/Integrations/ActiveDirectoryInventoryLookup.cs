using System.DirectoryServices.Protocols;
using System.Net;
using System.Text;
using ServerLifecycleManager.Application.Integrations;

namespace ServerLifecycleManager.Infrastructure.Integrations;

public sealed class ActiveDirectoryInventoryLookup(IIntegrationConnectorSettingsManager settingsManager) : ServerLifecycleManager.Application.Workflows.IDirectoryPrincipalChecker
{
	public async Task<ServerLifecycleManager.Application.Workflows.DirectoryPrincipalCheckResult> CheckAsync(
		string principalType,
		string principalName,
		System.Security.Claims.ClaimsPrincipal user,
		CancellationToken cancellationToken = default)
	{
		var types = ServerLifecycleManager.Application.Workflows.DirectoryPrincipalTypes.All;
		if (user.Identity?.IsAuthenticated != true || !user.IsInRole(ServerLifecycleManager.Application.Workflows.WorkflowRoles.Admin))
		{
			return new(false, null, "La vérification est réservée aux administrateurs.");
		}

		var name = principalName?.Trim() ?? string.Empty;
		var slash = name.IndexOf('\\');
		if (!types.Contains(principalType) || name.Length > 256 || slash <= 0 || slash == name.Length - 1
			|| name.LastIndexOf('\\') != slash || name.Any(char.IsControl))
		{
			return new(false, null, "Renseignez le compte ou groupe au format DOMAINE\\nom avant la vérification.");
		}

		var settings = (await settingsManager.GetRuntimeSettingsAsync(cancellationToken)).ActiveDirectory;
		if (string.IsNullOrWhiteSpace(settings.LdapServer) || string.IsNullOrWhiteSpace(settings.SearchBaseDn))
		{
			return new(false, null, "Configurez d’abord le serveur LDAP(S) et la base de recherche dans Administration > Connecteurs > Active Directory.");
		}

		if (!string.IsNullOrWhiteSpace(settings.Username) && string.IsNullOrWhiteSpace(settings.Password))
		{
			return new(false, null, "Le compte LDAP est renseigné, mais son mot de passe n’est pas configuré.");
		}

		if (!TryParseLdapServer(settings.LdapServer, out var host, out var port, out var useTls))
		{
			return new(false, null, "Le serveur doit être une URL LDAP ou LDAPS valide.");
		}

		var isGroup = principalType == ServerLifecycleManager.Application.Workflows.DirectoryPrincipalTypes.Group;
		var samName = name[(slash + 1)..];
		try
		{
			return await Task.Run(() =>
			{
				cancellationToken.ThrowIfCancellationRequested();
				using var connection = CreateConnection(host, port, useTls, settings.Username, settings.Password);
				connection.Bind();
				// La recherche part de la racine du domaine, car le compte ou groupe peut être hors de l’unité des serveurs.
				var root = GetDomainRoot(settings.SearchBaseDn);
				var escaped = EscapeLdapFilter(samName);
				var filter = isGroup
					? $"(&(objectClass=group)(sAMAccountName={escaped}))"
					: $"(&(objectCategory=person)(objectClass=user)(sAMAccountName={escaped}))";
				var request = new SearchRequest(root, filter, SearchScope.Subtree, "sAMAccountName", "distinguishedName")
				{
					SizeLimit = 3,
					TimeLimit = TimeSpan.FromSeconds(10)
				};
				var response = (SearchResponse)connection.SendRequest(request);
				cancellationToken.ThrowIfCancellationRequested();
				var matches = response.Entries.Cast<SearchResultEntry>()
					.Where(entry => string.Equals(GetAttribute(entry, "sAMAccountName"), samName, StringComparison.OrdinalIgnoreCase))
					.ToArray();
				var label = isGroup ? "groupe" : "compte";
				return matches.Length switch
				{
					0 => new ServerLifecycleManager.Application.Workflows.DirectoryPrincipalCheckResult(true, false, $"Aucun {label} « {samName} » n’a été trouvé dans Active Directory."),
					1 => new(true, true, $"Le {label} « {samName} » existe dans Active Directory ({GetAttribute(matches[0], "distinguishedName")}). Le préfixe de domaine n’est pas vérifié."),
					_ => new(true, true, $"Plusieurs objets portent le nom « {samName} » ; vérifiez les doublons AD.")
				};
			}, cancellationToken);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (LdapException)
		{
			return new(false, null, "Connexion LDAP(S) ou authentification refusée. Vérifiez la configuration du connecteur Active Directory.");
		}
		catch (DirectoryOperationException)
		{
			return new(false, null, "Active Directory a refusé la recherche. Vérifiez les droits de lecture et la base de recherche.");
		}
		catch (ArgumentException)
		{
			return new(false, null, "La base de recherche LDAP n’est pas un DN valide.");
		}
	}

	private static string GetDomainRoot(string searchBaseDn)
	{
		var parts = searchBaseDn.Split(',').Select(part => part.Trim())
			.Where(part => part.StartsWith("DC=", StringComparison.OrdinalIgnoreCase)).ToArray();
		return parts.Length > 0 ? string.Join(',', parts) : searchBaseDn;
	}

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

	public async Task<InventorySourceResult> LookupAsync(string hostname, CancellationToken cancellationToken = default)
	{
		var settings = (await settingsManager.GetRuntimeSettingsAsync(cancellationToken)).ActiveDirectory;
		if (string.IsNullOrWhiteSpace(settings.LdapServer) || string.IsNullOrWhiteSpace(settings.SearchBaseDn))
		{
			return new InventorySourceResult("Active Directory", false, false, false,
				"Configurez le serveur LDAP(S) et la base de recherche dans Administration > Connecteurs > Active Directory.", []);
		}

		if (!string.IsNullOrWhiteSpace(settings.Username) && string.IsNullOrWhiteSpace(settings.Password))
		{
			return new InventorySourceResult("Active Directory", false, false, false,
				"Le compte LDAP est renseigné, mais son mot de passe n’est pas configuré.", []);
		}

		if (!TryParseLdapServer(settings.LdapServer, out var host, out var port, out var useTls))
		{
			return new InventorySourceResult("Active Directory", false, false, false,
				"Le serveur doit être une URL LDAP ou LDAPS valide.", []);
		}

		return await Task.Run(() => Search(host, port, useTls, settings.Username, settings.Password, settings.SearchBaseDn, hostname, cancellationToken), cancellationToken);
	}

	public async Task<IntegrationConnectionStatus> TestConnectionAsync(
		ActiveDirectoryRuntimeSettings settings,
		CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(settings.LdapServer) || string.IsNullOrWhiteSpace(settings.SearchBaseDn))
		{
			return new IntegrationConnectionStatus("Active Directory", false,
				"Renseignez le serveur LDAP(S) et la base de recherche avant le test.", DateTimeOffset.UtcNow);
		}

		if (!string.IsNullOrWhiteSpace(settings.Username) && string.IsNullOrWhiteSpace(settings.Password))
		{
			return new IntegrationConnectionStatus("Active Directory", false,
				"Le compte LDAP est renseigné, mais son mot de passe n’est pas configuré.", DateTimeOffset.UtcNow);
		}

		if (!TryParseLdapServer(settings.LdapServer, out var host, out var port, out var useTls))
		{
			return new IntegrationConnectionStatus("Active Directory", false,
				"Le serveur doit être une URL LDAP ou LDAPS valide, par exemple ldap://ad.exemple.intra:389 ou ldaps://ad.exemple.intra:636.", DateTimeOffset.UtcNow);
		}

		try
		{
			await Task.Run(() =>
			{
				cancellationToken.ThrowIfCancellationRequested();
				using var connection = CreateConnection(host, port, useTls, settings.Username, settings.Password);
				connection.Bind();
				var request = new SearchRequest(settings.SearchBaseDn, "(objectClass=*)", SearchScope.Base, "distinguishedName")
				{
					SizeLimit = 1,
					TimeLimit = TimeSpan.FromSeconds(10)
				};
				_ = connection.SendRequest(request);
				cancellationToken.ThrowIfCancellationRequested();
			}, cancellationToken);
			return new IntegrationConnectionStatus("Active Directory", true,
				useTls
					? string.IsNullOrWhiteSpace(settings.Username)
						? "Connexion LDAPS et accès en lecture vérifiés avec l’identité Windows du processus."
						: "Connexion LDAPS et authentification du compte LDAP vérifiées."
					: "Connexion LDAP sans chiffrement et accès en lecture vérifiés. Les identifiants et les échanges ne sont pas protégés par TLS.",
				DateTimeOffset.UtcNow);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (LdapException)
		{
			return new IntegrationConnectionStatus("Active Directory", false,
				"Connexion LDAP(S) ou authentification refusée. Vérifiez le serveur, le protocole, les identifiants et la base LDAP.", DateTimeOffset.UtcNow);
		}
		catch (DirectoryOperationException)
		{
			return new IntegrationConnectionStatus("Active Directory", false,
				"La base de recherche LDAP est inaccessible ou l’identité Windows ne dispose pas des droits de lecture.", DateTimeOffset.UtcNow);
		}
		catch (ArgumentException)
		{
			return new IntegrationConnectionStatus("Active Directory", false,
				"La base de recherche LDAP n’est pas un DN valide. Exemple : OU=Serveurs,DC=exemple,DC=intra.", DateTimeOffset.UtcNow);
		}
		catch (OperationCanceledException)
		{
			return new IntegrationConnectionStatus("Active Directory", false,
				"Le délai de connexion LDAP(S) est dépassé.", DateTimeOffset.UtcNow);
		}
	}

	private InventorySourceResult Search(
		string host,
		int port,
		bool useTls,
		string username,
		string password,
		string searchBaseDn,
		string hostname,
		CancellationToken cancellationToken)
	{
		try
		{
			cancellationToken.ThrowIfCancellationRequested();
			using var connection = CreateConnection(host, port, useTls, username, password);
			connection.Bind();
			cancellationToken.ThrowIfCancellationRequested();

			var shortName = hostname.Split('.', 2)[0];
			var escapedName = EscapeLdapFilter(shortName);
			var escapedFqdn = EscapeLdapFilter(hostname.TrimEnd('.'));
			var filter = $"(&(objectCategory=computer)(|(sAMAccountName={escapedName}$)(dNSHostName={escapedFqdn})))";
			var request = new SearchRequest(
				searchBaseDn,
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
				fields.Count == 0
					? "Compte ordinateur trouvé, mais aucune propriété exploitable n’a été renvoyée."
					: useTls
						? string.IsNullOrWhiteSpace(username) ? "Compte ordinateur trouvé via LDAPS avec l’identité Windows du processus." : "Compte ordinateur trouvé via LDAPS avec le compte configuré."
						: "Compte ordinateur trouvé via LDAP sans chiffrement. Les échanges ne sont pas protégés par TLS.",
				fields);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (LdapException)
		{
			return new InventorySourceResult("Active Directory", true, false, false,
				"La recherche AD a échoué. Vérifiez le serveur, le protocole, le certificat si TLS est utilisé, les identifiants et la base de recherche.", []);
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
				.Select(value => FormatAdValue(attributeName, value))
				.ToArray();
			if (values is { Length: > 0 })
			{
				fields.Add(new InventoryField(displayName, string.Join(", ", values)));
			}
		}

		return fields;
	}

	private static string FormatAdValue(string attributeName, string value)
	{
		// Format timestamps based on attribute names
		return attributeName switch
		{
			// GeneralizedTime format: yyyyMMddhhmmss.0Z (e.g., 20170829201555.0Z)
			"whenCreated" or "whenChanged" => FormatGeneralizedTime(value),

			// Windows FILETIME format: 100-nanosecond intervals since 1601-01-01
			"lastLogonTimestamp" or "pwdLastSet" => FormatFiletime(value),

			_ => value
		};
	}

	private static string FormatGeneralizedTime(string value)
	{
		if (string.IsNullOrEmpty(value) || value.Length < 14)
		{
			return value;
		}

		try
		{
			// Parse format: yyyyMMddhhmmss.0Z
			var year = int.Parse(value.Substring(0, 4));
			var month = int.Parse(value.Substring(4, 2));
			var day = int.Parse(value.Substring(6, 2));
			var hour = int.Parse(value.Substring(8, 2));
			var minute = int.Parse(value.Substring(10, 2));
			var second = int.Parse(value.Substring(12, 2));

			var date = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc);
			return date.ToString("dd/MM/yyyy HH:mm:ss");
		}
		catch
		{
			return value;
		}
	}

	private static string FormatFiletime(string value)
	{
		if (string.IsNullOrEmpty(value) || !long.TryParse(value, out var filetime))
		{
			return value;
		}

		try
		{
			// FILETIME is 100-nanosecond intervals since 1601-01-01
			// A value of 0 means the attribute was never set
			if (filetime == 0)
			{
				return "Jamais";
			}

			var date = DateTime.FromFileTimeUtc(filetime);
			return date.ToString("dd/MM/yyyy HH:mm:ss");
		}
		catch
		{
			return value;
		}
	}

	private static string? GetAttribute(SearchResultEntry entry, string name) =>
		entry.Attributes[name]?.GetValues(typeof(string)).Cast<string>().FirstOrDefault();

	private static LdapConnection CreateConnection(string host, int port, bool useTls, string username, string password)
	{
		var identifier = new LdapDirectoryIdentifier(host, port, fullyQualifiedDnsHostName: true, connectionless: false);
		var useSimpleBind = !string.IsNullOrWhiteSpace(username);
		var connection = new LdapConnection(identifier)
		{
			AuthType = useSimpleBind ? AuthType.Basic : AuthType.Negotiate,
			Timeout = TimeSpan.FromSeconds(12)
		};
		if (useSimpleBind)
		{
			var normalizedUsername = NormalizeUsername(username);
			connection.Credential = new NetworkCredential(normalizedUsername, password);
		}
		connection.SessionOptions.ProtocolVersion = 3;
		connection.SessionOptions.SecureSocketLayer = useTls;
		connection.SessionOptions.ReferralChasing = ReferralChasingOptions.None;
		return connection;
	}

	private static string NormalizeUsername(string username)
	{
		if (string.IsNullOrWhiteSpace(username))
		{
			return username;
		}

		// Convert NetBIOS format (DOMAIN\username) to UPN format (username@domain.local)
		if (username.Contains('\\'))
		{
			var parts = username.Split('\\');
			if (parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[0]) && !string.IsNullOrWhiteSpace(parts[1]))
			{
				var domain = parts[0].ToLowerInvariant();
				var user = parts[1];
				return $"{user}@{domain}.local";
			}
		}

		// If already in UPN format or DN format, return as-is
		return username;
	}

	private static bool TryParseLdapServer(string configured, out string host, out int port, out bool useTls)
	{
		host = string.Empty;
		port = 389;
		useTls = false;
		if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri)
			|| (!string.Equals(uri.Scheme, "ldap", StringComparison.OrdinalIgnoreCase)
				&& !string.Equals(uri.Scheme, "ldaps", StringComparison.OrdinalIgnoreCase))
			|| !string.IsNullOrEmpty(uri.UserInfo)
			|| !string.IsNullOrEmpty(uri.Query)
			|| !string.IsNullOrEmpty(uri.Fragment)
			|| uri.AbsolutePath != "/")
		{
			return false;
		}

		useTls = string.Equals(uri.Scheme, "ldaps", StringComparison.OrdinalIgnoreCase);
		host = uri.Host;
		port = uri.IsDefaultPort ? useTls ? 636 : 389 : uri.Port;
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
