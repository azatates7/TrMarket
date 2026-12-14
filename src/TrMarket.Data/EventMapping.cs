using System.Text.Json;
using TrMarket.Common;
using TrMarket.Common.Contracts;
using TrMarket.Common.Domain;
using TrMarket.Data.Entities;

namespace TrMarket.Data;

/// <summary>
/// Maps stored events to their public shape.
/// </summary>
/// <remarks>
/// Lives in Data because it reads the entity; both the API and the Worker (webhooks) use it.
/// </remarks>
public static class EventMapping
{
    /// <summary>
    /// Converts a stored event to the public DTO.
    /// </summary>
    /// <param name="e">The stored event.</param>
    /// <param name="companyName">The company's name, when the ticker is known.</param>
    /// <returns>The English title and summary when enrichment is done, otherwise the Turkish title.</returns>
    public static EventDto ToDto(this DisclosureEvent e, string? companyName)
    {
        var translated = e.EnrichmentStatus == EnrichmentStatus.Done && e.TitleEn is not null;
        var fields = e.FieldsJson is null ? null : JsonSerializer.Deserialize<EventFields>(e.FieldsJson, JsonDefaults.Options);

        return new EventDto(
            e.Id,
            e.Ticker,
            companyName,
            e.Type,
            e.Importance,
            e.PublishedAt,
            translated ? e.TitleEn! : e.TitleTr,
            translated ? e.SummaryEn : null,
            fields,
            new EventSourceDto("KAP", e.SourceUrl, "tr"),
            new TranslationDto(translated, translated));
    }
}
