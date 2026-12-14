using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Quartz;
using TrMarket.Common;
using TrMarket.Data;
using TrMarket.Data.Entities;
using TrMarket.Common.Domain;
using TrMarket.Worker.Enrichment;

namespace TrMarket.Worker.Jobs;

/// <summary>
/// Translates and structures pending disclosures, oldest first.
/// </summary>
/// <remarks>
/// Each disclosure is sent to the LLM once; the result is stored and served to every client.
/// After three failures the event is marked Failed and served with its Turkish title.
/// </remarks>
/// <param name="db">Database.</param>
/// <param name="enricher">LLM-backed enricher.</param>
/// <param name="time">Clock.</param>
/// <param name="logger">Logger.</param>
[DisallowConcurrentExecution]
public sealed class EnrichmentJob(MarketDbContext db, IEnricher enricher, TimeProvider time, ILogger<EnrichmentJob> logger) : IJob
{
    private const int BatchSize = 10;
    private const int MaxAttempts = 3;

    /// <summary>
    /// Enriches up to one batch of pending events.
    /// </summary>
    /// <param name="context">Quartz execution context.</param>
    /// <returns>A task that completes when the batch is saved.</returns>
    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        var pending = await db.Events
            .Where(e => e.EnrichmentStatus == EnrichmentStatus.Pending)
            .OrderBy(e => e.PublishedAt)
            .Take(BatchSize)
            .ToListAsync(ct);

        var done = 0;
        foreach (var e in pending)
        {
            try
            {
                var result = await enricher.EnrichAsync(e, ct);
                e.Type = result.Type;
                e.Importance = result.Importance;
                e.TitleEn = result.TitleEn;
                e.SummaryEn = result.SummaryEn;
                e.FieldsJson = result.Fields is null ? null : JsonSerializer.Serialize<EventFields>(result.Fields, JsonDefaults.Options);
                e.KeyDate = result.KeyDate;
                e.EnrichmentStatus = EnrichmentStatus.Done;
                e.EnrichedAt = time.GetUtcNow();
                done++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                e.EnrichmentAttempts++;
                if (e.EnrichmentAttempts >= MaxAttempts)
                {
                    e.EnrichmentStatus = EnrichmentStatus.Failed;
                }

                logger.LogWarning(ex, "Enrichment failed for KAP {KapId} (attempt {Attempt})", e.KapDisclosureId, e.EnrichmentAttempts);
            }

            await db.SaveChangesAsync(ct);
        }

        // Read by JobRunListener for the job history; failed attempts are not counted.
        context.Result = done;
    }
}
