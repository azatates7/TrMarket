using Microsoft.EntityFrameworkCore;
using TrMarket.Api.Auth;
using TrMarket.Common.Plans;
using TrMarket.Data;

namespace TrMarket.Api.Usage;

/// <summary>
/// Enforces the plan's daily and monthly request quotas and counts the request.
/// </summary>
/// <remarks>
/// Services are resolved per request because endpoint filters are created once per endpoint.
/// </remarks>
public sealed class QuotaFilter : IEndpointFilter
{
    /// <summary>
    /// Rejects the request with 429 when a quota is used up, otherwise counts it and continues.
    /// </summary>
    /// <param name="context">The endpoint invocation context.</param>
    /// <param name="next">The next filter or the endpoint.</param>
    /// <returns>The endpoint's result, or a 429 problem.</returns>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (http.User.GetClientId() is not { } clientId)
        {
            return await next(context);
        }

        var usageStore = http.RequestServices.GetRequiredService<IUsageStore>();
        var time = http.RequestServices.GetRequiredService<TimeProvider>();
        var policy = PlanPolicy.For(http.User.GetPlan());
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

        var usage = await usageStore.GetAsync(clientId, today, http.RequestAborted);
        if (policy.DailyQuota is { } daily && usage.Today >= daily)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Daily quota exceeded.", detail: $"Your plan allows {daily} requests per day.");
        }

        if (policy.MonthlyQuota is { } monthly && usage.Month >= monthly)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Monthly quota exceeded.", detail: $"Your plan allows {monthly} requests per month.");
        }

        await usageStore.IncrementAsync(clientId, today, http.RequestAborted);
        return await next(context);
    }
}

/// <summary>
/// Reads and increments a client's daily request counter.
/// </summary>
/// <remarks>
/// An interface so integration tests can swap the PostgreSQL upsert for an in-memory counter.
/// </remarks>
public interface IUsageStore
{
    /// <summary>
    /// Sums the client's requests for today and for the current calendar month (UTC).
    /// </summary>
    /// <param name="clientId">The client.</param>
    /// <param name="today">Today's UTC date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Requests made today and this month.</returns>
    Task<(long Today, long Month)> GetAsync(Guid clientId, DateOnly today, CancellationToken ct);

    /// <summary>
    /// Adds one request to the client's counter for the day.
    /// </summary>
    /// <param name="clientId">The client.</param>
    /// <param name="today">Today's UTC date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the counter is written.</returns>
    Task IncrementAsync(Guid clientId, DateOnly today, CancellationToken ct);
}

/// <summary>
/// Usage counters in the trmarket.UsageCounters table, incremented with a single upsert.
/// </summary>
/// <param name="db">Database.</param>
public sealed class PostgresUsageStore(MarketDbContext db) : IUsageStore
{
    /// <inheritdoc />
    public async Task<(long Today, long Month)> GetAsync(Guid clientId, DateOnly today, CancellationToken ct)
    {
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var rows = await db.UsageCounters
            .AsNoTracking()
            .Where(u => u.ApiClientId == clientId && u.Day >= monthStart)
            .Select(u => new { u.Day, u.Count })
            .ToListAsync(ct);

        return (rows.Where(r => r.Day == today).Sum(r => r.Count), rows.Sum(r => r.Count));
    }

    /// <inheritdoc />
    public Task IncrementAsync(Guid clientId, DateOnly today, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO trmarket."UsageCounters" ("ApiClientId", "Day", "Count")
            VALUES ({clientId}, {today}, 1)
            ON CONFLICT ("ApiClientId", "Day") DO UPDATE SET "Count" = trmarket."UsageCounters"."Count" + 1
            """,
            ct);
}
