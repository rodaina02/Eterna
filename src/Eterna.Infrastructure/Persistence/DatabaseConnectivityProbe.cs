using Microsoft.Extensions.Logging;
using Npgsql;

namespace Eterna.Infrastructure.Persistence;

public interface IDatabaseConnectivityProbe
{
    Task<bool> CanConnectAsync(CancellationToken cancellationToken = default);
}

public sealed class NpgsqlDatabaseConnectivityProbe(
    NpgsqlDataSource dataSource,
    ILogger<NpgsqlDatabaseConnectivityProbe> logger) : IDatabaseConnectivityProbe
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);

    public async Task<bool> CanConnectAsync(CancellationToken cancellationToken = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(DefaultTimeout);

        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(timeoutCts.Token);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            command.CommandTimeout = (int)Math.Ceiling(DefaultTimeout.TotalSeconds);

            var result = await command.ExecuteScalarAsync(timeoutCts.Token);
            return result is not null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "PostgreSQL readiness connectivity check failed ({ExceptionType}).",
                exception.GetType().Name);
            return false;
        }
    }
}
