using System.Data.Common;
using System.Net;
using Npgsql;

namespace Eterna.Infrastructure.Persistence;

public static class DatabaseConnectionValidator
{
    public const int DefaultProductionMaxPoolSize = 5;
    public const int MaxAllowedProductionPoolSize = 20;
    public const int DefaultProductionTimeoutSeconds = 10;
    public const int DefaultProductionCommandTimeoutSeconds = 15;
    public const int DefaultProductionIdleLifetimeSeconds = 60;
    public const int DefaultProductionPruningIntervalSeconds = 10;
    public const int DefaultProductionTcpKeepAliveTimeMs = 30_000;

    private static readonly string[] MaxPoolSizeKeys =
    [
        "Maximum Pool Size",
        "MaxPoolSize",
        "Max Pool Size"
    ];

    private static readonly string[] MinPoolSizeKeys =
    [
        "Minimum Pool Size",
        "MinPoolSize",
        "Min Pool Size"
    ];

    private static readonly string[] TimeoutKeys =
    [
        "Timeout"
    ];

    private static readonly string[] CommandTimeoutKeys =
    [
        "Command Timeout",
        "CommandTimeout"
    ];

    private static readonly string[] IdleLifetimeKeys =
    [
        "Connection Idle Lifetime",
        "ConnectionIdleLifetime"
    ];

    private static readonly string[] PruningIntervalKeys =
    [
        "Connection Pruning Interval",
        "ConnectionPruningInterval"
    ];

    private static readonly string[] TcpKeepAliveKeys =
    [
        "Tcp Keepalive",
        "TcpKeepAlive"
    ];

    private static readonly string[] TcpKeepAliveTimeKeys =
    [
        "Tcp Keepalive Time",
        "TcpKeepAliveTime"
    ];

    public static string ValidateAndNormalize(string? connectionString, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'DefaultConnection' is not configured.");
        }

