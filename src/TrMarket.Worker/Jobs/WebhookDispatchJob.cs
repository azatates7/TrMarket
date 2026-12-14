using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Quartz;
using TrMarket.Common;
using TrMarket.Common.Contracts;
using TrMarket.Data;
using TrMarket.Data.Entities;
using TrMarket.Common.Domain;
using TrMarket.Common.Plans;

namespace TrMarket.Worker.Jobs;

/// <summary>
/// Creates webhook deliveries for newly enriched events and sends the ones that are due.
/// </summary>
/// <remarks>
/// A delivery is due after the subscriber's plan delay, so a Developer plan webhook arrives 15 minutes late like its REST feed.
/// Each request carries X-TrMarket-Signature: sha256=HMAC(secret, timestamp + "." + body).
/// </remarks>
/// <param name="db">Database.</param>
/// <param name="httpFactory">Factory for the "webhooks" HTTP client.</param>
/// <param name="time">Clock.</param>
/// <param name="logger">Logger.</param>
[DisallowConcurrentExecution]
public sealed class WebhookDispatchJob(MarketDbContext db, IHttpClientFactory httpFactory, TimeProvider time, ILogger<WebhookDispatchJob> logger) : IJob
{
    public const string HttpClientName = "webhooks";

    private const int FanOutBatchSize = 100;
    private const int DeliveryBatchSize = 50;
    private const int MaxAttempts = 6;

    /// <summary>
    /// Fans out new events, then sends due deliveries.
    /// </summary>
    /// <param name="context">Quartz execution context.</param>
    /// <returns>A task that completes when both steps are saved.</returns>
    public async Task Execute(IJobExecutionContext context)
    {
        await FanOutAsync(context.CancellationToken);

        // Read by JobRunListener for the job history.
        context.Result = await DeliverDueAsync(context.CancellationToken);
    }

    private async Task FanOutAsync(CancellationToken ct)
    {
        var events = await db.Events
            .Where(e => e.EnrichmentStatus == EnrichmentStatus.Done && e.DispatchedAt == null)
            .OrderBy(e => e.PublishedAt)
            .Take(FanOutBatchSize)
            .ToListAsync(ct);

        if (events.Count == 0)
        {
            return;
        }

        // The subscription table is small; matching in memory keeps the array filters simple.
        var subscriptions = await db.WebhookSubscriptions
            .AsNoTracking()
            .Include(s => s.ApiClient)
            .Where(s => s.ApiClient.IsActive)
            .ToListAsync(ct);

        var now = time.GetUtcNow();
        foreach (var e in events)
        {
            foreach (var s in subscriptions.Where(s => Matches(s, e)))
            {
                var due = e.PublishedAt + PlanPolicy.For(s.ApiClient.Plan).EventDelay;
                db.WebhookDeliveries.Add(new WebhookDelivery
                {
                    SubscriptionId = s.Id,
                    EventId = e.Id,
                    NextAttemptAt = due > now ? due : now,
                    CreatedAt = now
                });
            }

            e.DispatchedAt = now;
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private async Task<int> DeliverDueAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var due = await db.WebhookDeliveries
            .Include(d => d.Subscription)
            .Include(d => d.Event)
            .Where(d => d.Status == DeliveryStatus.Pending && d.NextAttemptAt <= now)
            .OrderBy(d => d.NextAttemptAt)
            .Take(DeliveryBatchSize)
            .ToListAsync(ct);

        if (due.Count == 0)
        {
            return 0;
        }

        var tickers = due.Select(d => d.Event.Ticker).OfType<string>().Distinct().ToList();
        var names = await db.Companies
            .Where(c => tickers.Contains(c.Ticker))
            .ToDictionaryAsync(c => c.Ticker, c => c.Name, ct);

        var http = httpFactory.CreateClient(HttpClientName);
        foreach (var delivery in due)
        {
            var companyName = delivery.Event.Ticker is { } ticker && names.TryGetValue(ticker, out var name) ? name : null;
            var payload = JsonSerializer.Serialize(delivery.Event.ToDto(companyName), JsonDefaults.Options);
            var timestamp = now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

            using var request = new HttpRequestMessage(HttpMethod.Post, delivery.Subscription.Url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-TrMarket-Event-Id", delivery.EventId.ToString());
            request.Headers.Add("X-TrMarket-Timestamp", timestamp);
            request.Headers.Add("X-TrMarket-Signature", $"sha256={Sign(delivery.Subscription.Secret, timestamp, payload)}");

            delivery.Attempts++;
            try
            {
                using var response = await http.SendAsync(request, ct);
                if (response.IsSuccessStatusCode)
                {
                    delivery.Status = DeliveryStatus.Delivered;
                    delivery.DeliveredAt = now;
                    delivery.LastError = null;
                }
                else
                {
                    ScheduleRetry(delivery, $"HTTP {(int)response.StatusCode}", now);
                }
            }
            catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
            {
                ScheduleRetry(delivery, ex.Message, now);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Processed {Count} webhook deliveries", due.Count);
        return due.Count;
    }

    private static bool Matches(WebhookSubscription s, DisclosureEvent e) =>
        e.PublishedAt >= s.CreatedAt
        && e.Importance >= s.MinImportance
        && (s.Types.Length == 0 || s.Types.Contains(e.Type))
        && (s.Tickers.Length == 0 || (e.Ticker is not null && s.Tickers.Contains(e.Ticker)));

    /// <summary>
    /// Backs off 2, 4, 8, 16, 32 minutes, then gives up.
    /// </summary>
    /// <param name="delivery">The failed delivery.</param>
    /// <param name="error">What went wrong, kept for support.</param>
    /// <param name="now">Current time.</param>
    private static void ScheduleRetry(WebhookDelivery delivery, string error, DateTimeOffset now)
    {
        delivery.LastError = error.Length > 500 ? error[..500] : error;
        if (delivery.Attempts >= MaxAttempts)
        {
            delivery.Status = DeliveryStatus.Failed;
            return;
        }

        delivery.NextAttemptAt = now + TimeSpan.FromMinutes(Math.Pow(2, delivery.Attempts));
    }

    /// <summary>
    /// Computes the HMAC-SHA256 signature that subscribers verify.
    /// </summary>
    /// <param name="secret">The subscription's secret.</param>
    /// <param name="timestamp">Unix seconds, also sent as X-TrMarket-Timestamp.</param>
    /// <param name="payload">The exact JSON body.</param>
    /// <returns>Lowercase hex signature.</returns>
    private static string Sign(string secret, string timestamp, string payload) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{payload}")));
}
