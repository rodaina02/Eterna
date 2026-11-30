using Eterna.Infrastructure.Persistence;
using Npgsql;

namespace Eterna.Infrastructure.Tests;

public sealed class DatabaseConnectionValidatorTests
{
    private const string ValidSupavisorConnectionString =
        "Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app.projectref;Password=secret-db-pass-123;SSL Mode=Require;Pooling=true;Maximum Pool Size=5;Minimum Pool Size=0";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Production_rejects_missing_or_empty_connection_string(string? connectionString)
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            DatabaseConnectionValidator.ValidateAndNormalize(connectionString, isDevelopment: false));

        Assert.Contains("DefaultConnection", exception.Message, StringComparison.Ordinal);
        Assert.Contains("not configured", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("LOCALHOST")]
    [InlineData("db.localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.5")]
    [InlineData("127.1.2.3")]
    [InlineData("127.255.255.254")]
    [InlineData("::1")]
    [InlineData("[::1]")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:127.1.2.3")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("aws-0-eu-west-2.pooler.supabase.com,localhost")]
    public void Production_rejects_localhost_and_loopback_hosts(string host)
    {
        var connectionString =
            $"Host={host};Port=5432;Database=postgres;Username=eterna_app;Password=super-secret;SSL Mode=Require;Pooling=true;Maximum Pool Size=5";

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DatabaseConnectionValidator.ValidateAndNormalize(connectionString, isDevelopment: false));

        Assert.Contains("localhost or a loopback address", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("super-secret", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("eterna_app", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Production_rejects_unix_domain_socket_host()
    {
        var connectionString =
            "Host=/var/run/postgresql;Database=postgres;Username=eterna_app;Password=super-secret;SSL Mode=Require;Pooling=true;Maximum Pool Size=5";

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DatabaseConnectionValidator.ValidateAndNormalize(connectionString, isDevelopment: false));

        Assert.Contains("local socket", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("super-secret", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SSL Mode=Disable")]
    [InlineData("SSL Mode=Allow")]
    [InlineData("SSL Mode=Prefer")]
    [InlineData("")]
    public void Production_rejects_non_requiring_ssl_modes(string sslClause)
    {
        var suffix = string.IsNullOrEmpty(sslClause) ? string.Empty : $";{sslClause}";
        var connectionString =
            $"Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app;Password=super-secret;Pooling=true;Maximum Pool Size=5{suffix}";

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DatabaseConnectionValidator.ValidateAndNormalize(connectionString, isDevelopment: false));

        Assert.Contains("SSL/TLS", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("super-secret", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Require", SslMode.Require)]
    [InlineData("VerifyCA", SslMode.VerifyCA)]
    [InlineData("VerifyFull", SslMode.VerifyFull)]
    public void Production_accepts_encrypted_ssl_modes(string sslMode, SslMode expected)
    {
        var connectionString =
            $"Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app.proj;Password=secret;SSL Mode={sslMode};Pooling=true;Maximum Pool Size=5";

        var normalized = DatabaseConnectionValidator.ValidateAndNormalize(connectionString, isDevelopment: false);
        var parsed = new NpgsqlConnectionStringBuilder(normalized);

        Assert.Equal(expected, parsed.SslMode);
    }

    [Fact]
    public void Production_rejects_disabled_pooling()
    {
        var connectionString =
            "Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app;Password=super-secret;SSL Mode=Require;Pooling=false";

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DatabaseConnectionValidator.ValidateAndNormalize(connectionString, isDevelopment: false));

        Assert.Contains("connection pooling", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("super-secret", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(21)]
    [InlineData(100)]
    public void Production_rejects_invalid_maximum_pool_size(int maxPoolSize)
    {
        var connectionString =
            $"Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app;Password=super-secret;SSL Mode=Require;Pooling=true;Maximum Pool Size={maxPoolSize}";

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DatabaseConnectionValidator.ValidateAndNormalize(connectionString, isDevelopment: false));

        Assert.DoesNotContain("super-secret", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("eterna_app", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Production_accepts_valid_supavisor_connection_string_and_applies_safe_defaults()
    {
        var normalized = DatabaseConnectionValidator.ValidateAndNormalize(
            ValidSupavisorConnectionString,
            isDevelopment: false);

        var parsed = new NpgsqlConnectionStringBuilder(normalized);
        Assert.Equal("aws-0-eu-west-2.pooler.supabase.com", parsed.Host);
        Assert.Equal(5432, parsed.Port);
        Assert.Equal("postgres", parsed.Database);
        Assert.Equal("eterna_app.projectref", parsed.Username);
        Assert.Equal(SslMode.Require, parsed.SslMode);
        Assert.True(parsed.Pooling);
        Assert.Equal(5, parsed.MaxPoolSize);
        Assert.Equal(0, parsed.MinPoolSize);
        Assert.Equal(DatabaseConnectionValidator.DefaultProductionTimeoutSeconds, parsed.Timeout);
        Assert.Equal(DatabaseConnectionValidator.DefaultProductionCommandTimeoutSeconds, parsed.CommandTimeout);
        Assert.Equal(DatabaseConnectionValidator.DefaultProductionIdleLifetimeSeconds, parsed.ConnectionIdleLifetime);
        Assert.Equal(DatabaseConnectionValidator.DefaultProductionPruningIntervalSeconds, parsed.ConnectionPruningInterval);
        Assert.True(parsed.TcpKeepAlive);
        Assert.Equal(DatabaseConnectionValidator.DefaultProductionTcpKeepAliveTimeMs, parsed.TcpKeepAliveTime);
    }

    [Fact]
    public void Production_defaults_omitted_maximum_pool_size_to_safe_bound()
    {
        var connectionString =
            "Host=aws-0-eu-west-2.pooler.supabase.com;Port=5432;Database=postgres;Username=eterna_app.proj;Password=secret;SSL Mode=Require";

        var normalized = DatabaseConnectionValidator.ValidateAndNormalize(connectionString, isDevelopment: false);
        var parsed = new NpgsqlConnectionStringBuilder(normalized);

        Assert.Equal(DatabaseConnectionValidator.DefaultProductionMaxPoolSize, parsed.MaxPoolSize);
        Assert.Equal(0, parsed.MinPoolSize);
    }

    [Fact]
    public void Malformed_connection_string_throws_sanitized_exception_without_leaking_secrets()
    {
        var malformed =
            "Host=aws-0-eu-west-2.pooler.supabase.com;UnknownSecretKeyword=my-secret-token-999;Password=ultra-secret-password-xyz";

        var exception = Assert.Throws<InvalidOperationException>(() =>
            DatabaseConnectionValidator.ValidateAndNormalize(malformed, isDevelopment: false));

        var fullText = exception.ToString();
        Assert.Equal("Connection string 'DefaultConnection' is invalid.", exception.Message);
        Assert.DoesNotContain("my-secret-token-999", fullText, StringComparison.Ordinal);
        Assert.DoesNotContain("ultra-secret-password-xyz", fullText, StringComparison.Ordinal);
        Assert.DoesNotContain("UnknownSecretKeyword", fullText, StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void Development_allows_localhost_and_non_tls_connection_string()
    {
        var devConnectionString =
            "Host=localhost;Port=5432;Database=eterna;Username=postgres;Password=postgres;SSL Mode=Disable";

        var normalized = DatabaseConnectionValidator.ValidateAndNormalize(devConnectionString, isDevelopment: true);
        var parsed = new NpgsqlConnectionStringBuilder(normalized);

        Assert.Equal("localhost", parsed.Host);
        Assert.Equal("eterna", parsed.Database);
        Assert.Equal(SslMode.Disable, parsed.SslMode);
    }
}
