using System.Collections.Concurrent;
using System.Net;
using Eterna.Application.Abstractions;
using Eterna.Domain.Entities;
using Eterna.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Eterna.Web.Tests;

public sealed class DatabaseStartupTests
{
    private const string ValidProductionConnectionString =
        "Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app.proj;Password=top-secret-password;SSL Mode=Require;Pooling=true;Maximum Pool Size=5;Minimum Pool Size=0";

    [Fact]
    public async Task Production_fails_fast_when_connection_string_is_missing()
    {
        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Production",
            ConnectionString = null,
            IncludeConnectionStringSetting = false
        };

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("DefaultConnection", exception.Message, StringComparison.Ordinal);
        Assert.Contains("not configured", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Production_fails_fast_when_connection_string_is_empty()
    {
        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Production",
            ConnectionString = "   "
        };

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("not configured", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Host=localhost;Port=5432;Database=eterna;Username=eterna_app;Password=secret-pw;SSL Mode=Require;Pooling=true;Maximum Pool Size=5")]
    [InlineData("Host=127.0.0.1;Port=5432;Database=eterna;Username=eterna_app;Password=secret-pw;SSL Mode=Require;Pooling=true;Maximum Pool Size=5")]
    [InlineData("Host=::1;Port=5432;Database=eterna;Username=eterna_app;Password=secret-pw;SSL Mode=Require;Pooling=true;Maximum Pool Size=5")]
    public async Task Production_fails_fast_on_localhost_and_loopback_connection_strings(string connectionString)
    {
        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Production",
            ConnectionString = connectionString
        };

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("localhost or a loopback address", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret-pw", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app;Password=secret-pw;SSL Mode=Disable;Pooling=true;Maximum Pool Size=5")]
    [InlineData("Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app;Password=secret-pw;SSL Mode=Prefer;Pooling=true;Maximum Pool Size=5")]
    public async Task Production_fails_fast_when_ssl_mode_does_not_require_encryption(string connectionString)
    {
        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Production",
            ConnectionString = connectionString
        };

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("SSL/TLS", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret-pw", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app;Password=secret-pw;SSL Mode=Require;Pooling=false")]
    [InlineData("Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app;Password=secret-pw;SSL Mode=Require;Pooling=true;Maximum Pool Size=0")]
    [InlineData("Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app;Password=secret-pw;SSL Mode=Require;Pooling=true;Maximum Pool Size=50")]
    public async Task Production_fails_fast_on_invalid_pooling_configuration(string connectionString)
    {
        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Production",
            ConnectionString = connectionString
        };

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.DoesNotContain("secret-pw", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("eterna_app", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Production_startup_performs_no_database_initialization_even_when_dev_flag_is_true()
    {
        var spy = new RecordingDatabaseInitializer();

        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Production",
            ConnectionString = ValidProductionConnectionString,
            AutoInitializeInDevelopment = true,
            PersistKeysToDatabaseInDevelopment = true,
            DatabaseInitializer = spy
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, spy.InvocationCount);
    }

    [Fact]
    public async Task Staging_startup_performs_no_database_initialization_even_when_dev_flag_is_true()
    {
        var spy = new RecordingDatabaseInitializer();

        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Staging",
            ConnectionString = ValidProductionConnectionString,
            AutoInitializeInDevelopment = true,
            PersistKeysToDatabaseInDevelopment = true,
            DatabaseInitializer = spy
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, spy.InvocationCount);
    }

