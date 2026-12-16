using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using Eterna.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Options;

namespace Eterna.Web.Hosting;

public enum DataProtectionWarmupStatus
{
    NotInitialized,
    InitializedEmptyStore,
    HealthyExistingKeyRing,
    DatabaseUnavailable,
    UndecryptableKeyRing,
    MaintenanceFailed
}

public sealed record DataProtectionWarmupResult(
    DataProtectionWarmupStatus Status,
    int PersistedKeyCount,
    int ActiveDecryptableKeyCount)
{
    public bool IsHealthy =>
        Status is DataProtectionWarmupStatus.InitializedEmptyStore
            or DataProtectionWarmupStatus.HealthyExistingKeyRing;
}

public interface IDataProtectionKeyStoreWarmup
{
    DataProtectionWarmupResult CurrentResult { get; }
    bool IsWarmupInProgress { get; }

    Task<DataProtectionWarmupResult> WarmUpAsync(CancellationToken cancellationToken = default);
    Task<DataProtectionWarmupResult> TryRecoverAsync(CancellationToken cancellationToken = default);
    Task<DataProtectionWarmupResult> RunMaintenanceAsync(CancellationToken cancellationToken = default);
    void RecordMaintenanceFailure();
}

public sealed class DataProtectionKeyStoreWarmup : IDataProtectionKeyStoreWarmup, IDisposable
{
    private const string WarmupPurpose = "Eterna.DataProtection.Warmup.v1";
    private const string ProbePayload = "eterna-dp-warmup-probe";
    private const string KeyElementName = "key";
    private const string RevocationElementName = "revocation";
    private static readonly TimeSpan DefaultKeyLifetime = TimeSpan.FromDays(90);
    private static readonly TimeSpan RotationLeadTime = TimeSpan.FromDays(14);

    private readonly IOptions<KeyManagementOptions> _keyManagementOptions;
    private readonly IOptions<EternaDataProtectionOptions> _dataProtectionOptions;
    private readonly IKeyManager _keyManager;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IClock _clock;
    private readonly ILogger<DataProtectionKeyStoreWarmup> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _stateLock = new();

    private DataProtectionWarmupResult _currentResult = new(
        DataProtectionWarmupStatus.NotInitialized,
        PersistedKeyCount: 0,
        ActiveDecryptableKeyCount: 0);
    private bool _hasCompletedWarmup;
    private DateTimeOffset? _lastAttemptUtc;
    private int _warmupInProgress;

    public DataProtectionKeyStoreWarmup(
        IOptions<KeyManagementOptions> keyManagementOptions,
        IOptions<EternaDataProtectionOptions> dataProtectionOptions,
        IKeyManager keyManager,
        IDataProtectionProvider dataProtectionProvider,
        IClock clock,
        ILogger<DataProtectionKeyStoreWarmup> logger)
    {
        _keyManagementOptions = keyManagementOptions;
        _dataProtectionOptions = dataProtectionOptions;
        _keyManager = keyManager;
        _dataProtectionProvider = dataProtectionProvider;
        _clock = clock;
        _logger = logger;
    }

    public DataProtectionWarmupResult CurrentResult
    {
        get
        {
            lock (_stateLock)
            {
                if (!_hasCompletedWarmup
                    && _keyManagementOptions.Value.XmlRepository is null)
                {
                    return new DataProtectionWarmupResult(
                        DataProtectionWarmupStatus.HealthyExistingKeyRing,
                        PersistedKeyCount: 0,
                        ActiveDecryptableKeyCount: 0);
                }

                return _currentResult;
            }
        }
    }

    public bool IsWarmupInProgress => Volatile.Read(ref _warmupInProgress) == 1;

    public async Task<DataProtectionWarmupResult> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return ExecuteSerializedWarmUp(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<DataProtectionWarmupResult> TryRecoverAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_keyManagementOptions.Value.XmlRepository is null)
        {
            return Task.FromResult(CurrentResult);
        }

        var snapshot = CurrentResult;
        if (snapshot.IsHealthy
            || snapshot.Status is DataProtectionWarmupStatus.UndecryptableKeyRing
                or DataProtectionWarmupStatus.MaintenanceFailed)
        {
            return Task.FromResult(snapshot);
        }

