using Eterna.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Eterna.Web.Hosting;

public static class DataProtectionExtensions
{
    public static IServiceCollection AddEternaDataProtection(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var options = configuration
            .GetSection(EternaDataProtectionOptions.SectionName)
            .Get<EternaDataProtectionOptions>() ?? new EternaDataProtectionOptions();

        var isDevelopment = environment.IsDevelopment();
        var certificates = DataProtectionCertificateLoader.LoadAndValidate(options, isDevelopment);

        try
        {
            services.Configure<EternaDataProtectionOptions>(configuration.GetSection(EternaDataProtectionOptions.SectionName));
            services.AddSingleton(_ => certificates);
            services.AddHostedService<DataProtectionCertificateLifecycleService>();

            var dataProtectionBuilder = services
                .AddDataProtection()
                .SetApplicationName(options.ApplicationName.Trim())
                .SetDefaultKeyLifetime(TimeSpan.FromDays(90));

            var persistKeysToDatabase = !isDevelopment || options.PersistKeysToDatabaseInDevelopment;
            if (persistKeysToDatabase)
            {
                dataProtectionBuilder
                    .PersistKeysToDbContext<DataProtectionKeyContext>()
                    .DisableAutomaticKeyGeneration();

                // Prevent ASP.NET Core's internal DataProtectionHostedService from making
                // unsolicited database calls or silently generating keys on startup;
                // initialization is controlled explicitly by DataProtectionKeyStoreWarmupHostedService.
                for (var i = services.Count - 1; i >= 0; i--)
                {
                    if (services[i].ServiceType == typeof(IHostedService)
                        && string.Equals(
                            services[i].ImplementationType?.Name,
                            "DataProtectionHostedService",
                            StringComparison.Ordinal))
                    {
                        services.RemoveAt(i);
                    }
                }

                services.AddHostedService<DataProtectionKeyStoreWarmupHostedService>();
            }
            else
            {
                dataProtectionBuilder.UseEphemeralDataProtectionProvider();
            }

            if (persistKeysToDatabase && certificates.PrimaryCertificate is not null)
            {
                dataProtectionBuilder.ProtectKeysWithCertificate(certificates.PrimaryCertificate);
                dataProtectionBuilder.UnprotectKeysWithAnyCertificate(
                    certificates.AllDecryptionCertificates.ToArray());
            }

            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<IDataProtectionKeyStoreWarmup, DataProtectionKeyStoreWarmup>();
        }
        catch
        {
            certificates.Dispose();
            throw;
        }

        return services;
    }
}

internal sealed class DataProtectionCertificateLifecycleService(
    DataProtectionCertificateBundle certificateBundle) : IHostedService
{
    private readonly DataProtectionCertificateBundle _certificateBundle = certificateBundle;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = _certificateBundle;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        // Host shutdown can finish before the root provider is disposed (notably in
        // WebApplicationFactory). Release the private keys at the host boundary.
        _certificateBundle.Dispose();
        return Task.CompletedTask;
    }
}
