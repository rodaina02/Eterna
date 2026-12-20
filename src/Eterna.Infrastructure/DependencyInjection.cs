using System.Net.Http.Headers;
using Eterna.Application.Abstractions;
using Eterna.Application.Options;
using Eterna.Infrastructure.Email;
using Eterna.Infrastructure.Persistence;
using Eterna.Infrastructure.Persistence.Repositories;
using Eterna.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Eterna.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var normalizedConnectionString = DatabaseConnectionValidator.ValidateAndNormalize(
            configuration.GetConnectionString("DefaultConnection"),
            environment.IsDevelopment());

        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));

        services.AddSingleton(_ => new NpgsqlDataSourceBuilder(normalizedConnectionString).Build());

        services.AddDbContext<EternaDbContext>((serviceProvider, options) =>
        {
            var dataSource = serviceProvider.GetRequiredService<NpgsqlDataSource>();
            options.UseNpgsql(
                dataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"));
        });

        services.AddDbContext<DataProtectionKeyContext>((serviceProvider, options) =>
        {
            var dataSource = serviceProvider.GetRequiredService<NpgsqlDataSource>();
            options.UseNpgsql(
                dataSource,
                npgsql => npgsql.MigrationsHistoryTable(
                    DataProtectionKeyContext.MigrationsHistoryTableName,
                    DataProtectionKeyContext.SchemaName));
        });

        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();
        services.AddSingleton<IDatabaseConnectivityProbe, NpgsqlDatabaseConnectivityProbe>();
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<IContactSubmissionRepository, ContactSubmissionRepository>();
        services.AddSingleton<IClock, SystemClock>();

        services.AddHttpClient<IEmailService, ResendEmailService>((serviceProvider, client) =>
        {
            var emailOptions = serviceProvider.GetRequiredService<IOptions<EmailOptions>>().Value;
            client.BaseAddress = new Uri("https://api.resend.com/");
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            if (!string.IsNullOrWhiteSpace(emailOptions.ApiKey))
            {
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", emailOptions.ApiKey);
            }
        });

        return services;
    }
}
