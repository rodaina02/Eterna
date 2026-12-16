namespace Eterna.Web.Hosting;

public sealed class EternaDataProtectionOptions
{
    public const string SectionName = "DataProtection";
    public const string DefaultApplicationName = "Eterna.Web";
    public static readonly TimeSpan DefaultRecoveryRetryInterval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MaxRecoveryRetryInterval = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan DefaultMaintenanceInterval = TimeSpan.FromHours(12);
    public static readonly TimeSpan MaxMaintenanceInterval = TimeSpan.FromDays(7);

    public string ApplicationName { get; set; } = DefaultApplicationName;

    /// <summary>
    /// Allows Development to opt into database key persistence.
    /// Staging and Production always persist keys to PostgreSQL regardless of this flag.
    /// </summary>
    public bool PersistKeysToDatabaseInDevelopment { get; set; }

    /// <summary>
    /// Base64-encoded PKCS#12 (.pfx) certificate with an accessible RSA private key (>= 2048-bit).
    /// Required in Staging and Production; never hardcode or commit certificate material.
    /// </summary>
    public string? CertificateBase64 { get; set; }

    /// <summary>
    /// Optional password protecting the primary PKCS#12 certificate.
    /// </summary>
    public string? CertificatePassword { get; set; }

    /// <summary>
    /// Previous certificates retained to decrypt existing keys during certificate rotation.
    /// </summary>
    public List<DataProtectionCertificateEntry> PreviousCertificates { get; set; } = [];

    /// <summary>
    /// Minimum interval between controlled Data Protection recovery attempts while the key store
    /// is unavailable. Prevents tight retry loops under frequent readiness probes.
    /// Must be greater than zero and no more than 5 minutes.
    /// </summary>
    public TimeSpan RecoveryRetryInterval { get; set; } = DefaultRecoveryRetryInterval;

    /// <summary>
    /// Interval between periodic Data Protection maintenance warm-ups on long-running instances
    /// to maintain the 90-day key lifetime / 14-day proactive rotation policy.
    /// Must be greater than zero and no more than 7 days.
    /// </summary>
    public TimeSpan MaintenanceInterval { get; set; } = DefaultMaintenanceInterval;
}

public sealed class DataProtectionCertificateEntry
{
    public string? CertificateBase64 { get; set; }
    public string? CertificatePassword { get; set; }
}
