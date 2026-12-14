using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TrMarket.Api.Auth;
using TrMarket.Api.Contracts;
using TrMarket.Data;
using TrMarket.Common.Plans;

namespace TrMarket.Api.Endpoints;

/// <summary>
/// TEFAS funds, their price history and risk metrics.
/// </summary>
public static class FundEndpoints
{
    /// <summary>
    /// Maps the TEFAS endpoints onto the v1 group.
    /// </summary>
    /// <param name="group">The authenticated v1 route group.</param>
    /// <returns>The same group.</returns>
    public static RouteGroupBuilder MapFundEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/funds", ListFunds);
        group.MapGet("/funds/{code}", GetFund);
        group.MapGet("/funds/{code}/prices", GetPrices);
        group.MapGet("/funds/{code}/metrics", GetMetrics);
        return group;
    }

    private static async Task<Ok<Page<FundDto>>> ListFunds(
        string? type, string? manager, string? currency, string? cursor, int? limit, MarketDbContext db, CancellationToken ct)
    {
        var take = Paging.Clamp(limit);
        var query = db.Funds.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(type))
        {
            query = query.Where(f => f.FundType == type);
        }

        if (!string.IsNullOrWhiteSpace(manager))
        {
            query = query.Where(f => f.Manager != null && EF.Functions.ILike(f.Manager, $"%{manager}%"));
        }

        if (!string.IsNullOrWhiteSpace(currency))
        {
            var code = currency.ToUpperInvariant();
            query = query.Where(f => f.Currency == code);
        }

        if (!string.IsNullOrWhiteSpace(cursor))
        {
            query = query.Where(f => string.Compare(f.Code, cursor) > 0);
        }

        var rows = await query
            .OrderBy(f => f.Code)
            .Take(take + 1)
            .Select(f => new FundDto(f.Code, f.Name, f.Manager, f.FundType, f.Currency))
            .ToListAsync(ct);

        return TypedResults.Ok(Paging.ToPage(rows, take, f => f.Code));
    }

    private static async Task<Results<Ok<FundDetailDto>, NotFound>> GetFund(
        string code, MarketDbContext db, TimeProvider time, CancellationToken ct)
    {
        var fundCode = code.ToUpperInvariant();
        var fund = await db.Funds
            .AsNoTracking()
            .Where(f => f.Code == fundCode)
            .Select(f => new FundDto(f.Code, f.Name, f.Manager, f.FundType, f.Currency))
            .FirstOrDefaultAsync(ct);

        if (fund is null)
        {
            return TypedResults.NotFound();
        }

        var today = Today(time);
        var prices = await LoadPrices(db, fundCode, today.AddDays(-400), today, ct);
        var last = prices.Count > 0 ? prices[^1] : null;

        var returns = new FundReturnsDto(
            FundMath.ReturnSince(prices, today.AddMonths(-1)),
            FundMath.ReturnSince(prices, today.AddMonths(-3)),
            FundMath.ReturnSince(prices, new DateOnly(today.Year, 1, 1).AddDays(-1)),
            FundMath.ReturnSince(prices, today.AddYears(-1)));

        return TypedResults.Ok(new FundDetailDto(fund, last?.Date, last?.Price, returns));
    }

    private static async Task<Results<Ok<FundPricesDto>, NotFound>> GetPrices(
        string code, DateOnly? from, DateOnly? to, ClaimsPrincipal user, MarketDbContext db, TimeProvider time, CancellationToken ct)
    {
        var fundCode = code.ToUpperInvariant();
        if (!await db.Funds.AnyAsync(f => f.Code == fundCode, ct))
        {
            return TypedResults.NotFound();
        }

        var today = Today(time);
        var end = to ?? today;
        var start = from ?? end.AddYears(-1);

        // Free plan sees one year back; earlier dates are silently moved forward.
        if (PlanPolicy.For(user.GetPlan()).FundHistoryDays is { } historyDays)
        {
            var earliest = today.AddDays(-historyDays);
            if (start < earliest)
            {
                start = earliest;
            }
        }

        var prices = await LoadPrices(db, fundCode, start, end, ct);
        return TypedResults.Ok(new FundPricesDto(fundCode, start, end, prices));
    }

    private static async Task<Results<Ok<FundMetricsDto>, NotFound, ProblemHttpResult>> GetMetrics(
        string code, ClaimsPrincipal user, MarketDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (!PlanPolicy.For(user.GetPlan()).CanUseMetrics)
        {
            return EventEndpoints.UpgradeRequired("Fund metrics are available on the Pro and Business plans.");
        }

        var fundCode = code.ToUpperInvariant();
        if (!await db.Funds.AnyAsync(f => f.Code == fundCode, ct))
        {
            return TypedResults.NotFound();
        }

        var today = Today(time);
        var oneYearAgo = today.AddYears(-1);
        var prices = await LoadPrices(db, fundCode, oneYearAgo.AddDays(-10), today, ct);
        var window = prices.Where(p => p.Date >= oneYearAgo).ToList();

        return TypedResults.Ok(new FundMetricsDto(
            fundCode,
            window.Count,
            FundMath.ReturnSince(prices, oneYearAgo),
            FundMath.AnnualizedVolatilityPercent(window),
            FundMath.MaxDrawdownPercent(window)));
    }

    private static Task<List<FundPricePoint>> LoadPrices(MarketDbContext db, string code, DateOnly from, DateOnly to, CancellationToken ct) =>
        db.FundPrices
            .AsNoTracking()
            .Where(p => p.FundCode == code && p.Date >= from && p.Date <= to)
            .OrderBy(p => p.Date)
            .Select(p => new FundPricePoint(p.Date, p.Price))
            .ToListAsync(ct);

    private static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
}

