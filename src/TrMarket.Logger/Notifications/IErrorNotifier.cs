namespace TrMarket.Logger.Notifications;

/// <summary>
/// Tells an admin that something failed, without knowing how (e-mail today, Slack or Teams later).
/// </summary>
/// <remarks>
/// Same contract as MatchForecast's IErrorNotifier.
/// Callers are the API's ExceptionMiddleware (HTTP 5xx) and the Worker's job listener (a job threw).
/// </remarks>
public interface IErrorNotifier
{
    /// <summary>
    /// Queues a notification and returns at once; sending must never delay an HTTP response or a job.
    /// </summary>
    /// <param name="notification">What failed.</param>
    void Notify(ErrorNotification notification);
}

/// <summary>
/// A copy of what is needed to describe a failure.
/// </summary>
/// <remarks>
/// Sending happens in the background after the request or job has finished, so no HttpContext or job context is carried.
/// Source is "HTTP" for API errors and "Job" for Worker errors; Method and Path then hold the HTTP method and path, or "JOB" and the job name.
/// </remarks>
public sealed record ErrorNotification(
    DateTimeOffset OccurredAt,
    string Source,
    string Method,
    string Path,
    string? QueryString,
    int StatusCode,
    string Message,
    string ExceptionType,
    string? StackTrace,
    string TraceId);
