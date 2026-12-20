using Eterna.Application.Abstractions;
using Eterna.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Eterna.Infrastructure.Persistence;

public interface IDatabaseInitializer
{
    Task InitializeAsync(
        IServiceProvider services,
        bool initializeDataProtectionKeys = false,
        CancellationToken cancellationToken = default);
}

public sealed class DatabaseInitializer : IDatabaseInitializer
{
    Task IDatabaseInitializer.InitializeAsync(
        IServiceProvider services,
        bool initializeDataProtectionKeys,
        CancellationToken cancellationToken)
    {
        return InitializeAsync(services, initializeDataProtectionKeys, cancellationToken);
    }

    public static async Task InitializeAsync(
        IServiceProvider services,
        bool initializeDataProtectionKeys = false,
        CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EternaDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<EternaDbContext>>();

        logger.LogInformation("Applying database migrations.");
        await dbContext.Database.MigrateAsync(cancellationToken);

        if (initializeDataProtectionKeys)
        {
            var dataProtectionContext = scope.ServiceProvider.GetRequiredService<DataProtectionKeyContext>();
            logger.LogInformation("Applying Data Protection database migrations.");
            await dataProtectionContext.Database.MigrateAsync(cancellationToken);
        }

        logger.LogInformation("Seeding client catalog.");
        await ClientSeed.EnsureSeededAsync(dbContext, clock, cancellationToken);
    }
}
