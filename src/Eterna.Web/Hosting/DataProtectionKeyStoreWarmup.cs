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
    InitializedEmptyStore,
    HealthyExistingKeyRing,
    DatabaseUnavailable,
    UndecryptableKeyRing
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
    Task<DataProtectionWarmupResult> WarmUpAsync(CancellationToken cancellationToken = default);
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
    private readonly IKeyManager _keyManager;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IClock _clock;
    private readonly ILogger<DataProtectionKeyStoreWarmup> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DataProtectionKeyStoreWarmup(
        IOptions<KeyManagementOptions> keyManagementOptions,
        IKeyManager keyManager,
        IDataProtectionProvider dataProtectionProvider,
        IClock clock,
        ILogger<DataProtectionKeyStoreWarmup> logger)
    {
        _keyManagementOptions = keyManagementOptions;
        _keyManager = keyManager;
        _dataProtectionProvider = dataProtectionProvider;
        _clock = clock;
        _logger = logger;
    }

    public async Task<DataProtectionWarmupResult> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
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
        finally
        {
            _gate.Release();
        }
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
        catch (Exception exception)
        {
            _logger.LogError(
                "Data Protection protect/unprotect verification failed ({ExceptionType}).",
                exception.GetType().Name);
            return new DataProtectionWarmupResult(
                DataProtectionWarmupStatus.UndecryptableKeyRing,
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
    IHostEnvironment environment,
    ILogger<DataProtectionKeyStoreWarmupHostedService> logger) : IHostedService
{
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
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
