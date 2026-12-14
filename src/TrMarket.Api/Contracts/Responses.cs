using System.Buffers.Text;
using System.Text;
using TrMarket.Common.Contracts;
using TrMarket.Common.Domain;

namespace TrMarket.Api.Contracts;

/// <summary>
/// A page of results with an opaque cursor for the next page.
/// </summary>
public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor);

public sealed record CompanyDto(string Ticker, string Name, string? Sector, string[] Indices);

public sealed record CompanyDetailDto(CompanyDto Company, IReadOnlyList<EventDto> RecentEvents);

public sealed record FundDto(string Code, string Name, string? Manager, string? Type, string Currency);

public sealed record FundReturnsDto(decimal? OneMonth, decimal? ThreeMonths, decimal? YearToDate, decimal? OneYear);

public sealed record FundDetailDto(FundDto Fund, DateOnly? LastPriceDate, decimal? LastPrice, FundReturnsDto ReturnsPercent);

public sealed record FundPricePoint(DateOnly Date, decimal Price);

public sealed record FundPricesDto(string Code, DateOnly From, DateOnly To, IReadOnlyList<FundPricePoint> Prices);

public sealed record FundMetricsDto(string Code, int Observations, decimal? ReturnOneYearPercent, double? VolatilityOneYearPercent, double? MaxDrawdownOneYearPercent);

public sealed record WebhookRequest(string Url, string[]? Types, string[]? Tickers, Importance? MinImportance);

public sealed record WebhookCreatedDto(Guid Id, string Url, string Secret);

public sealed record MeDto(string Username, Plan Plan, ClientRole Role, bool HasApiKey);

public sealed record JobRunDto(string Job, DateTimeOffset StartedAt, DateTimeOffset FinishedAt, bool Succeeded, int Processed, string? Error);

public sealed record ApiKeyCreatedDto(string ApiKey, string Header, string Note);

public sealed record UsageDto(Plan Plan, long UsedToday, long? DailyQuota, long UsedThisMonth, long? MonthlyQuota);

/// <summary>
/// Paging helpers shared by the list endpoints.
/// </summary>
public static class Paging
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 100;

    /// <summary>
    /// Keeps the requested page size within bounds.
    /// </summary>
    /// <param name="limit">The limit from the query string.</param>
    /// <returns>A page size between 1 and MaxLimit.</returns>
    public static int Clamp(int? limit) => Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);

    /// <summary>
    /// Turns take + 1 fetched rows into a page.
    /// </summary>
    /// <param name="rows">Rows fetched with Take(take + 1); the extra row is removed.</param>
    /// <param name="take">The page size.</param>
    /// <param name="cursorOf">Builds the cursor from the last row of the page.</param>
    /// <returns>The page, with a cursor only when more rows exist.</returns>
    public static Page<T> ToPage<T>(List<T> rows, int take, Func<T, string> cursorOf)
    {
        if (rows.Count <= take)
        {
            return new Page<T>(rows, null);
        }

        rows.RemoveAt(take);
        return new Page<T>(rows, cursorOf(rows[^1]));
    }
}

/// <summary>
/// Keyset cursor for the event feed, ordered by publish time then KAP id, newest first.
/// </summary>
public static class EventCursor
{
    /// <summary>
    /// Encodes the position of the last event on a page.
    /// </summary>
    /// <param name="publishedAt">The event's publish time.</param>
    /// <param name="kapDisclosureId">The event's KAP id, the tie breaker.</param>
    /// <returns>An opaque base64url cursor.</returns>
    public static string Encode(DateTimeOffset publishedAt, long kapDisclosureId) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{publishedAt.UtcTicks}:{kapDisclosureId}"));

    /// <summary>
    /// Decodes a cursor produced by Encode.
    /// </summary>
    /// <param name="cursor">The cursor from the query string.</param>
    /// <param name="publishedAt">The decoded publish time.</param>
    /// <param name="kapDisclosureId">The decoded KAP id.</param>
    /// <returns>False when the cursor is malformed.</returns>
    public static bool TryDecode(string cursor, out DateTimeOffset publishedAt, out long kapDisclosureId)
    {
        publishedAt = default;
        kapDisclosureId = 0;
        try
        {
            var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(cursor)).Split(':');
            if (parts.Length != 2 || !long.TryParse(parts[0], out var ticks) || !long.TryParse(parts[1], out kapDisclosureId))
            {
                return false;
            }

            publishedAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