/// <summary>
/// Return and risk calculations over a date-ordered price series.
/// </summary>
/// <remarks>
/// Sharpe ratio and USD returns need TCMB rates and are planned for v2 with EVDS.
/// </remarks>
public static class FundMath
{
    private const int TradingDaysPerYear = 252;

    /// <summary>
    /// Percentage change from the last price on or before a date to the latest price.
    /// </summary>
    /// <param name="ascending">Prices ordered by date, oldest first.</param>
    /// <param name="since">The start date.</param>
    /// <returns>The return in percent, or null when there is no price on or before the start date.</returns>
    public static decimal? ReturnSince(IReadOnlyList<FundPricePoint> ascending, DateOnly since)
    {
        var basePoint = ascending.LastOrDefault(p => p.Date <= since);
        if (basePoint is null || basePoint.Price == 0 || ascending.Count == 0)
        {
            return null;
        }

        return Math.Round((ascending[^1].Price / basePoint.Price - 1m) * 100m, 4);
    }

    /// <summary>
    /// Standard deviation of daily log returns, scaled to a year.
    /// </summary>
    /// <param name="ascending">Prices ordered by date, oldest first.</param>
    /// <returns>Volatility in percent, or null with fewer than 20 prices.</returns>
    public static double? AnnualizedVolatilityPercent(IReadOnlyList<FundPricePoint> ascending)
    {
        if (ascending.Count < 20)
        {
            return null;
        }

        var logReturns = ascending
            .Zip(ascending.Skip(1), (a, b) => Math.Log((double)b.Price / (double)a.Price))
            .ToList();
        var mean = logReturns.Average();
        var variance = logReturns.Sum(r => (r - mean) * (r - mean)) / (logReturns.Count - 1);

        return Math.Round(Math.Sqrt(variance) * Math.Sqrt(TradingDaysPerYear) * 100, 4);
    }

    /// <summary>
    /// Largest fall from a running peak.
    /// </summary>
    /// <param name="ascending">Prices ordered by date, oldest first.</param>
    /// <returns>The drawdown as a negative percent, or null for an empty series.</returns>
    public static double? MaxDrawdownPercent(IReadOnlyList<FundPricePoint> ascending)
    {
        if (ascending.Count == 0)
        {
            return null;
        }

        var peak = (double)ascending[0].Price;
        var worst = 0d;
        foreach (var point in ascending)
        {
            var price = (double)point.Price;
            peak = Math.Max(peak, price);
            worst = Math.Min(worst, price / peak - 1);
        }

        return Math.Round(worst * 100, 4);
    }
}
