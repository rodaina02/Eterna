using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Eterna.Infrastructure.Persistence;

public sealed class DataProtectionKeyContextFactory : IDesignTimeDbContextFactory<DataProtectionKeyContext>
{
    public DataProtectionKeyContext CreateDbContext(string[] args)
    {
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development";
        var webPath = ResolveWebPath();
        var configuration = EternaDbContextFactory.BuildConfiguration(environment, webPath);

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");
        }

        var optionsBuilder = new DbContextOptionsBuilder<DataProtectionKeyContext>();
        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable(
                DataProtectionKeyContext.MigrationsHistoryTableName,
                DataProtectionKeyContext.SchemaName));

        return new DataProtectionKeyContext(optionsBuilder.Options);
    }

    private static string ResolveWebPath()
    {
        var current = Directory.GetCurrentDirectory();
        var webPath = Path.GetFullPath(Path.Combine(current, "..", "Eterna.Web"));

        if (Directory.Exists(webPath) && File.Exists(Path.Combine(webPath, "appsettings.json")))
        {
            return webPath;
        }

        var fromRoot = Path.GetFullPath(Path.Combine(current, "src", "Eterna.Web"));
        if (Directory.Exists(fromRoot) && File.Exists(Path.Combine(fromRoot, "appsettings.json")))
        {
            return fromRoot;
        }

        return current;
    }
}
