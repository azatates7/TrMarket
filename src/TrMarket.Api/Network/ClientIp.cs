using Microsoft.Extensions.Options;

namespace TrMarket.Api.Network;

/// <summary>
/// Network settings, bound from the "Network" section.
/// </summary>
public sealed class NetworkOptions
{
    public const string Section = "Network";

    /// <summary>
    /// Read the client IP from CF-Connecting-IP; true only when the API is reachable solely through Cloudflare.
    /// </summary>
    /// <remarks>
    /// Same switch as MatchForecast's RateLimiting:TrustCloudflareHeader.
    /// Behind Cloudflare, cloudflared and nginx, the connection address is the proxy container for every request.
    /// Left false where the API is directly reachable, because anyone could then send a fake CF-Connecting-IP.
    /// </remarks>
    public bool TrustCloudflareHeader { get; set; }
}

/// <summary>
/// Resolves the caller's IP for rate limiting.
/// </summary>
public static class ClientIp
{
    public const string CloudflareHeader = "CF-Connecting-IP";

    /// <summary>
    /// Returns the real client IP behind Cloudflare when trusted, otherwise the connection address.
    /// </summary>
    /// <param name="http">The HTTP context.</param>
    /// <returns>An IP address string, or "unknown".</returns>
    public static string Of(HttpContext http)
    {
        var trust = http.RequestServices.GetRequiredService<IOptions<NetworkOptions>>().Value.TrustCloudflareHeader;
        if (trust && http.Request.Headers.TryGetValue(CloudflareHeader, out var cfIp) && !string.IsNullOrWhiteSpace(cfIp))
        {
            return cfIp.ToString();
        }

        return http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
