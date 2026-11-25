using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ServerLifecycleManager.Infrastructure.Persistence;

public sealed class ServerLifecycleManagerDbContextFactory : IDesignTimeDbContextFactory<ServerLifecycleManagerDbContext>
{
	public ServerLifecycleManagerDbContext CreateDbContext(string[] args)
	{
		var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__ServerLifecycleManager")
			?? "Server=(localdb)\\MSSQLLocalDB;Database=ServerLifecycleManager;Integrated Security=True;TrustServerCertificate=True";

		connectionString = DatabaseConnectionStringPolicy.EnforceTransportSecurity(connectionString);
		var options = new DbContextOptionsBuilder<ServerLifecycleManagerDbContext>()
			.UseSqlServer(connectionString)
			.Options;
		return new ServerLifecycleManagerDbContext(options);
	}
}
