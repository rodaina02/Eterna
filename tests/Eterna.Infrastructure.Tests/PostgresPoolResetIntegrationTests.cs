using Eterna.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Eterna.Infrastructure.Tests;

/// <summary>
/// Opt-in native PostgreSQL probe for Npgsql pooling and temporary-relation reset.
/// Set ETERNA_STAGE6A_NPGSQL_CONNECTION_STRING only for an isolated disposable fixture.
/// This does not contact external providers and is not a substitute for Supavisor testing.
/// </summary>
public sealed class PostgresPoolResetIntegrationTests
{
    [Fact]
    public async Task Shared_application_data_source_resets_temporary_relations_before_pool_reuse()
    {
        var connectionString = Environment.GetEnvironmentVariable("ETERNA_STAGE6A_NPGSQL_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        var parsed = new NpgsqlConnectionStringBuilder(connectionString);
        Assert.Contains(parsed.Host, new[] { "127.0.0.1", "::1", "localhost" }, StringComparer.OrdinalIgnoreCase);
        Assert.StartsWith("eterna_s6_", parsed.Database, StringComparison.Ordinal);
        Assert.Equal("eterna_app", parsed.Username);
        Assert.True(parsed.Port > 0);

        parsed.Pooling = true;
        parsed.MinPoolSize = 0;
        parsed.MaxPoolSize = 1;
        Assert.False(parsed.NoResetOnClose);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = parsed.ConnectionString
            })
            .Build();
        var services = new ServiceCollection();
        services.AddInfrastructure(configuration, new DevelopmentHostEnvironment());

        await using var provider = services.BuildServiceProvider();
        var dataSource = provider.GetRequiredService<NpgsqlDataSource>();

        int firstBackendPid;
        await using (var first = await dataSource.OpenConnectionAsync())
        {
            firstBackendPid = await ReadBackendPidAsync(first);
            await using var createTemp = new NpgsqlCommand("CREATE TEMP TABLE \"Clients\" (\"Id\" integer NOT NULL); INSERT INTO pg_temp.\"Clients\" VALUES (99173);", first);
            await createTemp.ExecuteNonQueryAsync();
            await using var setSessionState = new NpgsqlCommand("SET application_name = 'Eterna Stage6A temporary shadow';", first);
            await setSessionState.ExecuteNonQueryAsync();

            await using var readShadow = new NpgsqlCommand("SELECT \"Id\" FROM \"Clients\";", first);
            Assert.Equal(99173, await readShadow.ExecuteScalarAsync());
            Assert.NotEqual(0u, await ReadTempSchemaOidAsync(first));
        }

        await using (var second = await dataSource.OpenConnectionAsync())
        {
            var secondBackendPid = await ReadBackendPidAsync(second);
            Assert.Equal(firstBackendPid, secondBackendPid);
            Assert.True(await IsTempClientsRelationAbsentAsync(second));
            Assert.Equal(parsed.ApplicationName, await ReadApplicationNameAsync(second));

            await using var readPersistent = new NpgsqlCommand(
                "SELECT COUNT(*) FROM public.\"Clients\";",
                second);
            Assert.True((long)(await readPersistent.ExecuteScalarAsync())! >= 0);

            await using var searchByUnqualifiedName = new NpgsqlCommand("SELECT COUNT(*) FROM \"Clients\";", second);
            Assert.Equal(
                await readPersistent.ExecuteScalarAsync(),
                await searchByUnqualifiedName.ExecuteScalarAsync());
        }
    }

    private static async Task<int> ReadBackendPidAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("SELECT pg_backend_pid();", connection);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<uint> ReadTempSchemaOidAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("SELECT pg_my_temp_schema();", connection);
        return (uint)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<bool> IsTempClientsRelationAbsentAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("SELECT to_regclass('pg_temp.\"Clients\"') IS NULL;", connection);
        return (bool)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<string?> ReadApplicationNameAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("SELECT current_setting('application_name');", connection);
        return (string?)await command.ExecuteScalarAsync();
    }

    private sealed class DevelopmentHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Eterna.Stage6A.Integration";
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
