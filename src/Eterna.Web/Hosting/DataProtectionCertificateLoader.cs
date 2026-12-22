using System.Security.Cryptography.X509Certificates;

namespace Eterna.Web.Hosting;

public sealed class DataProtectionCertificateBundle : IDisposable
{
    private readonly List<X509Certificate2> _allCertificates;
    private bool _disposed;

    public DataProtectionCertificateBundle(
        X509Certificate2? primaryCertificate,
        IReadOnlyList<X509Certificate2> previousCertificates)
    {
        PrimaryCertificate = primaryCertificate;
        PreviousCertificates = previousCertificates;

        _allCertificates = [];
        if (primaryCertificate is not null)
        {
            _allCertificates.Add(primaryCertificate);
        }

        _allCertificates.AddRange(previousCertificates);
    }

    public X509Certificate2? PrimaryCertificate { get; }
    public IReadOnlyList<X509Certificate2> PreviousCertificates { get; }
    public IReadOnlyList<X509Certificate2> AllDecryptionCertificates => _allCertificates;
    public bool IsDisposed => _disposed;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var certificate in _allCertificates)
        {
            certificate.Dispose();
        }
    }
}

public static class DataProtectionCertificateLoader
{
    public const int MinimumRsaKeySizeBits = 2048;

    public static DataProtectionCertificateBundle LoadAndValidate(
        EternaDataProtectionOptions options,
        bool isDevelopment,
        DateTimeOffset? utcNow = null,
        Action<string>? importDiagnostic = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.ApplicationName))
        {
            throw new InvalidOperationException(
                "DataProtection:ApplicationName must be configured.");
        }

        if (options.RecoveryRetryInterval <= TimeSpan.Zero
            || options.RecoveryRetryInterval > EternaDataProtectionOptions.MaxRecoveryRetryInterval)
        {
            throw new InvalidOperationException(
                $"DataProtection:RecoveryRetryInterval must be greater than zero and no more than {EternaDataProtectionOptions.MaxRecoveryRetryInterval.TotalMinutes:0} minutes.");
        }

        if (options.MaintenanceInterval <= TimeSpan.Zero
            || options.MaintenanceInterval > EternaDataProtectionOptions.MaxMaintenanceInterval)
        {
            throw new InvalidOperationException(
                $"DataProtection:MaintenanceInterval must be greater than zero and no more than {EternaDataProtectionOptions.MaxMaintenanceInterval.TotalDays:0} days.");
        }

        var now = (utcNow ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var hasPrimary = !string.IsNullOrWhiteSpace(options.CertificateBase64);
        var requirePrimary = !isDevelopment || options.PersistKeysToDatabaseInDevelopment;

        if (requirePrimary && !hasPrimary)
        {
            var reason = isDevelopment
                ? "DataProtection:CertificateBase64 is required when DataProtection:PersistKeysToDatabaseInDevelopment is enabled."
                : "DataProtection:CertificateBase64 is required outside Development.";
            throw new InvalidOperationException(reason);
        }

        if (isDevelopment && !hasPrimary && !string.IsNullOrWhiteSpace(options.CertificatePassword))
        {
            throw new InvalidOperationException(
                "DataProtection:CertificatePassword cannot be set without DataProtection:CertificateBase64.");
        }

        X509Certificate2? primary = null;
        var previous = new List<X509Certificate2>();

        try
        {
            if (hasPrimary)
            {
                primary = LoadCertificate(
                    options.CertificateBase64!,
                    options.CertificatePassword,
                    label: "primary",
                    requireCurrentlyValid: true,
                    now: now,
                    importDiagnostic: importDiagnostic);
            }

            for (var i = 0; i < (options.PreviousCertificates?.Count ?? 0); i++)
            {
                var entry = options.PreviousCertificates![i];
                if (entry is null)
                {
                    continue;
                }

                var hasPreviousBase64 = !string.IsNullOrWhiteSpace(entry.CertificateBase64);
                var hasPreviousPassword = !string.IsNullOrWhiteSpace(entry.CertificatePassword);

                if (!hasPreviousBase64 && !hasPreviousPassword)
                {
                    continue;
                }

                if (!hasPreviousBase64)
                {
                    throw new InvalidOperationException(
                        $"DataProtection:PreviousCertificates[{i}] is missing CertificateBase64.");
                }

                var previousCert = LoadCertificate(
                    entry.CertificateBase64!,
                    entry.CertificatePassword,
                    label: $"previous[{i}]",
                    requireCurrentlyValid: false,
                    now: now,
                    importDiagnostic: importDiagnostic);

                previous.Add(previousCert);
            }

            return new DataProtectionCertificateBundle(primary, previous);
        }
        catch
        {
            primary?.Dispose();
            foreach (var certificate in previous)
            {
                certificate.Dispose();
            }

            throw;
        }
    }

    private static X509Certificate2 LoadCertificate(
        string base64,
        string? password,
        string label,
        bool requireCurrentlyValid,
        DateTimeOffset now,
        Action<string>? importDiagnostic)
    {
        byte[] rawBytes;
        try
        {
            rawBytes = Convert.FromBase64String(base64.Trim());
        }
        catch (FormatException)
        {
            throw new InvalidOperationException(
                $"DataProtection {label} certificate is not valid Base64.");
        }

        if (rawBytes.Length == 0)
        {
            throw new InvalidOperationException(
                $"DataProtection {label} certificate is empty.");
        }

        X509Certificate2 certificate;
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12(
                rawBytes,
                password,
                X509KeyStorageFlags.MachineKeySet | X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (Exception exception)
        {
            (importDiagnostic ?? Console.Error.WriteLine)(
                $"DataProtection certificate import failed: stage=pkcs12_import; type={exception.GetType().Name}; hresult=0x{unchecked((uint)exception.HResult):X8}");
            throw new InvalidOperationException(
                $"DataProtection {label} certificate could not be loaded.");
        }

        try
        {
            if (!certificate.HasPrivateKey)
            {
                throw new InvalidOperationException(
                    $"DataProtection {label} certificate must contain an accessible private key.");
            }

            using var rsa = certificate.GetRSAPrivateKey();
            if (rsa is null)
            {
                throw new InvalidOperationException(
                    $"DataProtection {label} certificate must contain an accessible RSA private key.");
            }

            if (rsa.KeySize < MinimumRsaKeySizeBits)
            {
                throw new InvalidOperationException(
                    $"DataProtection {label} certificate must use an RSA key size of at least {MinimumRsaKeySizeBits} bits.");
            }

            if (requireCurrentlyValid)
            {
                var notBeforeUtc = certificate.NotBefore.ToUniversalTime();
                var notAfterUtc = certificate.NotAfter.ToUniversalTime();

                if (now < notBeforeUtc)
                {
                    throw new InvalidOperationException(
                        $"DataProtection {label} certificate is not yet valid.");
                }

                if (now >= notAfterUtc)
                {
                    throw new InvalidOperationException(
                        $"DataProtection {label} certificate is expired.");
                }
            }

            return certificate;
        }
        catch
        {
            certificate.Dispose();
            throw;
        }
    }
}
