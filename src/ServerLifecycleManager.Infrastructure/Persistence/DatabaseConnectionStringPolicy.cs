using Microsoft.Data.SqlClient;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public static class DatabaseConnectionStringPolicy
{
	private const string WidNamedPipe = @"np:\\.\pipe\MICROSOFT##WID\tsql\query";

	public static string EnforceTransportSecurity(string connectionString)
	{
		var builder = new SqlConnectionStringBuilder(connectionString);
		builder.Encrypt = !IsWidNamedPipe(builder.DataSource);
		builder.TrustServerCertificate = false;
		return builder.ConnectionString;
	}

	public static bool IsWidNamedPipe(string dataSource) =>
		string.Equals(dataSource.Trim(), WidNamedPipe, StringComparison.OrdinalIgnoreCase);
}
