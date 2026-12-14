using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TrMarket.Api.Auth;
using TrMarket.Api.Contracts;
using TrMarket.Common.Contracts;
using TrMarket.Data;
using TrMarket.Data.Entities;
using TrMarket.Common.Domain;
using TrMarket.Common.Plans;

namespace TrMarket.Api.Endpoints;

/// <summary>
/// Companies, the event feed and the dividend calendar.
/// </summary>
public static class EventEndpoints
{
    private const int RecentEventCount = 10;

    /// <summary>
    /// Maps the KAP endpoints onto the v1 group.
    /// </summary>
    /// <param name="group">The authenticated v1 route group.</param>
    /// <returns>The same group.</returns>
    public static RouteGroupBuilder MapEventEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/companies", ListCompanies);
        group.MapGet("/companies/{ticker}", GetCompany);
        group.MapGet("/events", ListEvents);
        group.MapGet("/events/{id:guid}", GetEvent);
        group.MapGet("/calendar/dividends", GetDividendCalendar);
        return group;
    }

    private static async Task<Ok<Page<CompanyDto>>> ListCompanies(
        string? index, string? cursor, int? limit, MarketDbContext db, CancellationToken ct)
    {
        var take = Paging.Clamp(limit);
        var query = db.Companies.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(index))
        {
            var indexCode = index.ToUpperInvariant();
            query = query.Where(c => c.Indices.Contains(indexCode));
        }

        if (!string.IsNullOrWhiteSpace(cursor))
        {
            query = query.Where(c => string.Compare(c.Ticker, cursor) > 0);
        }

        var rows = await query
            .OrderBy(c => c.Ticker)
            .Take(take + 1)
            .Select(c => new CompanyDto(c.Ticker, c.Name, c.Sector, c.Indices))
            .ToListAsync(ct);

        return TypedResults.Ok(Paging.ToPage(rows, take, c => c.Ticker));
    }

    private static async Task<Results<Ok<CompanyDetailDto>, NotFound>> GetCompany(
        string ticker, ClaimsPrincipal user, MarketDbContext db, TimeProvider time, CancellationToken ct)
    {
        var code = ticker.ToUpperInvariant();
        var company = await db.Companies
            .AsNoTracking()
            .Where(c => c.Ticker == code)
            .Select(c => new CompanyDto(c.Ticker, c.Name, c.Sector, c.Indices))
            .FirstOrDefaultAsync(ct);

        if (company is null)
        {
            return TypedResults.NotFound();
        }

        var events = await VisibleEvents(db, user, time)
            .Where(e => e.Ticker == code)
            .OrderByDescending(e => e.PublishedAt)
            .ThenByDescending(e => e.KapDisclosureId)
            .Take(RecentEventCount)
            .ToListAsync(ct);

        return TypedResults.Ok(new CompanyDetailDto(company, events.Select(e => e.ToDto(company.Name)).ToList()));
    }

    private static async Task<Results<Ok<Page<EventDto>>, ValidationProblem>> ListEvents(
        string? ticker,
        string? type,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? index,
        string? cursor,
        int? limit,
        ClaimsPrincipal user,
        MarketDbContext db,
        TimeProvider time,
        CancellationToken ct)
    {
        var query = VisibleEvents(db, user, time);

        if (!string.IsNullOrWhiteSpace(type))
        {
            if (!EventTypeNames.TryParse(type, out var eventType))
            {
                return Invalid("type", $"Unknown event type '{type}'.");
            }

            query = query.Where(e => e.Type == eventType);
        }

        if (!string.IsNullOrWhiteSpace(ticker))
        {
            var code = ticker.ToUpperInvariant();
            query = query.Where(e => e.Ticker == code);
        }

        if (!string.IsNullOrWhiteSpace(index))
        {
            var indexCode = index.ToUpperInvariant();
            query = query.Where(e => db.Companies.Any(c => c.Ticker == e.Ticker && c.Indices.Contains(indexCode)));
        }

        if (from is { } fromValue)
        {
            var fromUtc = fromValue.ToUniversalTime();
            query = query.Where(e => e.PublishedAt >= fromUtc);
        }

        if (to is { } toValue)
        {
            var toUtc = toValue.ToUniversalTime();
            query = query.Where(e => e.PublishedAt <= toUtc);
        }

        if (!string.IsNullOrWhiteSpace(cursor))
        {
            if (!EventCursor.TryDecode(cursor, out var at, out var kapId))
            {
                return Invalid("cursor", "Malformed cursor.");
            }

            query = query.Where(e => e.PublishedAt < at || (e.PublishedAt == at && e.KapDisclosureId < kapId));
        }

        var take = Paging.Clamp(limit);
        var rows = await query
            .OrderByDescending(e => e.PublishedAt)
            .ThenByDescending(e => e.KapDisclosureId)
            .Take(take + 1)
            .Select(e => new
            {
                Event = e,
                CompanyName = db.Companies.Where(c => c.Ticker == e.Ticker).Select(c => c.Name).FirstOrDefault()
            })
            .ToListAsync(ct);

        var hasMore = rows.Count > take;
        if (hasMore)
        {
            rows.RemoveAt(take);
        }

        var items = rows.Select(r => r.Event.ToDto(r.CompanyName)).ToList();
        var next = hasMore ? EventCursor.Encode(rows[^1].Event.PublishedAt, rows[^1].Event.KapDisclosureId) : null;
        return TypedResults.Ok(new Page<EventDto>(items, next));
    }

    private static async Task<Results<Ok<EventDto>, NotFound>> GetEvent(
        Guid id, ClaimsPrincipal user, MarketDbContext db, TimeProvider time, CancellationToken ct)
    {
        var row = await VisibleEvents(db, user, time)
            .Where(e => e.Id == id)
            .Select(e => new
            {
                Event = e,
                CompanyName = db.Companies.Where(c => c.Ticker == e.Ticker).Select(c => c.Name).FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);

        if (row is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(row.Event.ToDto(row.CompanyName));
    }

    private static async Task<Results<Ok<IReadOnlyList<EventDto>>, ProblemHttpResult>> GetDividendCalendar(
        DateOnly? from, int? days, ClaimsPrincipal user, MarketDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (!PlanPolicy.For(user.GetPlan()).CanUseCalendar)
        {
            return UpgradeRequired("The dividend calendar is available on the Pro and Business plans.");
        }

        var start = from ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var end = start.AddDays(Math.Clamp(days ?? 90, 1, 365));

        var rows = await VisibleEvents(db, user, time)
            .Where(e => e.Type == EventType.Dividend && e.KeyDate >= start && e.KeyDate <= end)
            .OrderBy(e => e.KeyDate)
            .Take(500)
            .Select(e => new
            {
                Event = e,
                CompanyName = db.Companies.Where(c => c.Ticker == e.Ticker).Select(c => c.Name).FirstOrDefault()
            })
            .ToListAsync(ct);

        IReadOnlyList<EventDto> items = rows.Select(r => r.Event.ToDto(r.CompanyName)).ToList();
        return TypedResults.Ok(items);
    }

    /// <summary>
    /// Events the caller may see: enrichment attempted and older than the plan's delay.
    /// </summary>
    /// <remarks>
    /// Pending events are hidden for the minute or so until enrichment runs.
    /// Failed ones are shown with their Turkish title.
    /// </remarks>
    /// <param name="db">The database.</param>
    /// <param name="user">The caller, whose plan sets the delay.</param>
    /// <param name="time">Clock.</param>
    /// <returns>A no-tracking query over visible events.</returns>
    private static IQueryable<DisclosureEvent> VisibleEvents(MarketDbContext db, ClaimsPrincipal user, TimeProvider time)
    {
        var visibleUntil = time.GetUtcNow() - PlanPolicy.For(user.GetPlan()).EventDelay;
        return db.Events
            .AsNoTracking()
            .Where(e => e.EnrichmentStatus != EnrichmentStatus.Pending && e.PublishedAt <= visibleUntil);
    }

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    internal static ProblemHttpResult UpgradeRequired(string detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Upgrade required.", detail: detail);
}
