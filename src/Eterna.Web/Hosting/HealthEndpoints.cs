using Eterna.Infrastructure.Persistence;

namespace Eterna.Web.Hosting;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapEternaHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // Process liveness endpoints: zero external dependencies (never touch PostgreSQL or Data Protection).
        // /health is retained as an explicit liveness alias for backward compatibility.
        endpoints.MapGet("/health", HandleLiveness).DisableRateLimiting();
        endpoints.MapGet("/health/live", HandleLiveness).DisableRateLimiting();

        // Traffic readiness endpoint: verifies bounded PostgreSQL connectivity and Data Protection key-ring health,
        // triggering a controlled, throttled recovery attempt when PostgreSQL becomes reachable after an outage.
        endpoints.MapGet("/health/ready", HandleReadinessAsync).DisableRateLimiting();

        return endpoints;
    }

    private static IResult HandleLiveness()
    {
        return Results.Json(
            new LivenessResponse("healthy"),
            statusCode: StatusCodes.Status200OK);
    }

    private static async Task<IResult> HandleReadinessAsync(
        IDatabaseConnectivityProbe databaseProbe,
        IDataProtectionKeyStoreWarmup keyStoreWarmup,
        CancellationToken cancellationToken)
    {
        var databaseHealthy = await databaseProbe.CanConnectAsync(cancellationToken);

        var dpResult = keyStoreWarmup.CurrentResult;
        if (databaseHealthy
            && dpResult.Status is DataProtectionWarmupStatus.NotInitialized
                or DataProtectionWarmupStatus.DatabaseUnavailable)
        {
            dpResult = await keyStoreWarmup.TryRecoverAsync(cancellationToken);
        }

        var dataProtectionStatus = MapDataProtectionStatus(dpResult, keyStoreWarmup.IsWarmupInProgress);
        var isReady = databaseHealthy && dpResult.IsHealthy;

        var payload = new ReadinessResponse(
            Status: isReady ? "ready" : "unready",
            Checks: new ReadinessChecks(
                Database: databaseHealthy ? "healthy" : "unhealthy",
                DataProtection: dataProtectionStatus));

        return Results.Json(
            payload,
            statusCode: isReady
                ? StatusCodes.Status200OK
                : StatusCodes.Status503ServiceUnavailable);
    }

    private static string MapDataProtectionStatus(
        DataProtectionWarmupResult result,
        bool isWarmupInProgress)
    {
        if (result.IsHealthy)
        {
            return "healthy";
        }

        return result.Status switch
        {
            DataProtectionWarmupStatus.UndecryptableKeyRing => "undecryptable_key_ring",
            DataProtectionWarmupStatus.MaintenanceFailed => "maintenance_failed",
            DataProtectionWarmupStatus.NotInitialized => "initializing",
            DataProtectionWarmupStatus.DatabaseUnavailable => isWarmupInProgress ? "initializing" : "database_unavailable",
            _ => "unhealthy"
        };
    }

    private sealed record LivenessResponse(string Status);

    private sealed record ReadinessResponse(string Status, ReadinessChecks Checks);

    private sealed record ReadinessChecks(string Database, string DataProtection);
}