    [Fact]
    public async Task Development_startup_does_not_initialize_when_flag_is_false()
    {
        var spy = new RecordingDatabaseInitializer();

        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Development",
            ConnectionString = "Host=localhost;Port=5432;Database=eterna;Username=postgres;Password=postgres",
            AutoInitializeInDevelopment = false,
            DatabaseInitializer = spy
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, spy.InvocationCount);
    }

    [Fact]
    public async Task Development_startup_initializes_main_context_only_when_dp_persistence_is_disabled()
    {
        var spy = new RecordingDatabaseInitializer();

        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Development",
            ConnectionString = "Host=localhost;Port=5432;Database=eterna;Username=postgres;Password=postgres",
            AutoInitializeInDevelopment = true,
            PersistKeysToDatabaseInDevelopment = false,
            DatabaseInitializer = spy
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, spy.InvocationCount);
        Assert.False(spy.LastInitializeDataProtectionKeys);
    }

    [Fact]
    public async Task Development_startup_initializes_both_contexts_when_dp_persistence_is_enabled()
    {
        var spy = new RecordingDatabaseInitializer();
        var sharedRepo = new InMemoryXmlRepository();

        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Development",
            ConnectionString = "Host=localhost;Port=5432;Database=eterna;Username=postgres;Password=postgres",
            AutoInitializeInDevelopment = true,
            PersistKeysToDatabaseInDevelopment = true,
            IncludeTestCertificateInDevelopment = true,
            DatabaseInitializer = spy,
            ConfigureTestServices = services =>
            {
                services.Configure<KeyManagementOptions>(options =>
                {
                    options.XmlRepository = sharedRepo;
                });
            }
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, spy.InvocationCount);
        Assert.True(spy.LastInitializeDataProtectionKeys);
        Assert.Equal(1, sharedRepo.Count);
    }

    [Fact]
    public async Task Development_dp_persistence_with_missing_table_fails_predictably_at_startup()
    {
        var missingTableRepo = new ThrowingXmlRepository(
            new InvalidOperationException("42P01: relation \"data_protection.DataProtectionKeys\" does not exist"));

        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Development",
            ConnectionString = "Host=localhost;Port=5432;Database=eterna;Username=postgres;Password=postgres",
            AutoInitializeInDevelopment = false,
            PersistKeysToDatabaseInDevelopment = true,
            IncludeTestCertificateInDevelopment = true,
            CaptureWarmupStartFailure = true,
            ConfigureTestServices = services =>
            {
                services.Configure<KeyManagementOptions>(options =>
                {
                    options.XmlRepository = missingTableRepo;
                });
            }
        };

        var observed = Record.Exception(() => factory.CreateClient());
        var startupFailure = Assert.IsType<InvalidOperationException>(factory.WarmupStartFailure);
        Assert.NotNull(observed);
        if (!ReferenceEquals(observed, startupFailure))
        {
            var deferredHostFailure = Assert.IsType<ObjectDisposedException>(observed);
            Assert.Equal("IServiceProvider", deferredHostFailure.ObjectName);
            Assert.Contains("DeferredHost.StartAsync", deferredHostFailure.StackTrace, StringComparison.Ordinal);
        }
        Assert.Contains("DataProtectionKeyContext", startupFailure.Message, StringComparison.Ordinal);
        Assert.Contains("dotnet ef database update", startupFailure.Message, StringComparison.Ordinal);
        Assert.Equal(0, missingTableRepo.StoreCallCount);
    }

    [Fact]
    public async Task Homepage_database_failure_falls_back_and_logs_sanitized_warning()
    {
        var logCollector = new InMemoryLogCollector();

        await using var factory = new StartupValidationFactory
        {
            EnvironmentName = "Development",
            ConnectionString = "Host=localhost;Port=5432;Database=eterna;Username=postgres;Password=postgres",
            AutoInitializeInDevelopment = false,
            ConfigureTestServices = services =>
            {
                services.RemoveAll<IClientRepository>();
                services.AddScoped<IClientRepository, ThrowingClientRepository>();
            },
            LogCollector = logCollector
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("CUDDS", html, StringComparison.Ordinal);

        var warning = Assert.Single(
            logCollector.Entries,
            entry => entry.Level == LogLevel.Warning
                && entry.Category.Contains("IndexModel", StringComparison.Ordinal));

        Assert.Contains("InvalidOperationException", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret-db-password", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("postgres://", warning.Message, StringComparison.Ordinal);
    }

    private sealed class RecordingDatabaseInitializer : IDatabaseInitializer
    {
        private int _invocationCount;
        public int InvocationCount => _invocationCount;
        public bool? LastInitializeDataProtectionKeys { get; private set; }

        public Task InitializeAsync(
            IServiceProvider services,
            bool initializeDataProtectionKeys = false,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _invocationCount);
            LastInitializeDataProtectionKeys = initializeDataProtectionKeys;
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingClientRepository : IClientRepository
    {
        public Task<IReadOnlyList<Client>> GetActiveOrderedAsync(CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("postgres://eterna_app:super-secret-db-password@db.example/eterna");

        public Task<IReadOnlyList<Client>> GetFeaturedAsync(CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("postgres://eterna_app:super-secret-db-password@db.example/eterna");

        public Task<Client?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("postgres://eterna_app:super-secret-db-password@db.example/eterna");
    }

    private sealed class StartupValidationFactory : WebApplicationFactory<Program>
    {
        private static readonly (string Base64, string Password) TestCertificate =
            TestCertificateFactory.CreateRsaPfx("CN=Eterna-StartupTests");

        public string EnvironmentName { get; init; } = "Production";
        public string? ConnectionString { get; init; }
        public bool IncludeConnectionStringSetting { get; init; } = true;
        public bool? AutoInitializeInDevelopment { get; init; }
        public bool? PersistKeysToDatabaseInDevelopment { get; init; }
        public bool IncludeTestCertificateInDevelopment { get; init; }
        public IDatabaseInitializer? DatabaseInitializer { get; init; }
        public Action<IServiceCollection>? ConfigureTestServices { get; init; }
        public InMemoryLogCollector? LogCollector { get; init; }
        public bool CaptureWarmupStartFailure { get; init; }
        public Exception? WarmupStartFailure { get; private set; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(EnvironmentName);

            var settings = new Dictionary<string, string?>
            {
                ["Contact:IpHashSecret"] = "startup-test-secret",
                ["PreviewAccess:Enabled"] = "false",
                ["Resend:ApiKey"] = ""
            };

            if (!string.Equals(EnvironmentName, "Development", StringComparison.OrdinalIgnoreCase)
                || IncludeTestCertificateInDevelopment)
            {
                settings["DataProtection:CertificateBase64"] = TestCertificate.Base64;
                settings["DataProtection:CertificatePassword"] = TestCertificate.Password;
            }

            if (PersistKeysToDatabaseInDevelopment.HasValue)
            {
                settings["DataProtection:PersistKeysToDatabaseInDevelopment"] =
                    PersistKeysToDatabaseInDevelopment.Value ? "true" : "false";
            }

            if (IncludeConnectionStringSetting)
            {
                settings["ConnectionStrings:DefaultConnection"] = ConnectionString;
            }

            if (AutoInitializeInDevelopment.HasValue)
            {
                settings["Database:AutoInitializeInDevelopment"] = AutoInitializeInDevelopment.Value ? "true" : "false";
            }

            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(settings);
            });

            if (LogCollector is not null)
            {
                builder.ConfigureLogging(logging =>
                {
                    logging.AddProvider(LogCollector);
                });
            }

            builder.ConfigureServices(services =>
            {
                if (!string.Equals(EnvironmentName, "Development", StringComparison.OrdinalIgnoreCase))
                {
                    var inMemoryRepo = new InMemoryXmlRepository();
                    services.Configure<KeyManagementOptions>(options =>
                    {
                        options.XmlRepository = inMemoryRepo;
                    });
                }

                if (DatabaseInitializer is not null)
                {
                    services.RemoveAll<IDatabaseInitializer>();
                    services.AddSingleton(DatabaseInitializer);
                }

                ConfigureTestServices?.Invoke(services);

                if (CaptureWarmupStartFailure)
                {
                    var descriptor = Assert.Single(services, service =>
                        service.ServiceType == typeof(IHostedService)
                        && service.ImplementationType?.Name == "DataProtectionKeyStoreWarmupHostedService");
                    services[services.IndexOf(descriptor)] = ServiceDescriptor.Singleton<IHostedService>(provider =>
                        new ObservedWarmupHostedService(
                            (IHostedService)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!),
                            exception => WarmupStartFailure = exception));
                }
            });
        }
    }

    private sealed class ObservedWarmupHostedService(IHostedService inner, Action<Exception> capture)
        : IHostedService, IDisposable, IAsyncDisposable
    {
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                await inner.StartAsync(cancellationToken);
            }
            catch (Exception exception)
            {
                capture(exception);
                throw;
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => inner.StopAsync(cancellationToken);

        public void Dispose() => (inner as IDisposable)?.Dispose();

        public ValueTask DisposeAsync() => inner is IAsyncDisposable asyncDisposable
            ? asyncDisposable.DisposeAsync()
            : ValueTask.CompletedTask;
    }

    private sealed class InMemoryLogCollector : ILoggerProvider
    {
        public ConcurrentQueue<LogEntry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CollectorLogger(categoryName, Entries);

        public void Dispose()
        {
        }

        private sealed class CollectorLogger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception)));
            }
        }
    }

    private sealed record LogEntry(string Category, LogLevel Level, string Message);
}
