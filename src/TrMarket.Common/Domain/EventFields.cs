using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrMarket.Common.Domain;

/// <summary>
/// Structured values extracted from a disclosure, one record per event type.
/// </summary>
/// <remarks>
/// The "kind" discriminator lets clients switch on the shape without reading the event type.
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(DividendFields), "dividend")]
[JsonDerivedType(typeof(CapitalIncreaseFields), "capital_increase")]
[JsonDerivedType(typeof(ShareBuybackFields), "share_buyback")]
public abstract record EventFields;

/// <summary>
/// Cash dividend details.
/// </summary>
public sealed record DividendFields(
    decimal? GrossPerShare,
    decimal? NetPerShare,
    string? Currency,
    DateOnly? ExDate,
    DateOnly? PaymentDate,
    string? Status) : EventFields;

/// <summary>
/// Rights issue (bedelli) or bonus issue (bedelsiz) details.
/// </summary>
public sealed record CapitalIncreaseFields(
    decimal? RatePercent,
    decimal? CurrentCapital,
    decimal? TargetCapital,
    decimal? PricePerShare,
    DateOnly? RightsStart,
    DateOnly? RightsEnd,
    string? Status) : EventFields;

/// <summary>
/// Share buyback (geri alım) transaction details.
/// </summary>
public sealed record ShareBuybackFields(
    decimal? Quantity,
    decimal? AveragePrice,
    decimal? TotalAmount,
    DateOnly? TradeDate) : EventFields;

/// <summary>
/// Maps event types to and from their public snake_case names.
/// </summary>
public static class EventTypeNames
{
    private static readonly Dictionary<string, EventType> ByName =
        Enum.GetValues<EventType>().ToDictionary(ToName, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Returns the public name of an event type.
    /// </summary>
    /// <param name="type">The event type.</param>
    /// <returns>The snake_case name, for example capital_increase_rights.</returns>
    public static string ToName(EventType type) => JsonNamingPolicy.SnakeCaseLower.ConvertName(type.ToString());

    /// <summary>
    /// Parses a public event type name, ignoring case.
    /// </summary>
    /// <param name="value">The snake_case name from a query string or LLM output.</param>
    /// <param name="type">The parsed event type when the name is known.</param>
    /// <returns>True when the name is a known event type.</returns>
    public static bool TryParse(string? value, out EventType type) => ByName.TryGetValue(value ?? string.Empty, out type);
}
