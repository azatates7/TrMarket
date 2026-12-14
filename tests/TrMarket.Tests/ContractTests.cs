using System.Text.Json;
using TrMarket.Api.Contracts;
using TrMarket.Common;
using TrMarket.Common.Domain;
using TrMarket.Data;
using TrMarket.Data.Entities;

namespace TrMarket.Tests;

/// <summary>
/// The public contract: cursor format, event type names and the event JSON shape.
/// </summary>
public class ContractTests
{
    [Fact]
    public void EventCursor_RoundTrips()
    {
        var at = new DateTimeOffset(2026, 12, 10, 12, 30, 15, 123, TimeSpan.Zero);

        var cursor = EventCursor.Encode(at, 987654);

        Assert.True(EventCursor.TryDecode(cursor, out var decodedAt, out var decodedId));
        Assert.Equal(at, decodedAt);
        Assert.Equal(987654, decodedId);
    }

    [Theory]
    [InlineData("not base64 !")]
    [InlineData("bm90LWEtY3Vyc29y")] // "not-a-cursor"
    public void EventCursor_Malformed_ReturnsFalse(string cursor)
    {
        Assert.False(EventCursor.TryDecode(cursor, out _, out _));
    }

    [Theory]
    [InlineData(EventType.Dividend, "dividend")]
    [InlineData(EventType.CapitalIncreaseRights, "capital_increase_rights")]
    [InlineData(EventType.ShareBuyback, "share_buyback")]
    public void EventTypeNames_UsesSnakeCase_AndParsesBack(EventType type, string name)
    {
        Assert.Equal(name, EventTypeNames.ToName(type));
        Assert.True(EventTypeNames.TryParse(name.ToUpperInvariant(), out var parsed));
        Assert.Equal(type, parsed);
    }

    [Fact]
    public void EventTypeNames_Unknown_ReturnsFalse()
    {
        Assert.False(EventTypeNames.TryParse("stock_split_maybe", out _));
    }

    [Fact]
    public void ToDto_NotEnriched_FallsBackToTurkishTitle()
    {
        var e = NewEvent(EnrichmentStatus.Failed);

        var dto = e.ToDto("Example Holding");

        Assert.Equal(e.TitleTr, dto.Title);
        Assert.Null(dto.Summary);
        Assert.False(dto.Translation.Available);
    }

    [Fact]
    public void ToDto_StoredFields_SerializeWithKindDiscriminator()
    {
        var e = NewEvent(EnrichmentStatus.Done);
        e.FieldsJson = JsonSerializer.Serialize<EventFields>(
            new DividendFields(2.5m, 2.125m, "TRY", new DateOnly(2027, 1, 14), new DateOnly(2027, 1, 15), "proposed"),
            JsonDefaults.Options);

        var json = JsonSerializer.Serialize(e.ToDto(null), JsonDefaults.Options);

        Assert.Contains("\"kind\":\"dividend\"", json);
        Assert.Contains("\"type\":\"dividend\"", json);
        Assert.Contains("\"exDate\":\"2027-01-14\"", json);
    }

    private static DisclosureEvent NewEvent(EnrichmentStatus status) => new()
    {
        KapDisclosureId = 1,
        Ticker = "XYZ",
        PublishedAt = DateTimeOffset.UtcNow,
        TitleTr = "Kâr payı dağıtımı",
        BodyTr = "...",
        SourceUrl = "https://www.kap.org.tr/tr/Bildirim/1",
        Type = EventType.Dividend,
        TitleEn = status == EnrichmentStatus.Done ? "Dividend" : null,
        SummaryEn = status == EnrichmentStatus.Done ? "Summary." : null,
        EnrichmentStatus = status
    };
}
