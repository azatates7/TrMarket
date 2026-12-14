using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TrMarket.Api.Auth;
using TrMarket.Api.Contracts;
using TrMarket.Api.Usage;
using TrMarket.Data;
using TrMarket.Data.Entities;
using TrMarket.Common.Domain;
using TrMarket.Common.Plans;

namespace TrMarket.Api.Endpoints;

/// <summary>
/// Webhook subscriptions and usage of the calling client.
/// </summary>
public static class AccountEndpoints
{
    /// <summary>
    /// Maps the account endpoints onto the v1 group.
    /// </summary>
    /// <param name="group">The authenticated v1 route group.</param>
    /// <returns>The same group.</returns>
    public static RouteGroupBuilder MapAccountEndpoints(this RouteGroupBuilder group)
    {
        group.MapPost("/webhooks", CreateWebhook);
        group.MapDelete("/webhooks/{id:guid}", DeleteWebhook);
        group.MapGet("/me", GetMe);
        group.MapGet("/usage", GetUsage);
        group.MapPost("/account/api-key", CreateApiKey);
        group.MapDelete("/account/api-key", RevokeApiKey);
        return group;
    }

    /// <summary>
    /// Creates the client's API key, replacing any previous one.
    /// </summary>
    /// <remarks>
    /// The key is returned once and only its hash is stored.
    /// The old key stops working immediately because its cache entry is removed.
    /// </remarks>
    /// <param name="user">The caller, authenticated by JWT or by its current API key.</param>
    /// <param name="db">Database.</param>
    /// <param name="cache">API key lookup cache.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The new key, or 404 when the client no longer exists.</returns>
    private static async Task<Results<Ok<ApiKeyCreatedDto>, NotFound>> CreateApiKey(
        ClaimsPrincipal user, MarketDbContext db, IMemoryCache cache, CancellationToken ct)
    {
        var clientId = user.GetClientId();
        var client = await db.ApiClients.FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client is null)
        {
            return TypedResults.NotFound();
        }

        var oldHash = client.ApiKeyHash;
        var (key, hash) = ApiKeys.Generate();
        client.ApiKeyHash = hash;
        await db.SaveChangesAsync(ct);

        if (oldHash is not null)
        {
            cache.Remove(ApiKeys.CacheKey(oldHash));
        }

        return TypedResults.Ok(new ApiKeyCreatedDto(key, ApiKeyAuthenticationHandler.HeaderName, "Store this key now; it is not shown again."));
    }

    /// <summary>
    /// Removes the client's API key; JWT login keeps working.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <param name="db">Database.</param>
    /// <param name="cache">API key lookup cache.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>204 when a key was removed, 404 when there was none.</returns>
    private static async Task<Results<NoContent, NotFound>> RevokeApiKey(
        ClaimsPrincipal user, MarketDbContext db, IMemoryCache cache, CancellationToken ct)
    {
        var clientId = user.GetClientId();
        var client = await db.ApiClients.FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client?.ApiKeyHash is not { } oldHash)
        {
            return TypedResults.NotFound();
        }

        client.ApiKeyHash = null;
        await db.SaveChangesAsync(ct);
        cache.Remove(ApiKeys.CacheKey(oldHash));

        return TypedResults.NoContent();
    }

    private static async Task<Results<Created<WebhookCreatedDto>, ValidationProblem, ProblemHttpResult>> CreateWebhook(
        WebhookRequest request, ClaimsPrincipal user, MarketDbContext db, TimeProvider time, CancellationToken ct)
    {
        var clientId = user.GetClientId()!.Value;
        var policy = PlanPolicy.For(user.GetPlan());
        if (policy.MaxWebhooks == 0)
        {
            return EventEndpoints.UpgradeRequired("Webhooks are available from the Developer plan.");
        }

        var existing = await db.WebhookSubscriptions.CountAsync(s => s.ApiClientId == clientId, ct);
        if (existing >= policy.MaxWebhooks)
        {
            return EventEndpoints.UpgradeRequired($"Your plan allows {policy.MaxWebhooks} webhook subscriptions.");
        }

        var errors = new Dictionary<string, string[]>();
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            errors["url"] = ["An absolute https URL is required."];
        }

        var types = new List<EventType>();
        foreach (var name in request.Types ?? [])
        {
            if (EventTypeNames.TryParse(name, out var type))
            {
                types.Add(type);
            }
            else
            {
                errors["types"] = [$"Unknown event type '{name}'."];
            }
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var subscription = new WebhookSubscription
        {
            ApiClientId = clientId,
            Url = uri!.ToString(),
            Secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)),
            Types = types.Distinct().ToArray(),
            Tickers = (request.Tickers ?? []).Select(t => t.ToUpperInvariant()).Distinct().ToArray(),
            MinImportance = request.MinImportance ?? Importance.Low,
            CreatedAt = time.GetUtcNow()
        };

        db.WebhookSubscriptions.Add(subscription);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created(
            $"/v1/webhooks/{subscription.Id}",
            new WebhookCreatedDto(subscription.Id, subscription.Url, subscription.Secret));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteWebhook(
        Guid id, ClaimsPrincipal user, MarketDbContext db, CancellationToken ct)
    {
        var clientId = user.GetClientId()!.Value;
        var deleted = await db.WebhookSubscriptions
            .Where(s => s.Id == id && s.ApiClientId == clientId)
            .ExecuteDeleteAsync(ct);

        return deleted == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    /// <summary>
    /// The caller's account, for the web UI header and account page.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <param name="db">Database.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Username, plan, role and whether an API key exists; 404 when the client no longer exists.</returns>
    private static async Task<Results<Ok<MeDto>, NotFound>> GetMe(ClaimsPrincipal user, MarketDbContext db, CancellationToken ct)
    {
        var clientId = user.GetClientId();
        var me = await db.ApiClients
            .AsNoTracking()
            .Where(c => c.Id == clientId)
            .Select(c => new MeDto(c.Username, c.Plan, c.Role, c.ApiKeyHash != null))
            .FirstOrDefaultAsync(ct);

        return me is null ? TypedResults.NotFound() : TypedResults.Ok(me);
    }

    private static async Task<Ok<UsageDto>> GetUsage(
        ClaimsPrincipal user, IUsageStore usageStore, TimeProvider time, CancellationToken ct)
    {
        var plan = user.GetPlan();
        var policy = PlanPolicy.For(plan);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var usage = await usageStore.GetAsync(user.GetClientId()!.Value, today, ct);

        return TypedResults.Ok(new UsageDto(plan, usage.Today, policy.DailyQuota, usage.Month, policy.MonthlyQuota));
    }
}
