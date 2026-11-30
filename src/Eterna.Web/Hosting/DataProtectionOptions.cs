namespace Eterna.Web.Hosting;

public sealed class EternaDataProtectionOptions
{
    public const string SectionName = "DataProtection";
    public const string DefaultApplicationName = "Eterna.Web";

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
}

public sealed class DataProtectionCertificateEntry
{
    public string? CertificateBase64 { get; set; }
    public string? CertificatePassword { get; set; }
}
