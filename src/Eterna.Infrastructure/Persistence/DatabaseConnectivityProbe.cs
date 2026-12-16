using System.Data.Common;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Eterna.Infrastructure.Persistence;

public interface IDatabaseConnectivityProbe
{
    Task<bool> CanConnectAsync(CancellationToken cancellationToken = default);
}

public sealed class NpgsqlDatabaseConnectivityProbe : IDatabaseConnectivityProbe
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);

    private readonly DbDataSource _dataSource;
    private readonly TimeSpan _timeout;
    private readonly ILogger<NpgsqlDatabaseConnectivityProbe> _logger;

    public NpgsqlDatabaseConnectivityProbe(
        NpgsqlDataSource dataSource,
        ILogger<NpgsqlDatabaseConnectivityProbe> logger)
        : this((DbDataSource)dataSource, DefaultTimeout, logger)
    {
    }

    internal NpgsqlDatabaseConnectivityProbe(
        DbDataSource dataSource,
        TimeSpan timeout,
        ILogger<NpgsqlDatabaseConnectivityProbe> logger)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        _dataSource = dataSource;
        _timeout = timeout;
        _logger = logger;
    }

    public async Task<bool> CanConnectAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_timeout);

        try
        {
            await using var connection = await _dataSource.OpenConnectionAsync(timeoutCts.Token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            command.CommandTimeout = Math.Max(1, (int)Math.Ceiling(_timeout.TotalSeconds));

            var result = await command.ExecuteScalarAsync(timeoutCts.Token);
            return result is not null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "PostgreSQL readiness connectivity check failed ({ExceptionType}).",
                exception.GetType().Name);
            return false;
        }
    }
}
