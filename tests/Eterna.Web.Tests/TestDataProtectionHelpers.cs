using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Eterna.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection.Repositories;

namespace Eterna.Web.Tests;

internal static class TestCertificateFactory
{
    public static (string Base64, string Password) CreateRsaPfx(
        string subjectName = "CN=Eterna-Test-DP",
        int keySizeBits = 2048,
        DateTimeOffset? notBefore = null,
        DateTimeOffset? notAfter = null,
        string password = "test-cert-password-123")
    {
        using var rsa = RSA.Create(keySizeBits);
        var request = new CertificateRequest(
            subjectName,
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        var start = notBefore ?? DateTimeOffset.UtcNow.AddDays(-1);
        var end = notAfter ?? DateTimeOffset.UtcNow.AddYears(1);

        using var cert = request.CreateSelfSigned(start, end);
        var pfxBytes = cert.Export(X509ContentType.Pfx, password);
        return (Convert.ToBase64String(pfxBytes), password);
    }

    public static (string Base64, string Password) CreateEcdsaPfx(string password = "test-ecdsa-password")
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(
            "CN=Eterna-Test-ECDSA",
            ecdsa,
            HashAlgorithmName.SHA256);

        using var cert = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(1));

        var pfxBytes = cert.Export(X509ContentType.Pfx, password);
        return (Convert.ToBase64String(pfxBytes), password);
    }

    public static (string Base64, string Password) CreatePublicOnlyPkcs12(string password = "public-only-password")
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=Eterna-Test-PublicOnly",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        using var certWithPrivateKey = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(1));

        using var publicOnlyCert = X509CertificateLoader.LoadCertificate(
            certWithPrivateKey.Export(X509ContentType.Cert));

        var pfxBytes = publicOnlyCert.Export(X509ContentType.Pkcs12, password);
        return (Convert.ToBase64String(pfxBytes), password);
    }
}

internal sealed class InMemoryXmlRepository : IXmlRepository
{
    private readonly Lock _lock = new();
    private readonly List<(string FriendlyName, string Xml)> _entries = [];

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

    public IReadOnlyList<string> RawXmlEntries
    {
        get
        {
            lock (_lock)
            {
                return _entries.Select(entry => entry.Xml).ToList();
            }
        }
    }

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        lock (_lock)
        {
            return _entries
                .Select(entry => XElement.Parse(entry.Xml))
                .ToList();
        }
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        ArgumentNullException.ThrowIfNull(element);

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

internal sealed class FixedTestClock(DateTimeOffset utcNow) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;
}

internal sealed class ThrowingXmlRepository(Exception exceptionToThrow) : IXmlRepository
{
    public int StoreCallCount { get; private set; }

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        throw exceptionToThrow;
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        StoreCallCount++;
        throw exceptionToThrow;
    }
}
