using System.Xml.Linq;
using Eterna.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Eterna.Infrastructure.Tests;

public sealed class DataProtectionContextTests
{
    private const string ValidProductionConnectionString =
        "Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app.proj;Password=test-secret;SSL Mode=Require;Pooling=true;Maximum Pool Size=5;Minimum Pool Size=0";

    [Fact]
    public async Task DataProtectionKeyContext_maps_to_data_protection_schema_and_table_separately_from_EternaDbContext()
    {
        await using var provider = BuildInfrastructureProvider("Production");
        await using var scope = provider.CreateAsyncScope();

        var dpContext = scope.ServiceProvider.GetRequiredService<DataProtectionKeyContext>();
        var appContext = scope.ServiceProvider.GetRequiredService<EternaDbContext>();

        var entityType = dpContext.Model.FindEntityType(typeof(DataProtectionKey));
        Assert.NotNull(entityType);
        Assert.Equal("data_protection", entityType!.GetSchema());
        Assert.Equal("DataProtectionKeys", entityType.GetTableName());

        var primaryKey = entityType.FindPrimaryKey();
        Assert.NotNull(primaryKey);
        Assert.Equal(["Id"], primaryKey!.Properties.Select(property => property.Name).ToArray());
        Assert.NotNull(entityType.FindProperty(nameof(DataProtectionKey.FriendlyName)));
        Assert.NotNull(entityType.FindProperty(nameof(DataProtectionKey.Xml)));

        // Main application context must remain isolated from Data Protection keys.
        Assert.Null(appContext.Model.FindEntityType(typeof(DataProtectionKey)));
        Assert.NotNull(appContext.Model.FindEntityType(typeof(Eterna.Domain.Entities.Client)));
        Assert.NotNull(appContext.Model.FindEntityType(typeof(Eterna.Domain.Entities.ContactSubmission)));
    }

    [Fact]
    public async Task Both_contexts_use_separate_migration_history_schemas()
    {
        await using var provider = BuildInfrastructureProvider("Production");
        await using var scope = provider.CreateAsyncScope();

        var appOptions = scope.ServiceProvider.GetRequiredService<DbContextOptions<EternaDbContext>>();
        var dpOptions = scope.ServiceProvider.GetRequiredService<DbContextOptions<DataProtectionKeyContext>>();

        var appRelational = RelationalOptionsExtension.Extract(appOptions);
        var dpRelational = RelationalOptionsExtension.Extract(dpOptions);

        Assert.Equal("__EFMigrationsHistory", appRelational.MigrationsHistoryTableName);
        Assert.Equal("public", appRelational.MigrationsHistoryTableSchema);

        Assert.Equal("__EFMigrationsHistory", dpRelational.MigrationsHistoryTableName);
        Assert.Equal("data_protection", dpRelational.MigrationsHistoryTableSchema);
    }

    [Fact]
    public async Task Both_contexts_share_the_exact_same_NpgsqlDataSource_singleton()
    {
        await using var provider = BuildInfrastructureProvider("Production");

        var singletonDataSource = provider.GetRequiredService<NpgsqlDataSource>();

        await using var scope = provider.CreateAsyncScope();
        var appOptions = scope.ServiceProvider.GetRequiredService<DbContextOptions<EternaDbContext>>();
        var dpOptions = scope.ServiceProvider.GetRequiredService<DbContextOptions<DataProtectionKeyContext>>();

#pragma warning disable EF1001
        var appExtension = appOptions.Extensions
            .OfType<Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal.NpgsqlOptionsExtension>()
            .Single();
        var dpExtension = dpOptions.Extensions
            .OfType<Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal.NpgsqlOptionsExtension>()
            .Single();

        Assert.Same(singletonDataSource, appExtension.DataSource);
        Assert.Same(singletonDataSource, dpExtension.DataSource);
#pragma warning restore EF1001
    }

    [Fact]
    public async Task Both_contexts_have_no_pending_ef_core_model_changes()
    {
        await using var provider = BuildInfrastructureProvider("Production");
        await using var scope = provider.CreateAsyncScope();

        var appContext = scope.ServiceProvider.GetRequiredService<EternaDbContext>();
        var dpContext = scope.ServiceProvider.GetRequiredService<DataProtectionKeyContext>();

        Assert.False(appContext.Database.HasPendingModelChanges());
        Assert.False(dpContext.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task PersistKeysToDbContext_stores_and_retrieves_keys_through_DataProtectionKeyContext()
    {
        var dbName = $"DataProtectionKeys_InMemory_{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<DataProtectionKeyContext>(options =>
            options.UseInMemoryDatabase(dbName));
        services.AddDataProtection()
            .SetApplicationName("Eterna.Web")
            .PersistKeysToDbContext<DataProtectionKeyContext>();

        await using var provider = services.BuildServiceProvider();

        var keyManagementOptions = provider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.DataProtection.KeyManagement.KeyManagementOptions>>()
            .Value;

        Assert.IsType<EntityFrameworkCoreXmlRepository<DataProtectionKeyContext>>(keyManagementOptions.XmlRepository);

        var protector = provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("Eterna.Test");
        var protectedText = protector.Protect("sensitive-payload");
        Assert.Equal("sensitive-payload", protector.Unprotect(protectedText));

        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<DataProtectionKeyContext>();
        var storedKeys = await dbContext.DataProtectionKeys.ToListAsync();

        var storedKey = Assert.Single(storedKeys);
        Assert.False(string.IsNullOrWhiteSpace(storedKey.Xml));
        var parsedXml = XElement.Parse(storedKey.Xml!);
        Assert.Equal("key", parsedXml.Name.LocalName);
    }

    private static ServiceProvider BuildInfrastructureProvider(string environmentName)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = ValidProductionConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddInfrastructure(configuration, new FakeHostEnvironment(environmentName));
        return services.BuildServiceProvider();
    }

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Eterna.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
