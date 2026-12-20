using Eterna.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;

namespace Eterna.Infrastructure.Tests;

public sealed class EternaDbContextFactoryTests
{
    [Fact]
    public void Development_loads_user_secrets_and_allows_environment_variable_override()
    {
        var tempDir = CreateTempConfigDir(out var secretsPath);
        const string envKey = "ConnectionStrings__DefaultConnection";
        var previousEnv = Environment.GetEnvironmentVariable(envKey);

        try
        {
            Environment.SetEnvironmentVariable(envKey, null);

            var devConfig = EternaDbContextFactory.BuildConfiguration("Development", tempDir, secretsPath);
            Assert.Equal("Host=from-secrets;Database=dev", devConfig.GetConnectionString("DefaultConnection"));

            Environment.SetEnvironmentVariable(envKey, "Host=from-env;Database=override");
            var overriddenConfig = EternaDbContextFactory.BuildConfiguration("Development", tempDir, secretsPath);
            Assert.Equal("Host=from-env;Database=override", overriddenConfig.GetConnectionString("DefaultConnection"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(envKey, previousEnv);
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Non_development_environments_do_not_load_user_secrets_or_development_json(string environment)
    {
        var tempDir = CreateTempConfigDir(out var secretsPath);
        const string envKey = "ConnectionStrings__DefaultConnection";
        var previousEnv = Environment.GetEnvironmentVariable(envKey);

        try
        {
            Environment.SetEnvironmentVariable(envKey, null);

            var config = EternaDbContextFactory.BuildConfiguration(environment, tempDir, secretsPath);
            Assert.Null(config.GetConnectionString("DefaultConnection"));

            Environment.SetEnvironmentVariable(envKey, "Host=from-env;Database=prod");
            var withEnv = EternaDbContextFactory.BuildConfiguration(environment, tempDir, secretsPath);
            Assert.Equal("Host=from-env;Database=prod", withEnv.GetConnectionString("DefaultConnection"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(envKey, previousEnv);
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static string CreateTempConfigDir(out string secretsPath)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"eterna-factory-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);

        File.WriteAllText(Path.Combine(dir, "appsettings.json"), """
            {
              "AllowedHosts": "*"
            }
            """);

        File.WriteAllText(Path.Combine(dir, "appsettings.Development.json"), """
            {
              "ConnectionStrings": {
                "DefaultConnection": "Host=from-dev-json;Database=dev"
              }
            }
            """);

        secretsPath = Path.Combine(dir, "secrets.json");
        File.WriteAllText(secretsPath, """
            {
              "ConnectionStrings": {
                "DefaultConnection": "Host=from-secrets;Database=dev"
              }
            }
            """);

        return dir;
    }
}
