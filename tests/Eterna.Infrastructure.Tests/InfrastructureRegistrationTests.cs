using Eterna.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Eterna.Infrastructure.Tests;

public sealed class InfrastructureRegistrationTests
{
    [Fact]
    public async Task AddInfrastructure_registers_shared_NpgsqlDataSource_used_by_EternaDbContext()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app.proj;Password=test-secret;SSL Mode=Require;Pooling=true;Maximum Pool Size=5;Minimum Pool Size=0"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddInfrastructure(configuration, new FakeHostEnvironment("Production"));

        await using var provider = services.BuildServiceProvider();

        var dataSource1 = provider.GetRequiredService<NpgsqlDataSource>();
        var dataSource2 = provider.GetRequiredService<NpgsqlDataSource>();
        Assert.Same(dataSource1, dataSource2);

        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EternaDbContext>();
        var connection = dbContext.Database.GetDbConnection();

        Assert.IsType<NpgsqlConnection>(connection);
        Assert.Equal("aws-0-eu-west-2.pooler.supabase.com", new NpgsqlConnectionStringBuilder(connection.ConnectionString).Host);
        Assert.Equal(5, new NpgsqlConnectionStringBuilder(connection.ConnectionString).MaxPoolSize);
    }

    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Eterna.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
