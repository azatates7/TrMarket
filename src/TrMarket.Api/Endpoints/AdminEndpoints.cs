using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TrMarket.Api.Auth;
using TrMarket.Api.Contracts;
using TrMarket.Data;

namespace TrMarket.Api.Endpoints;

/// <summary>
/// Endpoints for the Admin role only.
/// </summary>
public static class AdminEndpoints
{
    /// <summary>
    /// Maps /v1/admin/* behind the Admin policy.
    /// </summary>
    /// <param name="group">The authenticated v1 route group.</param>
    /// <returns>The same group.</returns>
    public static RouteGroupBuilder MapAdminEndpoints(this RouteGroupBuilder group)
    {
        var admin = group.MapGroup("/admin").RequireAuthorization(ClientClaims.AdminPolicy).WithTags("Admin");
        admin.MapGet("/job-runs", ListJobRuns);
        return group;
    }

    /// <summary>
    /// Latest Worker job runs, newest first; empty runs are not recorded (see JobRunListener).
    /// </summary>
    /// <param name="job">Optional job name, for example kap-ingest or enrichment.</param>
    /// <param name="limit">Rows to return, 1 to 200, default 50.</param>
    /// <param name="db">Database.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The job runs.</returns>
    private static async Task<Ok<List<JobRunDto>>> ListJobRuns(string? job, int? limit, MarketDbContext db, CancellationToken ct)
    {
        var query = db.JobRuns.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(job))
        {
            query = query.Where(r => r.Job == job);
        }

        var rows = await query
            .OrderByDescending(r => r.StartedAt)
            .Take(Math.Clamp(limit ?? 50, 1, 200))
            .Select(r => new JobRunDto(r.Job, r.StartedAt, r.FinishedAt, r.Succeeded, r.Processed, r.Error))
            .ToListAsync(ct);

        return TypedResults.Ok(rows);
    }
}
