using Microsoft.EntityFrameworkCore;
using Quartz;
using TrMarket.Data;
using TrMarket.Data.Entities;
using TrMarket.Common.Domain;
using TrMarket.Worker.Sources;

namespace TrMarket.Worker.Jobs;

/// <summary>
/// Updates the fund list and appends the latest daily prices of every fund.
/// </summary>
/// <remarks>
/// Fetches one month per fund so that a missed day or two fills itself in.
/// </remarks>
/// <param name="tefas">TEFAS client.</param>
/// <param name="db">Database.</param>
/// <param name="time">Clock.</param>
/// <param name="logger">Logger.</param>
[DisallowConcurrentExecution]
public sealed class TefasDailyJob(ITefasClient tefas, MarketDbContext db, TimeProvider time, ILogger<TefasDailyJob> logger) : IJob
{
    private static readonly TimeSpan PauseBetweenFunds = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Syncs funds, then prices fund by fund.
    /// </summary>
    /// <param name="context">Quartz execution context.</param>
    /// <returns>A task that completes when all funds are processed.</returns>
    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        var funds = await tefas.GetFundsAsync(ct);
        await UpsertFundsAsync(funds, ct);

        var added = 0;
        foreach (var fund in funds)
        {
            try
            {
                added += await AppendPricesAsync(fund.Code, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One failing fund must not stop the others; tomorrow's one-month window will catch it up.
                logger.LogWarning(ex, "Price fetch failed for fund {Code}", fund.Code);
            }

            await Task.Delay(PauseBetweenFunds, ct);
        }

        logger.LogInformation("TEFAS sync done: {Funds} funds, {Prices} new prices", funds.Count, added);
        context.Result = added;
    }

    private async Task UpsertFundsAsync(IReadOnlyList<TefasFund> funds, CancellationToken ct)
    {
        var existing = await db.Funds.ToDictionaryAsync(f => f.Code, ct);
        var now = time.GetUtcNow();

        foreach (var f in funds.DistinctBy(f => f.Code))
        {
            if (!existing.TryGetValue(f.Code, out var fund))
            {
                fund = new Fund { Code = f.Code, Name = f.Name };
                db.Funds.Add(fund);
            }

            fund.Name = f.Name;
            fund.Manager = f.Manager;
            fund.FundType = f.Type;
            fund.Currency = f.Currency;
            fund.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private async Task<int> AppendPricesAsync(string code, CancellationToken ct)
    {
        var prices = await tefas.GetPricesAsync(code, months: 1, ct);
        if (prices.Count == 0)
        {
            return 0;
        }

        var since = prices.Min(p => p.Date);
        var known = (await db.FundPrices
                .Where(p => p.FundCode == code && p.Date >= since)
                .Select(p => p.Date)
                .ToListAsync(ct))
            .ToHashSet();

        var fresh = prices.Where(p => known.Add(p.Date)).ToList();
        db.FundPrices.AddRange(fresh.Select(p => new FundPrice { FundCode = code, Date = p.Date, Price = p.Price }));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return fresh.Count;
    }
}
