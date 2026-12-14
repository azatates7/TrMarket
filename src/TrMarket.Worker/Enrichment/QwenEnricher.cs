using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TrMarket.Common;
using TrMarket.Common.Domain;
using TrMarket.Data.Entities;

namespace TrMarket.Worker.Enrichment;

/// <summary>
/// Turns a Turkish disclosure into an English title, summary, type and typed fields.
/// </summary>
public interface IEnricher
{
    /// <summary>
    /// Enriches one disclosure.
    /// </summary>
    /// <param name="disclosure">The stored disclosure with its Turkish text.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The enrichment result; throws when the model output is unusable.</returns>
    Task<EnrichmentResult> EnrichAsync(DisclosureEvent disclosure, CancellationToken ct);
}

public sealed record EnrichmentResult(
    EventType Type,
    Importance Importance,
    string TitleEn,
    string SummaryEn,
    EventFields? Fields,
    DateOnly? KeyDate);

/// <summary>
/// Qwen settings, bound from the "Qwen" configuration section.
/// </summary>
public sealed class QwenOptions
{
    public const string SectionName = "Qwen";

    /// <summary>
    /// OpenAI-compatible base URL, ending with a slash.
    /// </summary>
    public string BaseUrl { get; set; } = "https://dashscope-intl.aliyuncs.com/compatible-mode/v1/";

    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "qwen4-max";

    /// <summary>
    /// Qwen4-Max thinks by default; extraction does not need it and thinking tokens are billed as output.
    /// </summary>
    public bool EnableThinking { get; set; }

    public int MaxInputChars { get; set; } = 12_000;
}

/// <summary>
/// Enricher backed by Qwen4 through the OpenAI-compatible Chat Completions API in JSON mode.
/// </summary>
/// <remarks>
/// Any OpenAI-compatible endpoint works by changing BaseUrl and Model, for example a self-hosted Qwen4 open-weight model behind Ollama or vLLM.
/// </remarks>
/// <param name="http">HTTP client with the base address and Bearer API key.</param>
/// <param name="options">Model name and limits.</param>
public sealed class QwenEnricher(HttpClient http, IOptions<QwenOptions> options) : IEnricher
{
    /// <inheritdoc />
    public async Task<EnrichmentResult> EnrichAsync(DisclosureEvent disclosure, CancellationToken ct)
    {
        var o = options.Value;
        var body = disclosure.BodyTr.Length > o.MaxInputChars ? disclosure.BodyTr[..o.MaxInputChars] : disclosure.BodyTr;

        var request = new
        {
            model = o.Model,
            messages = new[]
            {
                new { role = "system", content = EnrichmentPrompt.System },
                new { role = "user", content = EnrichmentPrompt.User(disclosure.TitleTr, body) }
            },
            response_format = new { type = "json_object" },
            temperature = 0.1,
            enable_thinking = o.EnableThinking
        };

        using var response = await http.PostAsJsonAsync("chat/completions", request, ct);
        response.EnsureSuccessStatusCode();

        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var text = document.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        var output = JsonSerializer.Deserialize<ModelOutput>(text ?? string.Empty, JsonDefaults.Options)
            ?? throw new InvalidOperationException("Model returned an empty JSON document.");

        return Map(output);
    }

    /// <summary>
    /// Validates the model output and converts it to typed fields.
    /// </summary>
    /// <param name="output">The parsed model output.</param>
    /// <returns>The enrichment result.</returns>
    private static EnrichmentResult Map(ModelOutput output)
    {
        if (string.IsNullOrWhiteSpace(output.TitleEn) || string.IsNullOrWhiteSpace(output.SummaryEn))
        {
            throw new InvalidOperationException("Model output is missing titleEn or summaryEn.");
        }

        var type = EventTypeNames.TryParse(output.Type, out var parsedType) ? parsedType : EventType.Other;
        var importance = Enum.TryParse<Importance>(output.Importance, ignoreCase: true, out var parsedImportance) ? parsedImportance : Importance.Low;

        EventFields? fields = null;
        DateOnly? keyDate = null;
        if (output.Fields is { ValueKind: JsonValueKind.Object } raw)
        {
            switch (type)
            {
                case EventType.Dividend:
                    var dividend = raw.Deserialize<DividendFields>(JsonDefaults.Options);
                    (fields, keyDate) = (dividend, dividend?.ExDate);
                    break;
                case EventType.CapitalIncreaseRights or EventType.CapitalIncreaseBonus:
                    var increase = raw.Deserialize<CapitalIncreaseFields>(JsonDefaults.Options);
                    (fields, keyDate) = (increase, increase?.RightsStart);
                    break;
                case EventType.ShareBuyback:
                    var buyback = raw.Deserialize<ShareBuybackFields>(JsonDefaults.Options);
                    (fields, keyDate) = (buyback, buyback?.TradeDate);
                    break;
            }
        }

        return new EnrichmentResult(type, importance, output.TitleEn.Trim(), output.SummaryEn.Trim(), fields, keyDate);
    }

    private sealed record ModelOutput(string? Type, string? Importance, string? TitleEn, string? SummaryEn, JsonElement? Fields);
}

/// <summary>
/// The instructions sent with every disclosure.
/// </summary>
/// <remarks>
/// Kept in one place so prompt changes are easy to review and version.
/// </remarks>
public static class EnrichmentPrompt
{
    public const string System =
        """
        You convert Turkish public company disclosures (KAP) into structured English data for international investors.
        Return only a JSON object with these keys:
          "type": one of dividend, capital_increase_rights, capital_increase_bonus, share_buyback, merger_acquisition, board_change, financial_report, material_event, insider_trade, other
          "importance": low, medium or high (high = likely to move the share price)
          "titleEn": an English headline of at most 15 words
          "summaryEn": an English summary of 1 to 3 sentences with the key numbers and dates
          "fields": an object for dividend, capital increase and share buyback types, otherwise null
        Field shapes (use null for anything not stated; dates as YYYY-MM-DD; numbers without thousand separators):
          dividend: { "grossPerShare", "netPerShare", "currency", "exDate", "paymentDate", "status": "proposed" | "approved" | "paid" }
          capital increase: { "ratePercent", "currentCapital", "targetCapital", "pricePerShare", "rightsStart", "rightsEnd", "status" }
          share buyback: { "quantity", "averagePrice", "totalAmount", "tradeDate" }
        Never invent numbers or dates that are not in the text.
        """;

    /// <summary>
    /// Builds the user message for one disclosure.
    /// </summary>
    /// <param name="titleTr">The Turkish title.</param>
    /// <param name="bodyTr">The Turkish body, already truncated.</param>
    /// <returns>The user message text.</returns>
    public static string User(string titleTr, string bodyTr) =>
        $"""
        Title: {titleTr}

        Text:
        {bodyTr}
        """;
}
