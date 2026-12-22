using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Eterna.Application.Abstractions;
using Eterna.Infrastructure.Persistence;
using Eterna.Web.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Eterna.Web.Tests;

public sealed class DataProtectionTests
{
    private const string ValidProductionConnectionString =
        "Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app.proj;Password=test-only;SSL Mode=Require;Pooling=true;Maximum Pool Size=5;Minimum Pool Size=0";

    [Fact]
    public void CertificateLoader_loads_valid_primary_and_expired_previous_certificates()
    {
        var primary = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Primary-V2");
        var expiredPrevious = TestCertificateFactory.CreateRsaPfx(
            "CN=Eterna-Previous-V1",
            notBefore: DateTimeOffset.UtcNow.AddYears(-2),
            notAfter: DateTimeOffset.UtcNow.AddDays(-5),
            password: "old-cert-password");

        var options = new EternaDataProtectionOptions
        {
            ApplicationName = "Eterna.Web",
            CertificateBase64 = primary.Base64,
            CertificatePassword = primary.Password,
            PreviousCertificates =
            [
                new DataProtectionCertificateEntry
                {
                    CertificateBase64 = expiredPrevious.Base64,
                    CertificatePassword = expiredPrevious.Password
                }
            ]
        };

        var diagnostics = new List<string>();
        using var bundle = DataProtectionCertificateLoader.LoadAndValidate(
            options, isDevelopment: false, importDiagnostic: diagnostics.Add);

        Assert.NotNull(bundle.PrimaryCertificate);
        Assert.True(bundle.PrimaryCertificate!.HasPrivateKey);
        using (var privateKey = bundle.PrimaryCertificate.GetRSAPrivateKey())
        {
            Assert.NotNull(privateKey);
            if (OperatingSystem.IsWindows() && privateKey is RSACng cngKey)
            {
                Assert.True(cngKey.Key.IsEphemeral);
            }

            if (OperatingSystem.IsWindows() && privateKey is RSACryptoServiceProvider cspKey)
            {
                Assert.False(cspKey.PersistKeyInCsp);
            }
        }
        Assert.Single(bundle.PreviousCertificates);
        Assert.Equal(2, bundle.AllDecryptionCertificates.Count);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void CertificateLoader_rejects_missing_primary_certificate_outside_development()
    {
        var options = new EternaDataProtectionOptions
        {
            ApplicationName = "Eterna.Web",
            CertificateBase64 = null
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(options, isDevelopment: false));

        Assert.Contains("CertificateBase64", exception.Message, StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void CertificateLoader_rejects_invalid_base64_without_leaking_secret_material()
    {
        var options = new EternaDataProtectionOptions
        {
            ApplicationName = "Eterna.Web",
            CertificateBase64 = "!!!not-valid-base64-secret-material!!!",
            CertificatePassword = "ultra-secret-cert-password"
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(options, isDevelopment: false));

        Assert.Contains("not valid Base64", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("not-valid-base64-secret-material", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("ultra-secret-cert-password", exception.ToString(), StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void CertificateLoader_rejects_wrong_password_without_leaking_password_or_cert()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-WrongPass", password: "correct-password-999");

        var options = new EternaDataProtectionOptions
        {
            ApplicationName = "Eterna.Web",
            CertificateBase64 = cert.Base64,
            CertificatePassword = "wrong-password-secret-888"
        };

        var diagnostics = new List<string>();
        var exception = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(
                options, isDevelopment: false, importDiagnostic: diagnostics.Add));

        Assert.Contains("could not be loaded", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("wrong-password-secret-888", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(cert.Base64[..20], exception.ToString(), StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
        AssertSanitizedImportDiagnostic(Assert.Single(diagnostics), options.CertificatePassword!, cert.Base64);
    }

    [Fact]
    public void CertificateLoader_rejects_corrupted_pfx_with_sanitized_import_diagnostic()
    {
        const string password = "synthetic-corrupt-pfx-password";
        var corruptedBase64 = Convert.ToBase64String([0x01, 0x02, 0x03, 0x04]);
        var options = new EternaDataProtectionOptions
        {
            ApplicationName = "Eterna.Web",
            CertificateBase64 = corruptedBase64,
            CertificatePassword = password
        };

        var diagnostics = new List<string>();
        var exception = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(
                options, isDevelopment: false, importDiagnostic: diagnostics.Add));

        Assert.Equal("DataProtection primary certificate could not be loaded.", exception.Message);
        Assert.Null(exception.InnerException);
        AssertSanitizedImportDiagnostic(Assert.Single(diagnostics), password, corruptedBase64);
    }

    private static void AssertSanitizedImportDiagnostic(string diagnostic, string password, string base64)
    {
        Assert.Matches(
            @"^DataProtection certificate import failed: stage=pkcs12_import; type=[A-Za-z][A-Za-z0-9]*; hresult=0x[0-9A-F]{8}$",
            diagnostic);
        Assert.DoesNotContain(password, diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain(base64, diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void CertificateLoader_rejects_expired_and_not_yet_valid_primary_certificates()
    {
        var expired = TestCertificateFactory.CreateRsaPfx(
            "CN=Eterna-Expired",
            notBefore: DateTimeOffset.UtcNow.AddYears(-2),
            notAfter: DateTimeOffset.UtcNow.AddMinutes(-1));

        var expiredEx = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(
                new EternaDataProtectionOptions
                {
                    ApplicationName = "Eterna.Web",
                    CertificateBase64 = expired.Base64,
                    CertificatePassword = expired.Password
                },
                isDevelopment: false));
        Assert.Contains("expired", expiredEx.Message, StringComparison.OrdinalIgnoreCase);

        var future = TestCertificateFactory.CreateRsaPfx(
            "CN=Eterna-Future",
            notBefore: DateTimeOffset.UtcNow.AddDays(5),
            notAfter: DateTimeOffset.UtcNow.AddYears(1));

        var futureEx = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(
                new EternaDataProtectionOptions
                {
                    ApplicationName = "Eterna.Web",
                    CertificateBase64 = future.Base64,
                    CertificatePassword = future.Password
                },
                isDevelopment: false));
        Assert.Contains("not yet valid", futureEx.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CertificateLoader_rejects_public_only_and_non_rsa_certificates()
    {
        var publicOnly = TestCertificateFactory.CreatePublicOnlyPkcs12();
        var publicOnlyEx = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(
                new EternaDataProtectionOptions
                {
                    ApplicationName = "Eterna.Web",
                    CertificateBase64 = publicOnly.Base64,
                    CertificatePassword = publicOnly.Password
                },
                isDevelopment: false));
        Assert.Contains("private key", publicOnlyEx.Message, StringComparison.OrdinalIgnoreCase);

        var ecdsa = TestCertificateFactory.CreateEcdsaPfx();
        var ecdsaEx = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(
                new EternaDataProtectionOptions
                {
                    ApplicationName = "Eterna.Web",
                    CertificateBase64 = ecdsa.Base64,
                    CertificatePassword = ecdsa.Password
                },
                isDevelopment: false));
        Assert.Contains("RSA private key", ecdsaEx.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Non_development_startup_fails_fast_when_certificate_is_missing_or_expired(string environment)
    {
        await using var missingFactory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = environment,
            PrimaryCertificate = null
        };
        var missingEx = Assert.Throws<InvalidOperationException>(() => missingFactory.CreateClient());
        Assert.Contains("CertificateBase64", missingEx.Message, StringComparison.Ordinal);

        var expired = TestCertificateFactory.CreateRsaPfx(
            "CN=Eterna-Expired-Host",
            notBefore: DateTimeOffset.UtcNow.AddYears(-1),
            notAfter: DateTimeOffset.UtcNow.AddMinutes(-5));

        await using var expiredFactory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = environment,
            PrimaryCertificate = expired
        };
        var expiredEx = Assert.Throws<InvalidOperationException>(() => expiredFactory.CreateClient());
        Assert.Contains("expired", expiredEx.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CertificateLoader_requires_certificate_in_development_when_database_persistence_is_enabled()
    {
        var options = new EternaDataProtectionOptions
        {
            ApplicationName = "Eterna.Web",
            PersistKeysToDatabaseInDevelopment = true,
            CertificateBase64 = null
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(options, isDevelopment: true));

        Assert.Contains("CertificateBase64", exception.Message, StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public async Task Production_configures_EntityFrameworkCoreXmlRepository_and_warmup_hosted_service_by_default()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-RepoCheck");
        var warmupHostedServiceRegistered = false;

        await using var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = null,
            DisableStartupWarmupHostedService = true,
            OnWarmupHostedServiceInspected = found => warmupHostedServiceRegistered = found
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(warmupHostedServiceRegistered);

        var keyManagementOptions = factory.Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value;
        Assert.IsType<EntityFrameworkCoreXmlRepository<DataProtectionKeyContext>>(keyManagementOptions.XmlRepository);
        Assert.NotNull(keyManagementOptions.XmlEncryptor);

        var dpOptions = factory.Services
            .GetRequiredService<IOptions<Microsoft.AspNetCore.DataProtection.DataProtectionOptions>>()
            .Value;
        Assert.Equal("Eterna.Web", dpOptions.ApplicationDiscriminator);
    }

    [Fact]
    public async Task Development_starts_without_certificate_and_uses_ephemeral_provider_by_default()
    {
        await using var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Development",
            ConnectionString = "Host=localhost;Port=5432;Database=eterna;Username=postgres;Password=postgres",
            PrimaryCertificate = null,
            XmlRepositoryOverride = null
        };

        var client = factory.CreateClient();
        var response = await client.GetAsync("/contact");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var provider = factory.Services.GetRequiredService<IDataProtectionProvider>();
        Assert.IsType<EphemeralDataProtectionProvider>(provider);
    }

    [Fact]
    public async Task Empty_store_initializes_with_single_encrypted_key_and_subsequent_warmups_do_not_create_extra_keys()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Encrypted-Store");
        var sharedRepository = new InMemoryXmlRepository();

        // First: verify direct WarmUpAsync reports InitializedEmptyStore on a genuinely empty store.
        await using (var directHost = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = sharedRepository,
            DisableStartupWarmupHostedService = true
        })
        {
            _ = directHost.CreateClient();
            Assert.Equal(0, sharedRepository.Count);

            var warmup = directHost.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
            var firstResult = await warmup.WarmUpAsync();
            Assert.Equal(DataProtectionWarmupStatus.InitializedEmptyStore, firstResult.Status);
            Assert.True(firstResult.IsHealthy);
            Assert.Equal(1, sharedRepository.Count);

            // Persisted XML must be encrypted at rest and must never contain plaintext <masterKey>.
            var rawXml = Assert.Single(sharedRepository.RawXmlEntries);
            Assert.Contains("encryptedKey", rawXml, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("EncryptedData", rawXml, StringComparison.Ordinal);
            Assert.DoesNotContain("<masterKey", rawXml, StringComparison.OrdinalIgnoreCase);

            // Repeat warm-up on the same host must reuse the existing key without generating a new key.
            var repeatResult = await warmup.WarmUpAsync();
            Assert.Equal(DataProtectionWarmupStatus.HealthyExistingKeyRing, repeatResult.Status);
            Assert.True(repeatResult.IsHealthy);
            Assert.Equal(1, sharedRepository.Count);
        }

        // Restarted host with automatic startup warm-up enabled must reuse the existing key without churn.
        await using (var restartedHost = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = sharedRepository
        })
        {
            _ = restartedHost.CreateClient();
            Assert.Equal(1, sharedRepository.Count);

            var warmup2 = restartedHost.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
            var restartResult = await warmup2.WarmUpAsync();
            Assert.Equal(DataProtectionWarmupStatus.HealthyExistingKeyRing, restartResult.Status);
            Assert.True(restartResult.IsHealthy);
            Assert.Equal(1, sharedRepository.Count);
        }
    }

    [Fact]
    public async Task Encrypted_key_ring_supports_antiforgery_across_restart_and_multiple_instances()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-MultiInstance");
        var sharedRepository = new InMemoryXmlRepository();

        string token;
        string cookieHeader;

        // Instance A automatically warms up the empty store on startup, serves GET /contact, and persists the encrypted key.
        await using (var instanceA = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = sharedRepository,
            TrustedProxyIp = IPAddress.Parse("10.20.0.5")
        })
        {
            var clientA = instanceA.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false
            });

            Assert.Equal(1, sharedRepository.Count);

            using var getRequest = new HttpRequestMessage(HttpMethod.Get, "/contact");
            getRequest.Headers.Add("X-Forwarded-Proto", "https");
            getRequest.Headers.Add("X-Forwarded-For", "198.51.100.44");

            var getResponse = await clientA.SendAsync(getRequest);
            Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

            var html = await getResponse.Content.ReadAsStringAsync();
            token = ExtractAntiforgery(html);

            var antiforgeryCookie = Assert.Single(
                getResponse.Headers.GetValues("Set-Cookie"),
                cookie => cookie.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal));
            cookieHeader = antiforgeryCookie.Split(';', 2)[0];

            // Verify persisted key XML is encrypted at rest.
            var persistedXml = Assert.Single(sharedRepository.RawXmlEntries);
            Assert.Contains("encryptedKey", persistedXml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<masterKey", persistedXml, StringComparison.OrdinalIgnoreCase);
        }

        // Instance B (simulating restart or second replica) validates the antiforgery token from Instance A.
        await using (var instanceB = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = sharedRepository,
            TrustedProxyIp = IPAddress.Parse("10.20.0.5")
        })
        {
            var clientB = instanceB.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false
            });

            using var postRequest = new HttpRequestMessage(HttpMethod.Post, "/contact")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["Name"] = "",
                    ["Email"] = "invalid",
                    ["Service"] = "",
                    ["Message"] = ""
                })
            };
            postRequest.Headers.Add("X-Forwarded-Proto", "https");
            postRequest.Headers.Add("X-Forwarded-For", "198.51.100.44");
            postRequest.Headers.Add("Cookie", cookieHeader);

