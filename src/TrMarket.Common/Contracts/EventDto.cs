using TrMarket.Common.Domain;

namespace TrMarket.Common.Contracts;

/// <summary>
/// The public shape of an event, used by both the REST API and the webhook payloads.
/// </summary>
public sealed record EventDto(
    Guid Id,
    string? Ticker,
    string? CompanyName,
    EventType Type,
    Importance Importance,
    DateTimeOffset PublishedAt,
    string Title,
    string? Summary,
    EventFields? Fields,
    EventSourceDto Source,
    TranslationDto Translation);

/// <summary>
/// Where the original disclosure can be read.
/// </summary>
public sealed record EventSourceDto(string Provider, string Url, string OriginalLanguage);

/// <summary>
/// Tells the client whether Title and Summary are a machine translation or the Turkish original.
/// </summary>
public sealed record TranslationDto(bool Available, bool Machine);
