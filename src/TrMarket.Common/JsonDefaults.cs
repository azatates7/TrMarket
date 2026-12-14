using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrMarket.Common;

/// <summary>
/// The one JSON configuration used by the API responses, the webhook payloads and the stored event fields.
/// </summary>
public static class JsonDefaults
{
    /// <summary>
    /// Shared options for code that serializes outside ASP.NET Core.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = Apply(new JsonSerializerOptions(JsonSerializerDefaults.Web));

    /// <summary>
    /// Applies the shared settings to an options instance.
    /// </summary>
    /// <param name="options">The options to change, for example ASP.NET Core's HTTP JSON options.</param>
    /// <returns>The same options instance.</returns>
    public static JsonSerializerOptions Apply(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.AllowOutOfOrderMetadataProperties = true;
        return options;
    }
}
