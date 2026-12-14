using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TrMarket.Logger.Notifications;

namespace TrMarket.Logger.Middleware;

/// <summary>
/// Turns an unhandled exception into an RFC 7807 ProblemDetails 500, logs it and notifies the admin.
/// </summary>
/// <remarks>
/// Adapted from MatchForecast's ExceptionMiddleware.
/// - A request cancelled by the client is not an error: logged at Debug, status 499, no e-mail.
/// - The client gets a generic message and the trace id; the real message goes to the log and the admin e-mail.
/// </remarks>
public sealed class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;

    /// <summary>
    /// Creates the middleware.
    /// </summary>
    /// <param name="next">The next middleware.</param>
    /// <param name="logger">Logger.</param>
    public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>
    /// Runs the pipeline and handles any exception it throws.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task that completes when the response is written.</returns>
    public async Task Invoke(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogDebug("Request aborted by client. Path: {Path}", context.Request.Path);
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = 499; // nginx "Client Closed Request"; nobody reads the response.
            }
        }
        catch (Exception ex)
        {
            const int status = StatusCodes.Status500InternalServerError;
            _logger.LogError(ex, "Unhandled exception. Method: {Method}, Path: {Path}, TraceId: {TraceId}", context.Request.Method, context.Request.Path, context.TraceIdentifier);
            NotifyAdmin(context, ex, status);

            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            context.Response.StatusCode = status;
            await Results.Problem(
                    detail: $"An unexpected error occurred. Trace id: {context.TraceIdentifier}",
                    statusCode: status)
                .ExecuteAsync(context);
        }
    }

    private void NotifyAdmin(HttpContext context, Exception ex, int status)
    {
        try
        {
            context.RequestServices.GetService<IErrorNotifier>()?.Notify(new ErrorNotification(
                DateTimeOffset.UtcNow,
                "HTTP",
                context.Request.Method,
                context.Request.Path,
                context.Request.QueryString.Value,
                status,
                ex.Message,
                ex.GetType().FullName ?? ex.GetType().Name,
                ex.StackTrace,
                context.TraceIdentifier));
        }
        catch (Exception notifyEx)
        {
            // A failing notification must never break the ProblemDetails response.
            _logger.LogWarning(notifyEx, "Error notification could not be queued.");
        }
    }
}