        // Single in-flight attempt per instance: concurrent readiness requests observe current state
        // instead of queuing duplicate warm-ups.
        if (!_gate.Wait(0))
        {
            return Task.FromResult(CurrentResult);
        }

        try
        {
            snapshot = CurrentResult;
            if (snapshot.IsHealthy
                || snapshot.Status is DataProtectionWarmupStatus.UndecryptableKeyRing
                    or DataProtectionWarmupStatus.MaintenanceFailed)
            {
                return Task.FromResult(snapshot);
            }

            if (IsWithinRetryCooldown())
            {
                return Task.FromResult(snapshot);
            }

            return Task.FromResult(ExecuteSerializedWarmUp(cancellationToken));
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<DataProtectionWarmupResult> RunMaintenanceAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_keyManagementOptions.Value.XmlRepository is null)
        {
            return Task.FromResult(CurrentResult);
        }

        var snapshot = CurrentResult;
        if (snapshot.Status == DataProtectionWarmupStatus.UndecryptableKeyRing)
        {
            return Task.FromResult(snapshot);
        }

        // Share the exact same serialization gate with startup warm-up and readiness recovery;
        // never overlap with an in-flight recovery or warm-up.
        if (!_gate.Wait(0))
        {
            return Task.FromResult(CurrentResult);
        }

        try
        {
            snapshot = CurrentResult;
            if (snapshot.Status == DataProtectionWarmupStatus.UndecryptableKeyRing)
            {
                return Task.FromResult(snapshot);
            }

            if (snapshot.Status == DataProtectionWarmupStatus.DatabaseUnavailable && IsWithinRetryCooldown())
            {
                return Task.FromResult(snapshot);
            }

            return Task.FromResult(ExecuteSerializedWarmUp(cancellationToken));
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool IsWithinRetryCooldown()
    {
        var retryInterval = _dataProtectionOptions.Value.RecoveryRetryInterval;
        return _lastAttemptUtc.HasValue && (_clock.UtcNow - _lastAttemptUtc.Value) < retryInterval;
    }

    private DataProtectionWarmupResult ExecuteSerializedWarmUp(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Interlocked.Exchange(ref _warmupInProgress, 1);
        try
        {
            var result = ExecuteWarmUpCore(cancellationToken);
            _lastAttemptUtc = _clock.UtcNow;
            RecordResult(result);
            return CurrentResult;
        }
        finally
        {
            Interlocked.Exchange(ref _warmupInProgress, 0);
        }
    }

    public void RecordMaintenanceFailure()
    {
        lock (_stateLock)
        {
            // Never downgrade key-ring corruption to a generic maintenance failure.
            if (_currentResult.Status == DataProtectionWarmupStatus.UndecryptableKeyRing)
            {
                _hasCompletedWarmup = true;
                return;
            }

            _currentResult = new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.MaintenanceFailed,
                PersistedKeyCount: _currentResult.PersistedKeyCount,
                ActiveDecryptableKeyCount: _currentResult.ActiveDecryptableKeyCount);
            _hasCompletedWarmup = true;
        }
    }

    private void RecordResult(DataProtectionWarmupResult candidate)
    {
        lock (_stateLock)
        {
            // Preserve corruption status if a subsequent attempt fails due to a transient database outage.
            if (_currentResult.Status == DataProtectionWarmupStatus.UndecryptableKeyRing
                && candidate.Status == DataProtectionWarmupStatus.DatabaseUnavailable)
            {
                _hasCompletedWarmup = true;
                return;
            }

            _currentResult = candidate;
            _hasCompletedWarmup = true;
        }
    }

    private DataProtectionWarmupResult ExecuteWarmUpCore(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var xmlRepository = _keyManagementOptions.Value.XmlRepository;
        if (xmlRepository is null)
        {
            VerifyProtectorRoundTrip();
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.HealthyExistingKeyRing,
                PersistedKeyCount: 0,
                ActiveDecryptableKeyCount: 0);
        }

