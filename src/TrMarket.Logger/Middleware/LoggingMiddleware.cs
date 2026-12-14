using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace TrMarket.Logger.Middleware;

/// <summary>
/// Logs every HTTP request with method, path, status, duration and the request and response bodies, secrets masked.
/// </summary>
/// <remarks>
/// Adapted from MatchForecast's LoggingMiddleware.
/// - Masking: any JSON property in SensitiveFields is replaced by "***" at every depth; add new secret fields there.
/// - Headers are never logged, so Authorization and X-Api-Key do not reach the files.
/// - Bodies are cut at MaxBodyChars: event lists can be large and the log disk is small.
/// - Health checks, the OpenAPI document and Scalar are skipped; they would only fill the files.
/// </remarks>
public sealed class LoggingMiddleware
{
    private const int MaxBodyChars = 4_000;

    private static readonly JsonSerializerOptions RedactSerializerOptions = new()
    {
        // Keep Turkish characters readable in KAP titles instead of \uXXXX.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    private static readonly HashSet<string> SensitiveFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "password",
        "oldPassword",
        "newPassword",
        "token",
        "accessToken",
        "refreshToken",
        "apiKey",
        "secret"
    };

    private static readonly string[] SkippedPrefixes = ["/healthz", "/openapi", "/scalar"];

    private readonly RequestDelegate _next;
    private readonly ILogger<LoggingMiddleware> _logger;

    /// <summary>
    /// Creates the middleware.
    /// </summary>
    /// <param name="next">The next middleware.</param>
    /// <param name="logger">Logger.</param>
    public LoggingMiddleware(RequestDelegate next, ILogger<LoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>
    /// Buffers the request and response bodies, runs the pipeline and writes one log entry.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task that completes when the response has been copied to the client.</returns>
    public async Task Invoke(HttpContext context)
    {
        var request = context.Request;
        if (SkippedPrefixes.Any(p => request.Path.StartsWithSegments(p)))
        {
            await _next(context);
            return;
        }

        request.EnableBuffering();
        var requestBody = string.Empty;
        if (request.ContentLength > 0)
        {
            using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
            requestBody = await reader.ReadToEndAsync(context.RequestAborted);
            request.Body.Position = 0;
        }

        var originalBody = context.Response.Body;
        await using var responseBody = new MemoryStream();
        context.Response.Body = responseBody;
        var watch = Stopwatch.StartNew();

        try
        {
            await _next(context);
            watch.Stop();

            responseBody.Position = 0;
            var response = await new StreamReader(responseBody).ReadToEndAsync(context.RequestAborted);
            responseBody.Position = 0;
            await responseBody.CopyToAsync(originalBody, context.RequestAborted);

            _logger.LogInformation(
                """
                HTTP Request
                Method: {Method}
                Path: {Path}{Query}
                StatusCode: {StatusCode}
                Duration: {Duration} ms
                Request: {Request}
                Response: {Response}
                """,
                request.Method,
                request.Path,
                request.QueryString,
                context.Response.StatusCode,
                watch.ElapsedMilliseconds,
                Redact(requestBody),
                Redact(response));
        }
        finally
        {
            context.Response.Body = originalBody;
        }
    }

    /// <summary>
    /// Masks sensitive JSON properties and cuts the text to MaxBodyChars.
    /// </summary>
    /// <param name="body">A request or response body.</param>
    /// <returns>The masked body; non-JSON text is returned as is, cut to length.</returns>
    public static string Redact(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return body;
        }

        string text;
        try
        {
            var node = JsonNode.Parse(body);
            RedactNode(node);
            text = node?.ToJsonString(RedactSerializerOptions) ?? body;
        }
        catch (JsonException)
        {
            text = body;
        }

        return text.Length <= MaxBodyChars ? text : $"{text[..MaxBodyChars]}... ({text.Length} chars)";
    }

    private static void RedactNode(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(kv => kv.Key).ToList())
                {
                    if (SensitiveFields.Contains(key))
                    {
                        obj[key] = "***";
                    }
                    else
                    {
                        RedactNode(obj[key]);
                    }
                }

                break;

            case JsonArray array:
                foreach (var item in array)
                {
                    RedactNode(item);
                }

                break;
        }
    }
}
