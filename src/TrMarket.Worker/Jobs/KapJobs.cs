using Microsoft.EntityFrameworkCore;
using Quartz;
using TrMarket.Data;
using TrMarket.Data.Entities;
using TrMarket.Common.Domain;
using TrMarket.Worker.Sources;

namespace TrMarket.Worker.Jobs;

/// <summary>
/// Pulls new KAP disclosures every minute and stores them as pending events.
/// </summary>
/// <param name="kap">KAP client.</param>
/// <param name="db">Database.</param>
/// <param name="time">Clock.</param>
/// <param name="logger">Logger.</param>
[DisallowConcurrentExecution]
public sealed class KapIngestJob(IKapClient kap, MarketDbContext db, TimeProvider time, ILogger<KapIngestJob> logger) : IJob
{
    /// <summary>
    /// Stores disclosures newer than the highest stored KAP id.
    /// </summary>
    /// <param name="context">Quartz execution context.</param>
    /// <returns>A task that completes when the new disclosures are saved.</returns>
    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        var lastId = await db.Events.MaxAsync(e => (long?)e.KapDisclosureId, ct) ?? 0;
        var disclosures = await kap.GetDisclosuresAfterAsync(lastId, ct);

        var now = time.GetUtcNow();
        var added = 0;
        foreach (var d in disclosures.Where(d => d.Id > lastId).DistinctBy(d => d.Id))
        {
            db.Events.Add(new DisclosureEvent
            {
                KapDisclosureId = d.Id,
                Ticker = d.Ticker?.ToUpperInvariant(),
                PublishedAt = d.PublishedAt.ToUniversalTime(), // Npgsql only writes UTC offsets to timestamptz.
                IngestedAt = now,
                TitleTr = d.Title,
                BodyTr = d.Body,
                SourceUrl = d.Url
            });
            added++;
        }

        if (added > 0)
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Stored {Count} new KAP disclosures after id {LastId}", added, lastId);
        }

        // Read by JobRunListener for the job history.
        context.Result = added;
    }
}

/// <summary>
/// Refreshes the company list and index memberships once a day.
/// </summary>
/// <param name="kap">KAP client.</param>
/// <param name="db">Database.</param>
/// <param name="time">Clock.</param>
/// <param name="logger">Logger.</param>
[DisallowConcurrentExecution]
public sealed class KapCompanySyncJob(IKapClient kap, MarketDbContext db, TimeProvider time, ILogger<KapCompanySyncJob> logger) : IJob
{
    /// <summary>
    /// Inserts new companies and updates existing ones.
    /// </summary>
    /// <param name="context">Quartz execution context.</param>
    /// <returns>A task that completes when the list is saved.</returns>
    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        var companies = await kap.GetCompaniesAsync(ct);
        var existing = await db.Companies.ToDictionaryAsync(c => c.Ticker, ct);
        var now = time.GetUtcNow();

        foreach (var c in companies.DistinctBy(c => c.Ticker.ToUpperInvariant()))
        {
            var ticker = c.Ticker.ToUpperInvariant();
            if (!existing.TryGetValue(ticker, out var company))
            {
                company = new Company { Ticker = ticker, Name = c.Name };
                db.Companies.Add(company);
            }

            company.Name = c.Name;
            company.Sector = c.Sector;
            company.Indices = c.Indices.Select(i => i.ToUpperInvariant()).ToArray();
            company.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Synced {Count} companies", companies.Count);
        context.Result = companies.Count;
    }
}
