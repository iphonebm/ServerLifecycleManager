using Microsoft.Data.SqlClient;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public static class DatabaseConnectionStringPolicy
{
	private const string WidNamedPipe = @"np:\\.\pipe\MICROSOFT##WID\tsql\query";

	public static string EnforceTransportSecurity(string connectionString, bool allowUntrustedCertificate = false)
	{
		var builder = new SqlConnectionStringBuilder(connectionString);
		var isWid = IsWidNamedPipe(builder.DataSource);
		builder.Encrypt = !isWid;
		builder.TrustServerCertificate = !isWid && allowUntrustedCertificate && builder.TrustServerCertificate;
		return builder.ConnectionString;
	}

	public static bool IsWidNamedPipe(string dataSource) =>
		string.Equals(dataSource.Trim(), WidNamedPipe, StringComparison.OrdinalIgnoreCase);
}