        IReadOnlyCollection<XElement> elements;
        try
        {
            elements = xmlRepository.GetAllElements();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (XmlException exception)
        {
            _logger.LogError(
                "Data Protection key store contains malformed XML ({ExceptionType}). Refusing to treat store as empty.",
                exception.GetType().Name);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.UndecryptableKeyRing,
                PersistedKeyCount: 0,
                ActiveDecryptableKeyCount: 0);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                "Data Protection key store could not be read ({ExceptionType}).",
                exception.GetType().Name);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.DatabaseUnavailable,
                PersistedKeyCount: 0,
                ActiveDecryptableKeyCount: 0);
        }

        // Only a genuinely empty repository (0 total elements) may be initialized as a new store.
        if (elements.Count == 0)
        {
            return InitializeEmptyStore(xmlRepository, cancellationToken);
        }

        var persistedKeyElements = new List<XElement>();
        var unknownElementCount = 0;

        foreach (var element in elements)
        {
            if (string.Equals(element.Name.LocalName, KeyElementName, StringComparison.Ordinal))
            {
                persistedKeyElements.Add(element);
            }
            else if (string.Equals(element.Name.LocalName, RevocationElementName, StringComparison.Ordinal))
            {
                // Legitimate ASP.NET Core revocation records are preserved without failing validation.
            }
            else
            {
                unknownElementCount++;
            }
        }

        if (unknownElementCount > 0)
        {
            _logger.LogError(
                "Data Protection key store contains {UnknownElementCount} unrecognized XML element(s). Refusing to initialize or replace the key ring.",
                unknownElementCount);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.UndecryptableKeyRing,
                PersistedKeyCount: persistedKeyElements.Count,
                ActiveDecryptableKeyCount: 0);
        }

        if (persistedKeyElements.Count == 0)
        {
            _logger.LogError(
                "Data Protection key store is non-empty ({TotalElementCount} element(s)) but contains no key records. Refusing to treat store as empty.",
                elements.Count);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.UndecryptableKeyRing,
                PersistedKeyCount: 0,
                ActiveDecryptableKeyCount: 0);
        }

        return VerifyExistingKeyRing(persistedKeyElements, cancellationToken);
    }

    private DataProtectionWarmupResult InitializeEmptyStore(
        Microsoft.AspNetCore.DataProtection.Repositories.IXmlRepository xmlRepository,
        CancellationToken cancellationToken)
    {
        try
        {
            var now = _clock.UtcNow;
            _keyManager.CreateNewKey(now, now.Add(DefaultKeyLifetime));

            VerifyProtectorRoundTrip();

            var persistedAfterInit = xmlRepository
                .GetAllElements()
                .Count(element => string.Equals(element.Name.LocalName, KeyElementName, StringComparison.Ordinal));

            if (persistedAfterInit == 0)
            {
                _logger.LogError("Data Protection warm-up completed without persisting an initial key.");
                return new DataProtectionWarmupResult(
                    DataProtectionWarmupStatus.DatabaseUnavailable,
                    PersistedKeyCount: 0,
                    ActiveDecryptableKeyCount: 0);
            }

            _logger.LogInformation(
                "Initialized empty Data Protection key store with {PersistedKeyCount} key(s).",
                persistedAfterInit);

            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.InitializedEmptyStore,
                PersistedKeyCount: persistedAfterInit,
                ActiveDecryptableKeyCount: 1);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (CryptographicException exception)
        {
            _logger.LogError(
                "Data Protection initial key verification failed ({ExceptionType}).",
                exception.GetType().Name);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.UndecryptableKeyRing,
                PersistedKeyCount: 0,
                ActiveDecryptableKeyCount: 0);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                "Data Protection initial key persistence failed ({ExceptionType}).",
                exception.GetType().Name);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.DatabaseUnavailable,
                PersistedKeyCount: 0,
                ActiveDecryptableKeyCount: 0);
        }
    }

    private DataProtectionWarmupResult VerifyExistingKeyRing(
        IReadOnlyList<XElement> persistedKeyElements,
        CancellationToken cancellationToken)
    {
        IReadOnlyCollection<IKey> keys;
        try
        {
            keys = _keyManager.GetAllKeys();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is XmlException or CryptographicException)
        {
            _logger.LogError(
                "Data Protection key ring failed XML/cryptographic parsing ({ExceptionType}).",
                exception.GetType().Name);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.UndecryptableKeyRing,
                PersistedKeyCount: persistedKeyElements.Count,
                ActiveDecryptableKeyCount: 0);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                "Data Protection key ring could not be loaded ({ExceptionType}).",
                exception.GetType().Name);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.DatabaseUnavailable,
                PersistedKeyCount: persistedKeyElements.Count,
                ActiveDecryptableKeyCount: 0);
        }

        var now = _clock.UtcNow;
        var keysById = new Dictionary<Guid, IKey>(keys.Count);
        foreach (var key in keys)
        {
            if (!keysById.TryAdd(key.KeyId, key))
            {
                _logger.LogError(
                    "Existing Data Protection key ring contains duplicate key identifiers. Refusing to silently replace the key ring.");
                return new DataProtectionWarmupResult(
                    DataProtectionWarmupStatus.UndecryptableKeyRing,
                    PersistedKeyCount: persistedKeyElements.Count,
                    ActiveDecryptableKeyCount: 0);
            }
        }

        var activeDecryptableCount = 0;
        var failedKeyCount = 0;
        DateTimeOffset? latestActiveExpiration = null;

        // Fail closed: every persisted key (active, expired, or revoked) must have a valid ID,
        // match an IKey returned by IKeyManager, and materialize/decrypt cleanly.
        foreach (var element in persistedKeyElements)
        {
            var hasKeyId = Guid.TryParse(element.Attribute("id")?.Value, out var keyId);
            if (!hasKeyId || !keysById.TryGetValue(keyId, out var key))
            {
                failedKeyCount++;
                continue;
            }

            if (!TryVerifyKeyDecryptable(key))
            {
                failedKeyCount++;
                continue;
            }

            var isCurrentlyActive = !key.IsRevoked
                && key.ActivationDate <= now
                && key.ExpirationDate > now;

            if (isCurrentlyActive)
            {
                activeDecryptableCount++;
                if (latestActiveExpiration is null || key.ExpirationDate > latestActiveExpiration.Value)
                {
                    latestActiveExpiration = key.ExpirationDate;
                }
            }
        }

        if (failedKeyCount > 0)
        {
            _logger.LogError(
                "Existing Data Protection key ring ({PersistedKeyCount} persisted key(s), {FailedKeyCount} unreadable/undecryptable) failed validation. Refusing to silently replace the key ring.",
                persistedKeyElements.Count,
                failedKeyCount);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.UndecryptableKeyRing,
                PersistedKeyCount: persistedKeyElements.Count,
                ActiveDecryptableKeyCount: activeDecryptableCount);
        }

        var persistedCount = persistedKeyElements.Count;

        // Only rotate when every persisted key is verified decryptable and no currently active key
        // has more than RotationLeadTime (14 days) remaining.
        if (activeDecryptableCount == 0
            || (latestActiveExpiration.HasValue && latestActiveExpiration.Value <= now.Add(RotationLeadTime)))
        {
            try
            {
                _keyManager.CreateNewKey(now, now.Add(DefaultKeyLifetime));
                persistedCount++;
                activeDecryptableCount++;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "Data Protection key rotation failed ({ExceptionType}).",
                    exception.GetType().Name);
                return new DataProtectionWarmupResult(
                    DataProtectionWarmupStatus.DatabaseUnavailable,
                    PersistedKeyCount: persistedKeyElements.Count,
                    ActiveDecryptableKeyCount: activeDecryptableCount);
            }
        }

        try
        {
            VerifyProtectorRoundTrip();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is CryptographicException or XmlException or InvalidOperationException)
        {
            _logger.LogError(
                "Data Protection protect/unprotect verification failed ({ExceptionType}).",
                exception.GetType().Name);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.UndecryptableKeyRing,
                PersistedKeyCount: persistedCount,
                ActiveDecryptableKeyCount: activeDecryptableCount);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                "Data Protection protect/unprotect verification encountered a store failure ({ExceptionType}).",
                exception.GetType().Name);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.DatabaseUnavailable,
                PersistedKeyCount: persistedCount,
                ActiveDecryptableKeyCount: activeDecryptableCount);
        }

        return new DataProtectionWarmupResult(
            DataProtectionWarmupStatus.HealthyExistingKeyRing,
            PersistedKeyCount: persistedCount,
            ActiveDecryptableKeyCount: activeDecryptableCount);
    }

    private static bool TryVerifyKeyDecryptable(IKey key)
    {
        try
        {
            var encryptor = key.CreateEncryptor();
            return encryptor is not null;
        }
        catch
        {
            return false;
        }
    }

    private void VerifyProtectorRoundTrip()
    {
        var protector = _dataProtectionProvider.CreateProtector(WarmupPurpose);
        var protectedPayload = protector.Protect(ProbePayload);
        var roundTripped = protector.Unprotect(protectedPayload);

        if (!string.Equals(roundTripped, ProbePayload, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Data Protection round-trip verification failed.");
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
    }
}

internal sealed class DataProtectionKeyStoreWarmupHostedService(
    IDataProtectionKeyStoreWarmup warmup,
    IOptions<EternaDataProtectionOptions> options,
    TimeProvider timeProvider,
    IHostEnvironment environment,
    ILogger<DataProtectionKeyStoreWarmupHostedService> logger) : IHostedService, IDisposable, IAsyncDisposable
{
    private readonly Lock _lifecycleLock = new();
    private readonly CancellationTokenSource _maintenanceCts = new();
    private Task _maintenanceTask = Task.CompletedTask;
    private Task? _shutdown;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var result = await warmup.WarmUpAsync(cancellationToken);

        if (result.Status == DataProtectionWarmupStatus.UndecryptableKeyRing)
        {
            throw new InvalidOperationException(
                "Existing Data Protection key ring cannot be decrypted or validated with the configured certificate(s).");
        }

        if (result.Status == DataProtectionWarmupStatus.DatabaseUnavailable)
        {
            if (environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    "Data Protection key store could not be read in Development. Ensure PostgreSQL is running and apply the DataProtectionKeyContext migration (dotnet ef database update --context DataProtectionKeyContext --project src/Eterna.Infrastructure --startup-project src/Eterna.Web), or enable Database:AutoInitializeInDevelopment.");
            }

            logger.LogError(
                "Data Protection key store was unavailable during startup. Key generation remains disabled and no ephemeral fallback was used.");
        }

        lock (_lifecycleLock)
        {
            if (_shutdown is null)
            {
                _maintenanceTask = RunMaintenanceLoopAsync(_maintenanceCts.Token);
            }
        }
    }

    // Each caller can bound its own wait. DI disposal still joins the same work
    // before releasing the warmup gate and the certificate bundle.
    public Task StopAsync(CancellationToken cancellationToken) =>
        ShutdownAsync().WaitAsync(cancellationToken);

    public ValueTask DisposeAsync() => new(ShutdownAsync());

    public void Dispose() => ShutdownAsync().GetAwaiter().GetResult();

    private Task ShutdownAsync()
    {
        lock (_lifecycleLock)
        {
            return _shutdown ??= StopMaintenanceAsync();
        }
    }

    private async Task StopMaintenanceAsync()
    {
        using (_maintenanceCts)
        {
            await Task.WhenAll(_maintenanceCts.CancelAsync(), _maintenanceTask).ConfigureAwait(false);
        }
    }

    private async Task RunMaintenanceLoopAsync(CancellationToken stoppingToken)
    {
        try
        {
            var interval = options.Value.MaintenanceInterval;
            using var timer = new PeriodicTimer(interval, timeProvider);

            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    var result = await warmup.RunMaintenanceAsync(stoppingToken).ConfigureAwait(false);
                    if (!result.IsHealthy)
                    {
                        logger.LogWarning(
                            "Periodic Data Protection maintenance reported unhealthy status: {Status}.",
                            result.Status);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    warmup.RecordMaintenanceFailure();
                    logger.LogError(
                        "Periodic Data Protection maintenance tick failed unexpectedly ({ExceptionType}). Readiness marked unhealthy; maintenance will retry on the next scheduled interval.",
                        exception.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Clean shutdown; do not treat cancellation as a maintenance failure.
        }
        catch (Exception exception)
        {
            warmup.RecordMaintenanceFailure();
            logger.LogError(
                "Periodic Data Protection maintenance loop terminated unexpectedly ({ExceptionType}). Readiness marked unhealthy.",
                exception.GetType().Name);
        }
    }
}
