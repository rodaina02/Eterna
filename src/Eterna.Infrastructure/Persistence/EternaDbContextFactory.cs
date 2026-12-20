using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

[assembly: InternalsVisibleTo("Eterna.Infrastructure.Tests")]

namespace Eterna.Infrastructure.Persistence;

public sealed class EternaDbContextFactory : IDesignTimeDbContextFactory<EternaDbContext>
{
    public EternaDbContext CreateDbContext(string[] args)
    {
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development";
        var webPath = ResolveWebPath();
        var configuration = BuildConfiguration(environment, webPath);

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");
        }

        var optionsBuilder = new DbContextOptionsBuilder<EternaDbContext>();
        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"));

        return new EternaDbContext(optionsBuilder.Options);
    }

    internal static IConfigurationRoot BuildConfiguration(
        string environment,
        string webPath,
        string? userSecretsPathOverride = null)
    {
        var configurationBuilder = new ConfigurationBuilder()
            .SetBasePath(webPath)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile($"appsettings.{environment}.json", optional: true);

        if (string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase))
        {
            AddWebUserSecrets(configurationBuilder, webPath, userSecretsPathOverride);
        }

        return configurationBuilder
            .AddEnvironmentVariables()
            .Build();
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

    private static void AddWebUserSecrets(
        IConfigurationBuilder builder,
        string webPath,
        string? userSecretsPathOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(userSecretsPathOverride))
        {
            if (File.Exists(userSecretsPathOverride))
            {
                builder.AddJsonFile(userSecretsPathOverride, optional: true);
            }

            return;
        }

        var projectFile = Path.Combine(webPath, "Eterna.Web.csproj");
        if (!File.Exists(projectFile))
        {
            return;
        }

        var match = Regex.Match(
            File.ReadAllText(projectFile),
            @"<UserSecretsId>([^<]+)</UserSecretsId>");

        if (!match.Success)
        {
            return;
        }

        var secretsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft",
            "UserSecrets",
            match.Groups[1].Value,
            "secrets.json");

        if (File.Exists(secretsPath))
        {
            builder.AddJsonFile(secretsPath, optional: true);
        }
    }
}