            var postResponse = await clientB.SendAsync(postRequest);

            // Antiforgery validation passes (200 with validation errors instead of 400 antiforgery rejection).
            Assert.Equal(HttpStatusCode.OK, postResponse.StatusCode);
            var body = await postResponse.Content.ReadAsStringAsync();
            Assert.Contains("Enter your name.", body, StringComparison.Ordinal);
            Assert.Equal(1, sharedRepository.Count);
        }
    }

    [Fact]
    public async Task Certificate_rotation_decrypts_existing_keys_and_payloads_with_previous_certificate()
    {
        var certV1 = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Rotation-V1", password: "v1-password");
        var certV2 = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Rotation-V2", password: "v2-password");
        var sharedRepository = new InMemoryXmlRepository();

        string protectedByV1;

        await using (var hostV1 = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = certV1,
            XmlRepositoryOverride = sharedRepository
        })
        {
            _ = hostV1.CreateClient();
            Assert.Equal(1, sharedRepository.Count);

            var protectorV1 = hostV1.Services
                .GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Eterna.RotationTest");
            protectedByV1 = protectorV1.Protect("payload-created-under-v1");
            Assert.Equal(1, sharedRepository.Count);
        }

        // Rotate primary to V2 while keeping V1 in PreviousCertificates.
        await using (var hostV2 = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = certV2,
            PreviousCertificates = [certV1],
            XmlRepositoryOverride = sharedRepository
        })
        {
            _ = hostV2.CreateClient();
            var warmupV2 = hostV2.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
            var rotateWarmupResult = await warmupV2.WarmUpAsync();

            Assert.Equal(DataProtectionWarmupStatus.HealthyExistingKeyRing, rotateWarmupResult.Status);
            Assert.True(rotateWarmupResult.IsHealthy);
            Assert.Equal(1, sharedRepository.Count);

            var protectorV2 = hostV2.Services
                .GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Eterna.RotationTest");
            Assert.Equal("payload-created-under-v1", protectorV2.Unprotect(protectedByV1));
        }
    }

    [Fact]
    public async Task Existing_undecryptable_key_ring_fails_startup_and_warmup_without_silently_regenerating()
    {
        var certV1 = TestCertificateFactory.CreateRsaPfx("CN=Eterna-KeyRing-V1", password: "v1-password");
        var wrongCertV2 = TestCertificateFactory.CreateRsaPfx("CN=Eterna-KeyRing-WrongV2", password: "v2-password");
        var sharedRepository = new InMemoryXmlRepository();

        await using (var hostV1 = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = certV1,
            XmlRepositoryOverride = sharedRepository
        })
        {
            _ = hostV1.CreateClient();
            Assert.Equal(1, sharedRepository.Count);
        }

        // Starting a host with a mismatched certificate and NO PreviousCertificates must fail fast at startup.
        await using (var failingHost = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = wrongCertV2,
            XmlRepositoryOverride = sharedRepository
        })
        {
            var startupEx = Assert.Throws<InvalidOperationException>(() => failingHost.CreateClient());
            Assert.Contains("cannot be decrypted", startupEx.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, sharedRepository.Count);
        }

        // Direct warm-up inspection must report UndecryptableKeyRing and must not persist a replacement key.
        await using (var inspectionHost = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = wrongCertV2,
            XmlRepositoryOverride = sharedRepository,
            DisableStartupWarmupHostedService = true
        })
        {
            _ = inspectionHost.CreateClient();
            var warmup = inspectionHost.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
            var result = await warmup.WarmUpAsync();

            Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, result.Status);
            Assert.False(result.IsHealthy);
            Assert.Equal(1, result.PersistedKeyCount);
            Assert.Equal(0, result.ActiveDecryptableKeyCount);
            Assert.Equal(1, sharedRepository.Count);
        }
    }

    [Fact]
    public async Task Database_outage_returns_database_unavailable_and_is_never_treated_as_empty_store()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Outage");
        var failingRepository = new ThrowingXmlRepository(
            new InvalidOperationException("Simulated PostgreSQL outage"));

        await using var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = failingRepository
        };

        _ = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        var result = await warmup.WarmUpAsync();

        Assert.Equal(DataProtectionWarmupStatus.DatabaseUnavailable, result.Status);
        Assert.False(result.IsHealthy);
        Assert.Equal(0, failingRepository.StoreCallCount);
    }

    [Fact]
    public void CertificateLoader_rejects_rsa_certificates_smaller_than_2048_bits()
    {
        var weakCert = TestCertificateFactory.CreateRsaPfx(
            "CN=Eterna-Weak-1024",
            keySizeBits: 1024,
            password: "weak-cert-password");

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(
                new EternaDataProtectionOptions
                {
                    ApplicationName = "Eterna.Web",
                    CertificateBase64 = weakCert.Base64,
                    CertificatePassword = weakCert.Password
                },
                isDevelopment: false));

        Assert.Contains("2048", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("weak-cert-password", exception.ToString(), StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void CertificateLoader_cleans_up_partially_loaded_bundle_when_later_previous_certificate_fails()
    {
        var primary = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Partial-Primary");
        var previous0 = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Partial-Prev0");

        var options = new EternaDataProtectionOptions
        {
            ApplicationName = "Eterna.Web",
            CertificateBase64 = primary.Base64,
            CertificatePassword = primary.Password,
            PreviousCertificates =
            [
                new DataProtectionCertificateEntry
                {
                    CertificateBase64 = previous0.Base64,
                    CertificatePassword = previous0.Password
                },
                new DataProtectionCertificateEntry
                {
                    CertificateBase64 = "!!!invalid-base64-later-cert!!!",
                    CertificatePassword = "later-cert-secret-password"
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DataProtectionCertificateLoader.LoadAndValidate(options, isDevelopment: false));

        Assert.Contains("previous[1]", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("later-cert-secret-password", exception.ToString(), StringComparison.Ordinal);
        Assert.Null(exception.InnerException);

        // Verify bundle disposal directly disposes every held certificate and is idempotent.
        var validBundle = DataProtectionCertificateLoader.LoadAndValidate(
            new EternaDataProtectionOptions
            {
                ApplicationName = "Eterna.Web",
                CertificateBase64 = primary.Base64,
                CertificatePassword = primary.Password,
                PreviousCertificates =
                [
                    new DataProtectionCertificateEntry
                    {
                        CertificateBase64 = previous0.Base64,
                        CertificatePassword = previous0.Password
                    }
                ]
            },
            isDevelopment: false);

        var primaryCert = validBundle.PrimaryCertificate!;
        var previousCert = Assert.Single(validBundle.PreviousCertificates);

        validBundle.Dispose();
        validBundle.Dispose();

        Assert.True(validBundle.IsDisposed);
        Assert.Throws<CryptographicException>(() => primaryCert.GetRSAPrivateKey());
        Assert.Throws<CryptographicException>(() => previousCert.GetRSAPrivateKey());
    }

    [Fact]
    public async Task Production_host_shutdown_disposes_certificate_bundle()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Shutdown-Prod");
        var sharedRepository = new InMemoryXmlRepository();

        DataProtectionCertificateBundle bundle;
        X509Certificate2 primaryCert;

        await using (var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = sharedRepository
        })
        {
            _ = factory.CreateClient();
            bundle = factory.Services.GetRequiredService<DataProtectionCertificateBundle>();
            primaryCert = bundle.PrimaryCertificate!;
            Assert.False(bundle.IsDisposed);
        }

        Assert.True(bundle.IsDisposed);
        Assert.Throws<CryptographicException>(() => primaryCert.GetRSAPrivateKey());
    }

    [Fact]
    public async Task Development_host_shutdown_disposes_optional_certificate_bundle_even_when_ephemeral()
    {
        var devCert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Shutdown-DevOptional");

        DataProtectionCertificateBundle bundle;
        X509Certificate2 primaryCert;

        await using (var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Development",
            ConnectionString = "Host=localhost;Port=5432;Database=eterna;Username=postgres;Password=postgres",
            PrimaryCertificate = devCert,
            PersistKeysToDatabaseInDevelopment = false,
            XmlRepositoryOverride = null
        })
        {
            _ = factory.CreateClient();
            bundle = factory.Services.GetRequiredService<DataProtectionCertificateBundle>();
            primaryCert = bundle.PrimaryCertificate!;
            Assert.False(bundle.IsDisposed);
        }

        Assert.True(bundle.IsDisposed);
        Assert.Throws<CryptographicException>(() => primaryCert.GetRSAPrivateKey());
    }

    [Fact]
    public async Task Expired_previous_certificate_decrypts_existing_key_and_payload_end_to_end()
    {
        var expiredV1 = TestCertificateFactory.CreateRsaPfx(
            "CN=Eterna-Expired-Prev-V1",
            notBefore: DateTimeOffset.UtcNow.AddYears(-2),
            notAfter: DateTimeOffset.UtcNow.AddDays(-5),
            password: "expired-v1-password");
        var primaryV2 = TestCertificateFactory.CreateRsaPfx("CN=Eterna-Active-V2", password: "active-v2-password");
        var sharedRepository = new InMemoryXmlRepository();

        // Encrypt a key and protect a payload using the already-expired V1 certificate.
        string protectedByExpiredV1;
        using (var expiredCert = X509CertificateLoader.LoadPkcs12(
            Convert.FromBase64String(expiredV1.Base64),
            expiredV1.Password,
            X509KeyStorageFlags.EphemeralKeySet))
        {
            var seedServices = new ServiceCollection();
            seedServices.AddLogging();
            seedServices.AddDataProtection()
                .SetApplicationName("Eterna.Web")
                .ProtectKeysWithCertificate(expiredCert)
                .UnprotectKeysWithAnyCertificate(expiredCert);
            seedServices.Configure<KeyManagementOptions>(options => options.XmlRepository = sharedRepository);

            await using var seedProvider = seedServices.BuildServiceProvider();
            var seedProtector = seedProvider
                .GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Eterna.ExpiredPreviousCertTest");
            protectedByExpiredV1 = seedProtector.Protect("payload-protected-by-expired-v1");
            Assert.Equal(1, sharedRepository.Count);
        }

        // Start Production host with non-expired primaryV2 and expiredV1 in PreviousCertificates.
        await using var host = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = primaryV2,
            PreviousCertificates = [expiredV1],
            XmlRepositoryOverride = sharedRepository
        };

        _ = host.CreateClient();
        var warmup = host.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        var result = await warmup.WarmUpAsync();

        Assert.Equal(DataProtectionWarmupStatus.HealthyExistingKeyRing, result.Status);
        Assert.True(result.IsHealthy);
        Assert.Equal(1, sharedRepository.Count);

        var protector = host.Services
            .GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("Eterna.ExpiredPreviousCertTest");
        Assert.Equal("payload-protected-by-expired-v1", protector.Unprotect(protectedByExpiredV1));
    }

    [Fact]
    public async Task Repository_with_only_unknown_xml_does_not_initialize_a_key()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-UnknownXml");
        var repository = new InMemoryXmlRepository();
        repository.AddRawXml("unexpected-row", "<unexpectedEntry id=\"1\" />");

        await using var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = repository,
            DisableStartupWarmupHostedService = true
        };

        _ = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        var result = await warmup.WarmUpAsync();

        Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, result.Status);
        Assert.False(result.IsHealthy);
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Repository_with_revocation_xml_but_no_keys_does_not_initialize_a_key()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-RevocationOnly");
        var repository = new InMemoryXmlRepository();
        repository.AddRawXml(
            "revocation-only",
            $"<revocation version=\"1\"><revocationDate>{DateTimeOffset.UtcNow:O}</revocationDate><key id=\"*\" /></revocation>");

        await using var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = repository,
            DisableStartupWarmupHostedService = true
        };

        _ = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        var result = await warmup.WarmUpAsync();

        Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, result.Status);
        Assert.False(result.IsHealthy);
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Valid_key_plus_undecryptable_expired_key_fails_without_generating_replacement()
    {
        var certPrimary = TestCertificateFactory.CreateRsaPfx("CN=Eterna-ExpiredFail-Primary");
        var certUnknown = TestCertificateFactory.CreateRsaPfx("CN=Eterna-ExpiredFail-Unknown");
        var repository = new InMemoryXmlRepository();
        var now = DateTimeOffset.UtcNow;

        // Seed 1 active decryptable key (certPrimary) + 1 expired undecryptable key (certUnknown).
        await SeedSingleKeyAsync(repository, certPrimary, now.AddDays(-5), now.AddDays(85));
        await SeedSingleKeyAsync(repository, certUnknown, now.AddDays(-120), now.AddDays(-30));
        Assert.Equal(2, repository.Count);

        await using var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = certPrimary,
            XmlRepositoryOverride = repository,
            DisableStartupWarmupHostedService = true
        };

        _ = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        var result = await warmup.WarmUpAsync();

        Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, result.Status);
        Assert.False(result.IsHealthy);
        Assert.Equal(2, repository.Count);
    }

    [Fact]
    public async Task Valid_key_plus_undecryptable_revoked_key_fails_without_generating_replacement()
    {
        var certPrimary = TestCertificateFactory.CreateRsaPfx("CN=Eterna-RevokedFail-Primary");
        var certUnknown = TestCertificateFactory.CreateRsaPfx("CN=Eterna-RevokedFail-Unknown");
        var repository = new InMemoryXmlRepository();
        var now = DateTimeOffset.UtcNow;

        // Seed 1 active decryptable key + 1 revoked undecryptable key.
        await SeedSingleKeyAsync(repository, certPrimary, now.AddDays(-5), now.AddDays(85));
        await SeedSingleKeyAsync(repository, certUnknown, now.AddDays(-10), now.AddDays(80), revokeKey: true);
        Assert.Equal(3, repository.Count); // 2 keys + 1 revocation element

        await using var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = certPrimary,
            XmlRepositoryOverride = repository,
            DisableStartupWarmupHostedService = true
        };

        _ = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        var result = await warmup.WarmUpAsync();

        Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, result.Status);
        Assert.False(result.IsHealthy);
        Assert.Equal(3, repository.Count);
    }

    [Fact]
    public async Task Valid_key_plus_decryptable_revoked_key_succeeds_preserving_revocation_xml()
    {
        var certPrimary = TestCertificateFactory.CreateRsaPfx("CN=Eterna-RevokedValid-Primary");
        var repository = new InMemoryXmlRepository();
        var now = DateTimeOffset.UtcNow;

        await SeedSingleKeyAsync(repository, certPrimary, now.AddDays(-10), now.AddDays(80), revokeKey: true);
        await SeedSingleKeyAsync(repository, certPrimary, now.AddDays(-2), now.AddDays(88));
        Assert.Equal(3, repository.Count); // 2 keys + 1 revocation element

        await using var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = certPrimary,
            XmlRepositoryOverride = repository
        };

        _ = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        var result = await warmup.WarmUpAsync();

        Assert.Equal(DataProtectionWarmupStatus.HealthyExistingKeyRing, result.Status);
        Assert.True(result.IsHealthy);
        Assert.Equal(2, result.PersistedKeyCount);
        Assert.Equal(1, result.ActiveDecryptableKeyCount);
        Assert.Equal(3, repository.Count);
    }

    [Fact]
    public async Task Malformed_key_xml_and_non_well_formed_xml_fail_without_generating_replacement()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-MalformedXml");

        // Case 1: Non-well-formed XML (triggers XmlException during GetAllElements).
        var brokenXmlRepo = new InMemoryXmlRepository();
        brokenXmlRepo.AddRawXml("corrupt-raw", "<key id=\"not-closed\"");

        await using (var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = brokenXmlRepo,
            DisableStartupWarmupHostedService = true
        })
        {
            _ = factory.CreateClient();
            var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
            var result = await warmup.WarmUpAsync();

            Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, result.Status);
            Assert.False(result.IsHealthy);
            Assert.Equal(1, brokenXmlRepo.Count);
        }

        // Case 2: Well-formed <key> element with malformed descriptor body.
        var malformedKeyRepo = new InMemoryXmlRepository();
        malformedKeyRepo.AddRawXml(
            "malformed-key",
            $"<key id=\"{Guid.NewGuid()}\" version=\"1\"><creationDate>{DateTimeOffset.UtcNow:O}</creationDate><activationDate>{DateTimeOffset.UtcNow:O}</activationDate><expirationDate>{DateTimeOffset.UtcNow.AddDays(90):O}</expirationDate><descriptor deserializerType=\"Invalid.Type\"><broken /></descriptor></key>");

        await using (var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = malformedKeyRepo,
            DisableStartupWarmupHostedService = true
        })
        {
            _ = factory.CreateClient();
            var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
            var result = await warmup.WarmUpAsync();

            Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, result.Status);
            Assert.False(result.IsHealthy);
            Assert.Equal(1, malformedKeyRepo.Count);
        }
    }

    [Fact]
    public async Task Missing_key_id_fails_without_generating_replacement()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-MissingKeyId");
        var repository = new InMemoryXmlRepository();
        repository.AddRawXml(
            "missing-id",
            $"<key version=\"1\"><creationDate>{DateTimeOffset.UtcNow:O}</creationDate><activationDate>{DateTimeOffset.UtcNow:O}</activationDate><expirationDate>{DateTimeOffset.UtcNow.AddDays(90):O}</expirationDate></key>");

        await using var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = repository,
            DisableStartupWarmupHostedService = true
        };

        _ = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        var result = await warmup.WarmUpAsync();

        Assert.Equal(DataProtectionWarmupStatus.UndecryptableKeyRing, result.Status);
        Assert.False(result.IsHealthy);
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public async Task Future_activated_key_is_not_counted_as_active()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-FutureActivated");
        var repository = new InMemoryXmlRepository();
        var fixedNow = DateTimeOffset.UtcNow;
        var clock = new FixedTestClock(fixedNow);

        // Seed 1 currently active key (>14d remaining) + 1 future-activated key.
        await SeedSingleKeyAsync(repository, cert, fixedNow.AddDays(-5), fixedNow.AddDays(85));
        await SeedSingleKeyAsync(repository, cert, fixedNow.AddDays(5), fixedNow.AddDays(95));
        Assert.Equal(2, repository.Count);

        await using var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = repository,
            ClockOverride = clock,
            DisableStartupWarmupHostedService = true
        };

        _ = factory.CreateClient();
        var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
        var result = await warmup.WarmUpAsync();

        Assert.Equal(DataProtectionWarmupStatus.HealthyExistingKeyRing, result.Status);
        Assert.Equal(2, result.PersistedKeyCount);
        // Only the currently-activated key counts as active; the future-activated key does not.
        Assert.Equal(1, result.ActiveDecryptableKeyCount);
        Assert.Equal(2, repository.Count);
    }

    [Fact]
    public async Task Rotation_policy_does_not_rotate_above_14_days_and_rotates_once_at_14_day_boundary()
    {
        var cert = TestCertificateFactory.CreateRsaPfx("CN=Eterna-RotationBoundary");
        var fixedNow = DateTimeOffset.UtcNow;
        var clock = new FixedTestClock(fixedNow);

        // Case 1: Healthy key with >14 days remaining (15 days) must NOT rotate.
        var aboveBoundaryRepo = new InMemoryXmlRepository();
        await SeedSingleKeyAsync(aboveBoundaryRepo, cert, fixedNow.AddDays(-75), fixedNow.AddDays(15));
        Assert.Equal(1, aboveBoundaryRepo.Count);

        await using (var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = aboveBoundaryRepo,
            ClockOverride = clock,
            DisableStartupWarmupHostedService = true
        })
        {
            _ = factory.CreateClient();
            var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();
            var result = await warmup.WarmUpAsync();

            Assert.Equal(DataProtectionWarmupStatus.HealthyExistingKeyRing, result.Status);
            Assert.Equal(1, result.PersistedKeyCount);
            Assert.Equal(1, aboveBoundaryRepo.Count);
        }

        // Case 2: Healthy key at exact 14-day boundary rotates ONCE; repeat warm-ups create 0 extra keys.
        var atBoundaryRepo = new InMemoryXmlRepository();
        await SeedSingleKeyAsync(atBoundaryRepo, cert, fixedNow.AddDays(-76), fixedNow.AddDays(14));
        Assert.Equal(1, atBoundaryRepo.Count);

        await using (var factory = new DataProtectionWebApplicationFactory
        {
            EnvironmentName = "Production",
            PrimaryCertificate = cert,
            XmlRepositoryOverride = atBoundaryRepo,
            ClockOverride = clock,
            DisableStartupWarmupHostedService = true
        })
        {
            _ = factory.CreateClient();
            var warmup = factory.Services.GetRequiredService<IDataProtectionKeyStoreWarmup>();

            var firstResult = await warmup.WarmUpAsync();
            Assert.Equal(DataProtectionWarmupStatus.HealthyExistingKeyRing, firstResult.Status);
            Assert.Equal(2, firstResult.PersistedKeyCount);
            Assert.Equal(2, atBoundaryRepo.Count);

            // Repeated warm-ups after rotation must NOT create extra keys.
            var secondResult = await warmup.WarmUpAsync();
            var thirdResult = await warmup.WarmUpAsync();
            Assert.Equal(DataProtectionWarmupStatus.HealthyExistingKeyRing, secondResult.Status);
            Assert.Equal(DataProtectionWarmupStatus.HealthyExistingKeyRing, thirdResult.Status);
            Assert.Equal(2, atBoundaryRepo.Count);
        }
    }

    private static async Task SeedSingleKeyAsync(
        InMemoryXmlRepository repository,
        (string Base64, string Password) certPfx,
        DateTimeOffset activationDate,
        DateTimeOffset expirationDate,
        bool revokeKey = false)
    {
        using var cert = X509CertificateLoader.LoadPkcs12(
            Convert.FromBase64String(certPfx.Base64),
            certPfx.Password,
            X509KeyStorageFlags.EphemeralKeySet);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection()
            .SetApplicationName("Eterna.Web")
            .ProtectKeysWithCertificate(cert)
            .UnprotectKeysWithAnyCertificate(cert);
        services.Configure<KeyManagementOptions>(options => options.XmlRepository = repository);

        await using var provider = services.BuildServiceProvider();
        var keyManager = provider.GetRequiredService<IKeyManager>();
        var created = keyManager.CreateNewKey(activationDate, expirationDate);
        if (revokeKey)
        {
            keyManager.RevokeKey(created.KeyId, "Test revocation");
        }
    }

    private static string ExtractAntiforgery(string html)
    {
        var match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.IgnoreCase);

        if (!match.Success)
        {
            match = Regex.Match(
                html,
                "value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"",
                RegexOptions.IgnoreCase);
        }

        Assert.True(match.Success, "Antiforgery token was not emitted.");
        return match.Groups[1].Value;
    }

    private sealed class DataProtectionWebApplicationFactory : WebApplicationFactory<Program>
    {
        public string EnvironmentName { get; init; } = "Production";
        public string ConnectionString { get; init; } = ValidProductionConnectionString;
        public (string Base64, string Password)? PrimaryCertificate { get; init; }
        public IReadOnlyList<(string Base64, string Password)> PreviousCertificates { get; init; } = [];
        public bool? PersistKeysToDatabaseInDevelopment { get; init; }
        public IXmlRepository? XmlRepositoryOverride { get; init; }
        public IClock? ClockOverride { get; init; }
        public IPAddress? TrustedProxyIp { get; init; }
        public bool DisableStartupWarmupHostedService { get; init; }
        public Action<bool>? OnWarmupHostedServiceInspected { get; init; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(EnvironmentName);

            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = ConnectionString,
                ["Database:AutoInitializeInDevelopment"] = "false",
                ["DataProtection:ApplicationName"] = "Eterna.Web",
                ["Contact:IpHashSecret"] = "dp-test-secret",
                ["PreviewAccess:Enabled"] = "false",
                ["Contact:SubmissionsEnabled"] = "true",
                ["Resend:ApiKey"] = ""
            };

            if (PersistKeysToDatabaseInDevelopment.HasValue)
            {
                settings["DataProtection:PersistKeysToDatabaseInDevelopment"] =
                    PersistKeysToDatabaseInDevelopment.Value ? "true" : "false";
            }

            if (PrimaryCertificate.HasValue)
            {
                settings["DataProtection:CertificateBase64"] = PrimaryCertificate.Value.Base64;
                settings["DataProtection:CertificatePassword"] = PrimaryCertificate.Value.Password;
            }

            for (var i = 0; i < PreviousCertificates.Count; i++)
            {
                settings[$"DataProtection:PreviousCertificates:{i}:CertificateBase64"] = PreviousCertificates[i].Base64;
                settings[$"DataProtection:PreviousCertificates:{i}:CertificatePassword"] = PreviousCertificates[i].Password;
            }

            if (TrustedProxyIp is not null)
            {
                settings["ReverseProxy:KnownProxies:0"] = TrustedProxyIp.ToString();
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
                if (DisableStartupWarmupHostedService || OnWarmupHostedServiceInspected is not null)
                {
                    var found = false;
                    for (var i = services.Count - 1; i >= 0; i--)
                    {
                        if (services[i].ServiceType == typeof(IHostedService)
                            && string.Equals(
                                services[i].ImplementationType?.Name,
                                "DataProtectionKeyStoreWarmupHostedService",
                                StringComparison.Ordinal))
                        {
                            found = true;
                            if (DisableStartupWarmupHostedService)
                            {
                                services.RemoveAt(i);
                            }
                        }
                    }

                    OnWarmupHostedServiceInspected?.Invoke(found);
                }

                if (XmlRepositoryOverride is not null)
                {
                    services.Configure<KeyManagementOptions>(options =>
                    {
                        options.XmlRepository = XmlRepositoryOverride;
                    });
                }

                if (ClockOverride is not null)
                {
                    services.RemoveAll<IClock>();
                    services.AddSingleton(ClockOverride);
                }

                if (TrustedProxyIp is not null)
                {
                    services.AddSingleton<IStartupFilter>(new RemoteIpFilter(TrustedProxyIp));
                }
            });
        }

        private sealed class RemoteIpFilter(IPAddress remoteIp) : IStartupFilter
        {
            public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
            {
                return app =>
                {
                    app.Use(async (context, nextMiddleware) =>
                    {
                        context.Connection.RemoteIpAddress = remoteIp;
                        await nextMiddleware();
                    });

                    next(app);
                };
            }
        }
    }
}