        NpgsqlConnectionStringBuilder builder;
        DbConnectionStringBuilder explicitKeys;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
            explicitKeys = new DbConnectionStringBuilder { ConnectionString = connectionString };
        }
        catch (Exception)
        {
            throw new InvalidOperationException(
                "Connection string 'DefaultConnection' is invalid.");
        }

        if (string.IsNullOrWhiteSpace(builder.Host))
        {
            throw new InvalidOperationException(
                "Connection string 'DefaultConnection' must specify a database host.");
        }

        if (string.IsNullOrWhiteSpace(builder.Database))
        {
            throw new InvalidOperationException(
                "Connection string 'DefaultConnection' must specify a database name.");
        }

        if (isDevelopment)
        {
            return builder.ConnectionString;
        }

        ValidateNonDevelopmentHosts(builder.Host);
        ValidateNonDevelopmentSecurity(builder);
        ValidateAndApplyNonDevelopmentPooling(builder, explicitKeys);
        ApplyNonDevelopmentTimeouts(builder, explicitKeys);

        return builder.ConnectionString;
    }

    private static void ValidateNonDevelopmentHosts(string hostList)
    {
        var hosts = hostList.Split(',', StringSplitOptions.TrimEntries);
        if (hosts.Length == 0)
        {
            throw new InvalidOperationException(
                "Connection string 'DefaultConnection' must specify a database host.");
        }

        foreach (var rawHost in hosts)
        {
            if (string.IsNullOrWhiteSpace(rawHost))
            {
                throw new InvalidOperationException(
                    "Connection string 'DefaultConnection' contains an empty database host.");
            }

            if (rawHost.Contains('/') || rawHost.Contains('\\'))
            {
                throw new InvalidOperationException(
                    "Connection string 'DefaultConnection' cannot use a local socket host outside Development.");
            }

            var host = StripPort(rawHost);

            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Connection string 'DefaultConnection' cannot target localhost or a loopback address outside Development.");
            }

            if (IPAddress.TryParse(host, out var ipAddress))
            {
                var normalizedIp = ipAddress.IsIPv4MappedToIPv6
                    ? ipAddress.MapToIPv4()
                    : ipAddress;

                if (IPAddress.IsLoopback(normalizedIp)
                    || normalizedIp.Equals(IPAddress.Any)
                    || normalizedIp.Equals(IPAddress.IPv6Any))
                {
                    throw new InvalidOperationException(
                        "Connection string 'DefaultConnection' cannot target localhost or a loopback address outside Development.");
                }
            }
        }
    }

    private static void ValidateNonDevelopmentSecurity(NpgsqlConnectionStringBuilder builder)
    {
        if (builder.SslMode < SslMode.Require)
        {
            throw new InvalidOperationException(
                "Connection string 'DefaultConnection' must require SSL/TLS encryption (SSL Mode=Require or stricter) outside Development.");
        }
    }

    private static void ValidateAndApplyNonDevelopmentPooling(
        NpgsqlConnectionStringBuilder builder,
        DbConnectionStringBuilder explicitKeys)
    {
        if (!builder.Pooling)
        {
            throw new InvalidOperationException(
                "Connection string 'DefaultConnection' must enable connection pooling outside Development.");
        }

        if (ContainsAnyKey(explicitKeys, MaxPoolSizeKeys))
        {
            if (builder.MaxPoolSize < 1 || builder.MaxPoolSize > MaxAllowedProductionPoolSize)
            {
                throw new InvalidOperationException(
                    $"Connection string 'DefaultConnection' Maximum Pool Size must be between 1 and {MaxAllowedProductionPoolSize} outside Development.");
            }
        }
        else
        {
            builder.MaxPoolSize = DefaultProductionMaxPoolSize;
        }

        if (!ContainsAnyKey(explicitKeys, MinPoolSizeKeys))
        {
            builder.MinPoolSize = 0;
        }

        if (builder.MinPoolSize < 0 || builder.MinPoolSize > builder.MaxPoolSize)
        {
            throw new InvalidOperationException(
                "Connection string 'DefaultConnection' Minimum Pool Size must be between 0 and Maximum Pool Size.");
        }
    }

    private static void ApplyNonDevelopmentTimeouts(
        NpgsqlConnectionStringBuilder builder,
        DbConnectionStringBuilder explicitKeys)
    {
        if (ContainsAnyKey(explicitKeys, TimeoutKeys))
        {
            if (builder.Timeout < 1 || builder.Timeout > 60)
            {
                throw new InvalidOperationException(
                    "Connection string 'DefaultConnection' Timeout must be between 1 and 60 seconds outside Development.");
            }
        }
        else
        {
            builder.Timeout = DefaultProductionTimeoutSeconds;
        }

        if (ContainsAnyKey(explicitKeys, CommandTimeoutKeys))
        {
            if (builder.CommandTimeout < 1 || builder.CommandTimeout > 60)
            {
                throw new InvalidOperationException(
                    "Connection string 'DefaultConnection' Command Timeout must be between 1 and 60 seconds outside Development.");
            }
        }
        else
        {
            builder.CommandTimeout = DefaultProductionCommandTimeoutSeconds;
        }

        if (!ContainsAnyKey(explicitKeys, IdleLifetimeKeys))
        {
            builder.ConnectionIdleLifetime = DefaultProductionIdleLifetimeSeconds;
        }

        if (!ContainsAnyKey(explicitKeys, PruningIntervalKeys))
        {
            builder.ConnectionPruningInterval = DefaultProductionPruningIntervalSeconds;
        }

        if (!ContainsAnyKey(explicitKeys, TcpKeepAliveKeys))
        {
            builder.TcpKeepAlive = true;
        }

        if (!ContainsAnyKey(explicitKeys, TcpKeepAliveTimeKeys) && builder.TcpKeepAlive)
        {
            builder.TcpKeepAliveTime = DefaultProductionTcpKeepAliveTimeMs;
        }
    }

    private static bool ContainsAnyKey(DbConnectionStringBuilder explicitKeys, string[] keys)
    {
        foreach (var key in keys)
        {
            if (explicitKeys.ContainsKey(key))
            {
                return true;
            }
        }

        return false;
    }

    private static string StripPort(string host)
    {
        if (host.StartsWith('['))
        {
            var closingBracket = host.IndexOf(']');
            if (closingBracket > 1)
            {
                return host[1..closingBracket];
            }
        }

        var firstColon = host.IndexOf(':');
        var lastColon = host.LastIndexOf(':');
        if (firstColon > 0 && firstColon == lastColon)
        {
            return host[..firstColon];
        }

        return host;
    }
}
