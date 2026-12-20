using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Eterna.Application.Abstractions;
using Eterna.Infrastructure.Persistence;
using Eterna.Web.Hosting;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Eterna.Web.Tests;

public sealed class HealthAndRecoveryTests
{
    private const string ValidProductionConnectionString =
        "Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app.proj;Password=top-secret-password;SSL Mode=Require;Pooling=true;Maximum Pool Size=5;Minimum Pool Size=0";

    [Fact]
    public async Task Liveness_and_health_alias_return_200_during_database_outage_without_invoking_db_or_warmup()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Liveness");
        var probe = new StubDatabaseConnectivityProbe { IsReachable = false };
        var repository = new ControllableXmlRepository { ShouldFailReads = true };

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository
        };

        var client = factory.CreateClient();
        var callsAfterStartup = repository.GetCallCount;

        var liveResponse = await client.GetAsync("/health/live");
        var aliasResponse = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, aliasResponse.StatusCode);

        using var liveDoc = JsonDocument.Parse(await liveResponse.Content.ReadAsStringAsync());
        Assert.Equal("healthy", liveDoc.RootElement.GetProperty("status").GetString());

        // Liveness must never invoke DB connectivity probe or Data Protection warm-up.
        Assert.Equal(0, probe.CallCount);
        Assert.Equal(callsAfterStartup, repository.GetCallCount);
    }

    [Fact]
    public async Task Readiness_returns_200_when_database_and_key_ring_are_healthy()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Ready-Healthy");
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository();

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal("ready", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("healthy", doc.RootElement.GetProperty("checks").GetProperty("database").GetString());
        Assert.Equal("healthy", doc.RootElement.GetProperty("checks").GetProperty("dataProtection").GetString());
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Readiness_returns_503_when_database_is_unavailable_without_leaking_secrets()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Ready-DbDown");
        var probe = new StubDatabaseConnectivityProbe { IsReachable = false };
        var repository = new ControllableXmlRepository();

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal("unready", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("unhealthy", doc.RootElement.GetProperty("checks").GetProperty("database").GetString());
        Assert.DoesNotContain("top-secret-password", body, StringComparison.Ordinal);
        Assert.DoesNotContain("supabase", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Readiness_returns_503_when_data_protection_is_database_unavailable_even_if_db_ping_succeeds()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Ready-DpUnavailable");
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository { ShouldFailReads = true };

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            RecoveryRetryInterval = TimeSpan.FromSeconds(30)
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal("unready", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("healthy", doc.RootElement.GetProperty("checks").GetProperty("database").GetString());
        Assert.Equal("database_unavailable", doc.RootElement.GetProperty("checks").GetProperty("dataProtection").GetString());
        Assert.Equal(0, repository.Count);
    }

    [Fact]
    public async Task Readiness_returns_503_when_key_ring_is_undecryptable_and_never_replaces_keys()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Ready-Corrupt");
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository();
        repository.AddRawXml("unknown-row", "<unexpectedEntry id=\"1\" />");

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            DisableStartupWarmupHostedService = true
        };

        var client = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        var warmupResult = await warmup.WarmUpAsync();
        Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, warmupResult.Status);

        var callsBeforeReadiness = repository.GetCallCount;
        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var doc = JsonDocument.Parse(body);
        Assert.Equal("unready", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("undecryptable_key_ring", doc.RootElement.GetProperty("checks").GetProperty("dataProtection").GetString());
        // Corruption must never be auto-repaired or retried by readiness.
        Assert.Equal(callsBeforeReadiness, repository.GetCallCount);
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Transient_database_outage_recovers_after_retry_interval_and_restores_readiness()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Recovery-Flow");
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = false };
        var repository = new ControllableXmlRepository { ShouldFailReads = true };

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            RecoveryRetryInterval = TimeSpan.FromSeconds(30)
        };

        var client = factory.CreateClient();
        var callsAfterStartup = repository.GetCallCount;
        Assert.True(callsAfterStartup >= 1);

        // 1. Outage active: readiness is 503, liveness is 200.
        var outageResponse = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, outageResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(callsAfterStartup, repository.GetCallCount);

        // 2. Database becomes reachable, but we are still inside the 30s retry cooldown.
        probe.IsReachable = true;
        repository.ShouldFailReads = false;
        clock.UtcNow = clock.UtcNow.AddSeconds(10);

        var throttledResponse = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, throttledResponse.StatusCode);
        Assert.Equal(callsAfterStartup, repository.GetCallCount); // Throttled: 0 extra warm-up calls.
        Assert.Equal(0, repository.Count);

        // 3. Advance clock past the 30s cooldown: readiness triggers controlled recovery and restores 200.
        clock.UtcNow = clock.UtcNow.AddSeconds(21);
        var recoveredResponse = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, recoveredResponse.StatusCode);
        Assert.Equal(1, repository.Count);

        var callsAfterRecovery = repository.GetCallCount;

        // 4. Subsequent readiness calls do not trigger extra warm-ups or create extra keys.
        var steadyResponse = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, steadyResponse.StatusCode);
        Assert.Equal(callsAfterRecovery, repository.GetCallCount);
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Failed_recovery_remains_unhealthy_and_respects_retry_throttling()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-FailedRecovery");
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository { ShouldFailReads = true };

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            RecoveryRetryInterval = TimeSpan.FromSeconds(30)
        };

        var client = factory.CreateClient();
        var callsAfterStartup = repository.GetCallCount;
        Assert.True(callsAfterStartup >= 1);

        // Advance past cooldown -> 1 recovery attempt executes and fails.
        clock.UtcNow = clock.UtcNow.AddSeconds(31);
        var firstRetry = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, firstRetry.StatusCode);
        Assert.Equal(callsAfterStartup + 1, repository.GetCallCount);

        // Immediate follow-up requests within next 30s are throttled.
        clock.UtcNow = clock.UtcNow.AddSeconds(5);
        var secondRetry = await client.GetAsync("/health/ready");
        var thirdRetry = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, secondRetry.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, thirdRetry.StatusCode);
        Assert.Equal(callsAfterStartup + 1, repository.GetCallCount);
        Assert.Equal(0, repository.Count);
    }

    [Fact]
    public async Task Concurrent_readiness_requests_do_not_start_concurrent_warmups_and_return_503_while_in_progress()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Concurrency");
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var enteredRecovery = new ManualResetEventSlim(false);
        var releaseRecovery = new ManualResetEventSlim(false);
        var repository = new ControllableXmlRepository
        {
            ShouldFailReads = true
        };

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            RecoveryRetryInterval = TimeSpan.FromSeconds(30)
        };

        var client = factory.CreateClient();
        Assert.True(repository.GetCallCount >= 1); // Startup failed with DatabaseUnavailable.

        // Now enable reads, but pause the first recovery attempt mid-flight.
        repository.ShouldFailReads = false;
        repository.OnBeforeGetAllElements = () =>
        {
            enteredRecovery.Set();
            releaseRecovery.Wait(TimeSpan.FromSeconds(5));
        };
        clock.UtcNow = clock.UtcNow.AddSeconds(31);

        var firstRequestTask = client.GetAsync("/health/ready");
        Assert.True(enteredRecovery.Wait(TimeSpan.FromSeconds(5)), "Recovery attempt did not enter repository read.");

        // While recovery is actively in flight, concurrent readiness requests must return 503 immediately
        // without starting additional warm-ups.
        var concurrentTasks = Enumerable.Range(0, 4)
            .Select(_ => client.GetAsync("/health/ready"))
            .ToArray();

        var concurrentResponses = await Task.WhenAll(concurrentTasks);
        foreach (var response in concurrentResponses)
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        }

        // Release the single in-flight recovery and verify it completes cleanly with exactly 1 key created.
        repository.OnBeforeGetAllElements = null;
        releaseRecovery.Set();

        var firstResponse = await firstRequestTask;
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(1, repository.Count);
        // 1 startup read + 1 recovery read + 1 verify-after-init read + 1 keyring read = bounded single recovery (no duplicate warm-ups).
        Assert.Equal(1, repository.StoreCallCount);
    }

    [Fact]
    public async Task Recovery_respects_cancellation_and_preserves_unhealthy_state()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Cancel");
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository { ShouldFailReads = true };

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            RecoveryRetryInterval = TimeSpan.FromSeconds(30)
        };

        _ = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        Assert.Equal(DataProtectionWarmupStatus.DatabaseUnavailable, warmup.CurrentResult.Status);

        clock.UtcNow = clock.UtcNow.AddSeconds(31);
        repository.ShouldFailReads = false;

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => warmup.TryRecoverAsync(cts.Token));
        Assert.Equal(DataProtectionWarmupStatus.DatabaseUnavailable, warmup.CurrentResult.Status);
        Assert.Equal(0, repository.Count);
    }

    [Fact]
    public async Task Periodic_maintenance_runs_at_configured_interval_and_does_not_create_unnecessary_keys()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Maintenance");
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var timeProvider = new ManualTimeProvider(clock.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository();

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            TimeProvider = timeProvider,
            MaintenanceInterval = TimeSpan.FromHours(12)
        };

        _ = factory.CreateClient();
        Assert.Equal(1, repository.Count);
        var readsAfterStartup = repository.GetCallCount;

        // Advance deterministic timer by 12 hours -> periodic maintenance ticks once.
        timeProvider.Advance(TimeSpan.FromHours(12));
        await WaitUntilAsync(() => repository.GetCallCount > readsAfterStartup);

        var readsAfterFirstTick = repository.GetCallCount;
        Assert.Equal(1, repository.Count); // Healthy key (>14d left) must not create extra keys.

        // Advance another 12 hours -> maintenance ticks a second time without creating keys.
        timeProvider.Advance(TimeSpan.FromHours(12));
        await WaitUntilAsync(() => repository.GetCallCount > readsAfterFirstTick);
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Periodic_maintenance_does_not_overlap_with_in_flight_recovery()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-NoOverlap");
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var enteredRecovery = new ManualResetEventSlim(false);
        var releaseRecovery = new ManualResetEventSlim(false);
        var repository = new ControllableXmlRepository { ShouldFailReads = true };

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            RecoveryRetryInterval = TimeSpan.FromSeconds(30)
        };

        _ = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();

        repository.ShouldFailReads = false;
        repository.OnBeforeGetAllElements = () =>
        {
            enteredRecovery.Set();
            releaseRecovery.Wait(TimeSpan.FromSeconds(5));
        };
        clock.UtcNow = clock.UtcNow.AddSeconds(31);

        var recoveryTask = Task.Run(() => warmup.TryRecoverAsync());
        Assert.True(enteredRecovery.Wait(TimeSpan.FromSeconds(5)));

        // Calling RunMaintenanceAsync while recovery holds the gate must return immediately without overlapping.
        var maintenanceResult = await warmup.RunMaintenanceAsync();
        Assert.Equal(DataProtectionWarmupStatus.DatabaseUnavailable, maintenanceResult.Status);

        repository.OnBeforeGetAllElements = null;
        releaseRecovery.Set();

        var recoveryResult = await recoveryTask;
        Assert.True(recoveryResult.IsHealthy);
        Assert.Equal(1, repository.StoreCallCount);
    }

    [Fact]
    public async Task Database_failure_during_periodic_maintenance_makes_readiness_unhealthy_until_recovery()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-MaintFail");
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var timeProvider = new ManualTimeProvider(clock.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository();

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            TimeProvider = timeProvider,
            RecoveryRetryInterval = TimeSpan.FromSeconds(30),
            MaintenanceInterval = TimeSpan.FromHours(12)
        };

        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);

        // Simulate key-store DB failure during a periodic maintenance tick.
        repository.ShouldFailReads = true;
        var readsBeforeTick = repository.GetCallCount;
        clock.UtcNow = clock.UtcNow.AddHours(12);
        timeProvider.Advance(TimeSpan.FromHours(12));
        await WaitUntilAsync(() => repository.GetCallCount > readsBeforeTick);

        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        await WaitUntilAsync(() => warmup.CurrentResult.Status == DataProtectionWarmupStatus.DatabaseUnavailable);

        // Readiness must now return 503 even if DB ping succeeds; liveness stays 200.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);

        // Restore repository and advance past retry cooldown -> readiness recovers to 200.
        repository.ShouldFailReads = false;
        clock.UtcNow = clock.UtcNow.AddSeconds(31);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Periodic_maintenance_stops_cleanly_on_host_shutdown()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Shutdown");
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var timeProvider = new ManualTimeProvider(clock.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository();

        var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            TimeProvider = timeProvider,
            MaintenanceInterval = TimeSpan.FromHours(12)
        };

        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        var readsBeforeShutdown = repository.GetCallCount;

        // Disposing the host triggers IHostedService.StopAsync and cancels the periodic timer.
        await factory.DisposeAsync();

        // Advancing time after shutdown must not invoke maintenance.
        timeProvider.Advance(TimeSpan.FromHours(24));
        Assert.Equal(readsBeforeShutdown, repository.GetCallCount);
    }

    [Fact]
    public void DataProtectionOptions_defaults_are_30_seconds_recovery_and_12_hours_maintenance()
    {
        var defaults = new EternaDataProtectionOptions();

        Assert.Equal(TimeSpan.FromSeconds(30), defaults.RecoveryRetryInterval);
        Assert.Equal(TimeSpan.FromHours(12), defaults.MaintenanceInterval);
        Assert.Equal(TimeSpan.FromMinutes(5), EternaDataProtectionOptions.MaxRecoveryRetryInterval);
        Assert.Equal(TimeSpan.FromDays(7), EternaDataProtectionOptions.MaxMaintenanceInterval);
    }

    [Fact]
    public void CertificateLoader_enforces_exact_lower_and_upper_bounds_for_recovery_and_maintenance_intervals()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Bounds");

        // Exact maximum valid values must be accepted.
        using (var maxValidBundle = DataProtectionCertificateLoader.LoadAndValidate(
            new EternaDataProtectionOptions
            {
                ApplicationName = "Eterna.Web",
                CertificateBase64 = cert.Base64,
                CertificatePassword = cert.Password,
                RecoveryRetryInterval = TimeSpan.FromMinutes(5),
                MaintenanceInterval = TimeSpan.FromDays(7)
            },
            isDevelopment: false))
        {
            Assert.NotNull(maxValidBundle.PrimaryCertificate);
        }

        // Zero, negative, and just-over-maximum RecoveryRetryInterval values must be rejected.
        foreach (var invalidRecovery in new[]
        {
            TimeSpan.Zero,
            TimeSpan.FromSeconds(-1),
            TimeSpan.FromMinutes(5) + TimeSpan.FromTicks(1),
            TimeSpan.FromMinutes(6)
        })
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                DataProtectionCertificateLoader.LoadAndValidate(
                    new EternaDataProtectionOptions
                    {
                        ApplicationName = "Eterna.Web",
                        CertificateBase64 = cert.Base64,
                        CertificatePassword = cert.Password,
                        RecoveryRetryInterval = invalidRecovery
                    },
                    isDevelopment: false));
            Assert.Contains("RecoveryRetryInterval", ex.Message, StringComparison.Ordinal);
        }

        // Zero, negative, and just-over-maximum MaintenanceInterval values must be rejected.
        foreach (var invalidMaintenance in new[]
        {
            TimeSpan.Zero,
            TimeSpan.FromSeconds(-1),
            TimeSpan.FromDays(7) + TimeSpan.FromTicks(1),
            TimeSpan.FromDays(50)
        })
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                DataProtectionCertificateLoader.LoadAndValidate(
                    new EternaDataProtectionOptions
                    {
                        ApplicationName = "Eterna.Web",
                        CertificateBase64 = cert.Base64,
                        CertificatePassword = cert.Password,
                        MaintenanceInterval = invalidMaintenance
                    },
                    isDevelopment: false));
            Assert.Contains("MaintenanceInterval", ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Startup_fails_fast_when_configured_intervals_exceed_allowed_bounds()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-StartupBounds");

        await using var overMaxMaintenanceFactory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            MaintenanceInterval = TimeSpan.FromDays(8)
        };
        var maintenanceEx = Assert.Throws<InvalidOperationException>(() => overMaxMaintenanceFactory.CreateClient());
        Assert.Contains("MaintenanceInterval", maintenanceEx.Message, StringComparison.Ordinal);

        await using var overMaxRecoveryFactory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            RecoveryRetryInterval = TimeSpan.FromMinutes(6)
        };
        var recoveryEx = Assert.Throws<InvalidOperationException>(() => overMaxRecoveryFactory.CreateClient());
        Assert.Contains("RecoveryRetryInterval", recoveryEx.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Single_unexpected_maintenance_tick_exception_marks_readiness_503_without_killing_future_maintenance()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-TickException");
        var clock = new ThrowingOnceClock(DateTimeOffset.UtcNow);
        var timeProvider = new ManualTimeProvider(clock.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository();

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            TimeProvider = timeProvider,
            MaintenanceInterval = TimeSpan.FromHours(12)
        };

        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(1, repository.Count);

        // Arm the clock to throw an unexpected exception on the next maintenance tick.
        clock.ThrowNext = true;
        timeProvider.Advance(TimeSpan.FromHours(12));

        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        await WaitUntilAsync(() => warmup.CurrentResult.Status == DataProtectionWarmupStatus.MaintenanceFailed);

        // Readiness must return 503 with maintenance_failed even though PostgreSQL ping succeeds;
        // a database ping alone must NOT clear MaintenanceFailed or trigger key generation.
        var unhealthyResponse = await client.GetAsync("/health/ready");
        var unhealthyBody = await unhealthyResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unhealthyResponse.StatusCode);
        using (var doc = JsonDocument.Parse(unhealthyBody))
        {
            Assert.Equal("unready", doc.RootElement.GetProperty("status").GetString());
            Assert.Equal("healthy", doc.RootElement.GetProperty("checks").GetProperty("database").GetString());
            Assert.Equal("maintenance_failed", doc.RootElement.GetProperty("checks").GetProperty("dataProtection").GetString());
        }
        Assert.Equal(1, repository.Count);

        // Advance to the next scheduled tick: loop must still be alive, validate safely, and restore 200 OK
        // without creating unnecessary replacement keys.
        var readsBeforeSecondTick = repository.GetCallCount;
        timeProvider.Advance(TimeSpan.FromHours(12));
        await WaitUntilAsync(() => repository.GetCallCount > readsBeforeSecondTick);
        await WaitUntilAsync(() => warmup.CurrentResult.IsHealthy);

        var recoveredResponse = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, recoveredResponse.StatusCode);
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Fatal_maintenance_timer_failure_marks_readiness_503_and_stops_cleanly_without_throwing()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-FatalTimer");
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var timeProvider = new ManualTimeProvider(clock.UtcNow);
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository();

        // Bypass startup options validation via post-configure to verify the background loop's
        // defense-in-depth guard around PeriodicTimer construction.
        var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            Clock = clock,
            TimeProvider = timeProvider,
            ConfigureAdditionalServices = services =>
            {
                services.PostConfigure<EternaDataProtectionOptions>(o =>
                {
                    o.MaintenanceInterval = TimeSpan.FromDays(60);
                });
            }
        };

        var client = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        await WaitUntilAsync(() => warmup.CurrentResult.Status == DataProtectionWarmupStatus.MaintenanceFailed);

        // Readiness must return 503 and cannot be cleared by a healthy DB ping alone.
        var response = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("maintenance_failed", doc.RootElement.GetProperty("checks").GetProperty("dataProtection").GetString());

        // Explicit safe validation via WarmUpAsync can restore healthy state without generating extra keys.
        var revalidated = await warmup.WarmUpAsync();
        Assert.True(revalidated.IsHealthy);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(1, repository.Count);

        // Host shutdown (StopAsync) must complete cleanly without rethrowing the PeriodicTimer exception.
        await factory.DisposeAsync();
    }

    [Fact]
    public async Task Maintenance_failure_preserves_undecryptable_key_ring_status()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-PreserveCorrupt");
        var probe = new StubDatabaseConnectivityProbe { IsReachable = true };
        var repository = new ControllableXmlRepository();
        repository.AddRawXml("unknown-row", "<unexpectedEntry id=\"1\" />");

        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = cert,
            DatabaseProbe = probe,
            XmlRepository = repository,
            DisableStartupWarmupHostedService = true
        };

        var client = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, (await warmup.WarmUpAsync()).Status);

        warmup.RecordMaintenanceFailure();
        Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, warmup.CurrentResult.Status);

        var response = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("undecryptable_key_ring", doc.RootElement.GetProperty("checks").GetProperty("dataProtection").GetString());
    }

    private static IHostedService MaintenanceService(HealthWebApplicationFactory factory) =>
        factory.Services.GetServices<IHostedService>()
            .Single(service => service.GetType().Name == "DataProtectionKeyStoreWarmupHostedService");

    [Fact]
    public async Task Lifecycle_failed_startup_has_no_timer_and_allows_late_stop()
    {
        var timer = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var repository = new ControllableXmlRepository();
        repository.AddRawXml("invalid", "<unexpectedEntry />");
        IHostedService? service = null;
        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = TestCertificateFactory.CreateRsaPfx("CN=Eterna-FailedStartup"),
            XmlRepository = repository,
            TimeProvider = timer,
            ConfigureAdditionalServices = services =>
            {
                // Capture the actual DI-owned service before StartAsync rejects the ring.
                // The failed factory cannot subsequently provide Services.
                var registration = services.Single(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType?.Name == "DataProtectionKeyStoreWarmupHostedService");
                services[services.IndexOf(registration)] = ServiceDescriptor.Singleton<IHostedService>(sp =>
                    service = (IHostedService)ActivatorUtilities.CreateInstance(sp, registration.ImplementationType!));
            }
        };

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("cannot be decrypted or validated", error.Message, StringComparison.Ordinal);
        Assert.NotNull(service);
        Assert.Equal(0, timer.ActiveCount);
        await service.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Lifecycle_late_stop_after_factory_disposal_is_idempotent()
    {
        var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = TestCertificateFactory.CreateRsaPfx("CN=Eterna-LateStop"),
            XmlRepository = new ControllableXmlRepository()
        };
        var service = MaintenanceService(factory);
        await factory.DisposeAsync();

        // Reproduce the losing stop caller after the other shutdown path has disposed DI.
        await service.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Lifecycle_stop_and_disposal_join_active_maintenance_or_retry(bool retry)
    {
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var timer = new ManualTimeProvider(clock.UtcNow);
        var repository = new ControllableXmlRepository { ShouldFailReads = retry };
        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = TestCertificateFactory.CreateRsaPfx("CN=Eterna-StopDuringTick"),
            XmlRepository = repository,
            Clock = clock,
            TimeProvider = timer
        };
        var service = MaintenanceService(factory);
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        Assert.Equal(retry, warmup.CurrentResult.Status == DataProtectionWarmupStatus.DatabaseUnavailable);
        repository.ShouldFailReads = false;

        // The XML repository API is synchronous. Keep the worker in the read
        // while issuing independent stop requests with different deadlines.
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var timeout = TimeSpan.FromSeconds(10);
        var timedOut = false;
        repository.OnBeforeGetAllElements = () =>
        {
            entered.TrySetResult();
            if (!release.Wait(timeout))
            {
                timedOut = true;
            }
        };
        clock.UtcNow = clock.UtcNow.AddHours(12);
        var tick = Task.Run(() => timer.Advance(TimeSpan.FromHours(12)));
        Task joined;
        try
        {
            await entered.Task.WaitAsync(timeout);
            Assert.True(warmup.IsWarmupInProgress);
            using var deadline = new CancellationTokenSource();
            var first = service.StopAsync(deadline.Token);
            var second = service.StopAsync(CancellationToken.None);
            var disposal = Assert.IsAssignableFrom<IAsyncDisposable>(service).DisposeAsync().AsTask();
            joined = Task.WhenAll(tick, second, disposal);
            deadline.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(timeout));
            Assert.False(second.IsCompleted);
            Assert.False(disposal.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        await joined.WaitAsync(timeout);
        Assert.False(timedOut);
        Assert.False(warmup.IsWarmupInProgress);
        Assert.NotEqual(DataProtectionWarmupStatus.MaintenanceFailed, warmup.CurrentResult.Status);
        Assert.Equal(0, timer.ActiveCount);
        await service.StopAsync(CancellationToken.None).WaitAsync(timeout);
    }

    [Fact]
    public async Task Lifecycle_stopping_maintenance_does_not_cancel_request_owned_recovery()
    {
        var clock = new FixedTestClock(DateTimeOffset.UtcNow);
        var repository = new ControllableXmlRepository { ShouldFailReads = true };
        await using var factory = new HealthWebApplicationFactory
        {
            PrimaryCertificate = TestCertificateFactory.CreateRsaPfx("CN=Eterna-StopDuringReadiness"),
            XmlRepository = repository,
            DatabaseProbe = new StubDatabaseConnectivityProbe { IsReachable = true },
            Clock = clock
        };
        using var client = factory.CreateClient();
        var service = MaintenanceService(factory);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var timeout = TimeSpan.FromSeconds(10);
        repository.ShouldFailReads = false;
        repository.OnBeforeGetAllElements = () =>
        {
            entered.TrySetResult();
            if (!release.Wait(timeout))
            {
                throw new TimeoutException("Readiness test did not release the repository.");
            }
        };
        clock.UtcNow = clock.UtcNow.AddSeconds(31);
        var request = Task.Run(() => client.GetAsync("/health/ready"));
        try
        {
            await entered.Task.WaitAsync(timeout);
            await service.StopAsync(CancellationToken.None).WaitAsync(timeout);
            Assert.False(request.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        using var response = await request.WaitAsync(timeout);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Lifecycle_disposal_without_stop_drains_only_its_own_timer()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Independent");
        var timer = new ManualTimeProvider(DateTimeOffset.UtcNow);
        HealthWebApplicationFactory CreateHost() => new()
        {
            PrimaryCertificate = cert,
            XmlRepository = new ControllableXmlRepository(),
            TimeProvider = timer
        };
        await using var first = CreateHost();
        await using var second = CreateHost();
        var service = MaintenanceService(first);
        var other = MaintenanceService(second);
        Assert.Equal(2, timer.ActiveCount);
        await Task.Run(Assert.IsAssignableFrom<IDisposable>(service).Dispose).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1, timer.ActiveCount);
        await service.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        await other.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(0, timer.ActiveCount);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline)
            {
                Assert.Fail("Condition was not met before timeout.");
            }

            await Task.Delay(10);
        }
    }

    private sealed class StubDatabaseConnectivityProbe : IDatabaseConnectivityProbe
    {
        private int _callCount;
        public bool IsReachable { get; set; } = true;
        public int CallCount => Volatile.Read(ref _callCount);

        public Task<bool> CanConnectAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Interlocked.Increment(ref _callCount);
            return Task.FromResult(IsReachable);
        }
    }

    private sealed class ControllableXmlRepository : IXmlRepository
    {
        private readonly Lock _lock = new();
        private readonly List<(string FriendlyName, string Xml)> _entries = [];
        private int _getCallCount;
        private int _storeCallCount;

        public bool ShouldFailReads { get; set; }
        public Action? OnBeforeGetAllElements { get; set; }
        public int GetCallCount => Volatile.Read(ref _getCallCount);
        public int StoreCallCount => Volatile.Read(ref _storeCallCount);

        public int Count
        {
            get
            {
                lock (_lock)
                {
                    return _entries.Count;
                }
            }
        }

        public IReadOnlyCollection<XElement> GetAllElements()
        {
            Interlocked.Increment(ref _getCallCount);
            OnBeforeGetAllElements?.Invoke();

            if (ShouldFailReads)
            {
                throw new InvalidOperationException("Simulated PostgreSQL outage");
            }

            lock (_lock)
            {
                return _entries.Select(entry => XElement.Parse(entry.Xml)).ToList();
            }
        }

        public void StoreElement(XElement element, string friendlyName)
        {
            Interlocked.Increment(ref _storeCallCount);
            lock (_lock)
            {
                _entries.Add((friendlyName, element.ToString(SaveOptions.DisableFormatting)));
            }
        }

        public void AddRawXml(string friendlyName, string rawXml)
        {
            lock (_lock)
            {
                _entries.Add((friendlyName, rawXml));
            }
        }
    }

    private sealed class ManualTimeProvider(DateTimeOffset startUtc) : TimeProvider
    {
        private readonly Lock _lock = new();
        private readonly List<ManualTimer> _timers = [];
        private DateTimeOffset _utcNow = startUtc;

        public int ActiveCount
        {
            get
            {
                lock (_lock)
                {
                    return _timers.Count;
                }
            }
        }

        public override DateTimeOffset GetUtcNow()
        {
            lock (_lock)
            {
                return _utcNow;
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state, dueTime, period);
            lock (_lock)
            {
                _timers.Add(timer);
            }

            return timer;
        }

        public void Advance(TimeSpan delta)
        {
            List<ManualTimer> toFire;
            lock (_lock)
            {
                _utcNow = _utcNow.Add(delta);
                toFire = _timers.Where(t => t.ShouldFire(_utcNow)).ToList();
            }

            foreach (var timer in toFire)
            {
                timer.Fire(_utcNow);
            }
        }

        private void Remove(ManualTimer timer)
        {
            lock (_lock)
            {
                _timers.Remove(timer);
            }
        }

        private sealed class ManualTimer : ITimer
        {
            private readonly ManualTimeProvider _owner;
            private readonly TimerCallback _callback;
            private readonly object? _state;
            private DateTimeOffset? _nextDue;
            private TimeSpan _period;
            private bool _disposed;

            public ManualTimer(
                ManualTimeProvider owner,
                TimerCallback callback,
                object? state,
                TimeSpan dueTime,
                TimeSpan period)
            {
                _owner = owner;
                _callback = callback;
                _state = state;
                Change(dueTime, period);
            }

            public bool ShouldFire(DateTimeOffset now) =>
                !_disposed && _nextDue.HasValue && now >= _nextDue.Value;

            public void Fire(DateTimeOffset now)
            {
                if (_disposed)
                {
                    return;
                }

                _nextDue = _period == Timeout.InfiniteTimeSpan ? null : now.Add(_period);
                _callback(_state);
            }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (_disposed)
                {
                    return false;
                }

                _period = period;
                _nextDue = dueTime == Timeout.InfiniteTimeSpan ? null : _owner.GetUtcNow().Add(dueTime);
                return true;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _owner.Remove(this);
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class ThrowingOnceClock(DateTimeOffset initialUtcNow) : IClock
    {
        private int _throwNext;

        public bool ThrowNext
        {
            get => Volatile.Read(ref _throwNext) == 1;
            set => Interlocked.Exchange(ref _throwNext, value ? 1 : 0);
        }

        public DateTimeOffset UtcNow
        {
            get
            {
                if (Interlocked.Exchange(ref _throwNext, 0) == 1)
                {
                    throw new InvalidOperationException("Simulated unexpected clock failure during maintenance.");
                }

                return initialUtcNow;
            }
        }
    }

    private sealed class HealthWebApplicationFactory : WebApplicationFactory<Program>
    {
        public string EnvironmentName { get; init; } = "Production";
        public (string Base64, string Password)? PrimaryCertificate { get; init; }
        public IDatabaseConnectivityProbe? DatabaseProbe { get; init; }
        public IXmlRepository? XmlRepository { get; init; }
        public IClock? Clock { get; init; }
        public TimeProvider? TimeProvider { get; init; }
        public TimeSpan RecoveryRetryInterval { get; init; } = TimeSpan.FromSeconds(30);
        public TimeSpan MaintenanceInterval { get; init; } = TimeSpan.FromHours(12);
        public bool DisableStartupWarmupHostedService { get; init; }
        public Action<IServiceCollection>? ConfigureAdditionalServices { get; init; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(EnvironmentName);

            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = ValidProductionConnectionString,
                ["Database:AutoInitializeInDevelopment"] = "false",
                ["DataProtection:ApplicationName"] = "Eterna.Web",
                ["DataProtection:RecoveryRetryInterval"] = RecoveryRetryInterval.ToString(),
                ["DataProtection:MaintenanceInterval"] = MaintenanceInterval.ToString(),
                ["Contact:IpHashSecret"] = "health-test-secret",
                ["PreviewAccess:Enabled"] = "false",
                ["Resend:ApiKey"] = ""
            };

            if (PrimaryCertificate.HasValue)
            {
                settings["DataProtection:CertificateBase64"] = PrimaryCertificate.Value.Base64;
                settings["DataProtection:CertificatePassword"] = PrimaryCertificate.Value.Password;
            }

            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(settings);
            });

            builder.ConfigureServices(services =>
            {
                if (DisableStartupWarmupHostedService)
                {
                    for (var i = services.Count - 1; i >= 0; i--)
                    {
                        if (services[i].ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService)
                            && string.Equals(
                                services[i].ImplementationType?.Name,
                                "DataProtectionKeyStoreWarmupHostedService",
                                StringComparison.Ordinal))
                        {
                            services.RemoveAt(i);
                        }
                    }
                }

                if (DatabaseProbe is not null)
                {
                    services.RemoveAll<IDatabaseConnectivityProbe>();
                    services.AddSingleton(DatabaseProbe);
                }

                if (XmlRepository is not null)
                {
                    services.Configure<KeyManagementOptions>(options =>
                    {
                        options.XmlRepository = XmlRepository;
                    });
                }

                if (Clock is not null)
                {
                    services.RemoveAll<IClock>();
                    services.AddSingleton(Clock);
                }

                if (TimeProvider is not null)
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton(TimeProvider);
                }

                ConfigureAdditionalServices?.Invoke(services);
            });
        }
    }
}
