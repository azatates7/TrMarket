extern alias worker;

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TrMarket.Common.Domain;
using TrMarket.Data.Entities;
using worker::TrMarket.Worker.Enrichment;

namespace TrMarket.Tests;

/// <summary>
/// The Qwen request shape and the mapping of model output to typed fields, without calling Qwen.
/// </summary>
public class QwenEnricherTests
{
    [Fact]
    public async Task EnrichAsync_Dividend_MapsFieldsAndKeyDate()
    {
        var handler = new StubHandler(ModelReply("""
            {"type":"dividend","importance":"high","titleEn":"Board proposes TRY 2.50 dividend","summaryEn":"Gross TRY 2.50 per share.",
             "fields":{"grossPerShare":2.5,"netPerShare":2.125,"currency":"TRY","exDate":"2027-01-14","paymentDate":"2027-01-15","status":"proposed"}}
            """));

        var result = await NewEnricher(handler).EnrichAsync(NewDisclosure(), CancellationToken.None);

        Assert.Equal(EventType.Dividend, result.Type);
        Assert.Equal(Importance.High, result.Importance);
        var fields = Assert.IsType<DividendFields>(result.Fields);
        Assert.Equal(2.5m, fields.GrossPerShare);
        Assert.Equal(new DateOnly(2027, 1, 14), result.KeyDate);
    }

    [Fact]
    public async Task EnrichAsync_SendsModelJsonModeAndThinkingOff()
    {
        var handler = new StubHandler(ModelReply("""{"type":"other","importance":"low","titleEn":"T","summaryEn":"S","fields":null}"""));

        await NewEnricher(handler).EnrichAsync(NewDisclosure(), CancellationToken.None);

        using var body = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("qwen4-max", body.RootElement.GetProperty("model").GetString());
        Assert.Equal("json_object", body.RootElement.GetProperty("response_format").GetProperty("type").GetString());
        Assert.False(body.RootElement.GetProperty("enable_thinking").GetBoolean());
    }

    [Fact]
    public async Task EnrichAsync_UnknownType_FallsBackToOther()
    {
        var handler = new StubHandler(ModelReply("""{"type":"stock_split","importance":"medium","titleEn":"T","summaryEn":"S","fields":null}"""));

        var result = await NewEnricher(handler).EnrichAsync(NewDisclosure(), CancellationToken.None);

        Assert.Equal(EventType.Other, result.Type);
        Assert.Null(result.Fields);
    }

    [Fact]
    public async Task EnrichAsync_MissingSummary_Throws()
    {
        var handler = new StubHandler(ModelReply("""{"type":"dividend","importance":"high","titleEn":"T"}"""));

        await Assert.ThrowsAsync<InvalidOperationException>(() => NewEnricher(handler).EnrichAsync(NewDisclosure(), CancellationToken.None));
    }

    private static QwenEnricher NewEnricher(StubHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://qwen.test/v1/") }, Options.Create(new QwenOptions()));

    private static DisclosureEvent NewDisclosure() => new()
    {
        KapDisclosureId = 1,
        TitleTr = "Kâr payı dağıtımı",
        BodyTr = "Hisse başına brüt 2,50 TL kâr payı dağıtılmasına karar verilmiştir.",
        SourceUrl = "https://www.kap.org.tr/tr/Bildirim/1"
    };

    /// <summary>
    /// Wraps the model's JSON in an OpenAI-compatible chat completion response.
    /// </summary>
    /// <param name="content">The JSON the model returns as message content.</param>
    /// <returns>The full response body.</returns>
    private static string ModelReply(string content) =>
        JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content } } } });

    private sealed class StubHandler(string responseBody) : HttpMessageHandler
    {
        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(responseBody, Encoding.UTF8, "application/json") };
        }
    }
}
