using Microsoft.Extensions.Diagnostics.HealthChecks;
using TrMarket.Data;

namespace TrMarket.Api.Health;

/// <summary>
/// Readiness: can the API reach the database ?
/// </summary>
/// <remarks>
/// Same check as MatchForecast's DatabaseHealthCheck; a paused free Supabase project also shows up here.
/// Used only by /healthz/ready; the Docker healthcheck uses /healthz (liveness), so a database outage does not mark the container unhealthy.
/// </remarks>
/// <param name="db">Database.</param>
public sealed class DatabaseHealthCheck(MarketDbContext db) : IHealthCheck
{
    /// <summary>
    /// Opens a connection to the database.
    /// </summary>
    /// <param name="context">Health check context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Healthy when a connection can be opened.</returns>
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy("Database reachable.")
                : HealthCheckResult.Unhealthy("Database not reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database not reachable.", ex);
        }
    }
}
