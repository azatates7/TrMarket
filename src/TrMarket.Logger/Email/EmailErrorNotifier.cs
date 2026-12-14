using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrMarket.Logger.Notifications;

namespace TrMarket.Logger.Email;

/// <summary>
/// E-mails errors to the admins: IErrorNotifier on the writing side, a BackgroundService on the sending side, one singleton.
/// </summary>
/// <remarks>
/// Same design as MatchForecast's EmailErrorNotifier.
/// - A bounded queue (100) keeps SMTP off the request path; when full, new notifications are dropped, so a failing SMTP server cannot grow memory.
/// - One reader sends in order, so an error storm does not open dozens of SMTP connections.
/// - The same error is e-mailed at most once per ThrottleMinutes; the path is not part of the key, so /v1/events and /v1/funds failing for the same reason send one e-mail.
/// - Notifications still queued at shutdown are not sent; they are already in the log.
/// </remarks>
/// <param name="sender">SMTP sender.</param>
/// <param name="options">SMTP settings.</param>
/// <param name="environment">Host environment, shown in the subject.</param>
/// <param name="logger">Logger.</param>
public sealed class EmailErrorNotifier(
    SmtpEmailSender sender,
    IOptions<SmtpOptions> options,
    IHostEnvironment environment,
    ILogger<EmailErrorNotifier> logger) : BackgroundService, IErrorNotifier
{
    private readonly Channel<ErrorNotification> _queue = Channel.CreateBounded<ErrorNotification>(
        new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastSent = new();

    /// <inheritdoc />
    public void Notify(ErrorNotification notification)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        if (!_queue.Writer.TryWrite(notification))
        {
            logger.LogWarning("Error notification queue is full; notification dropped. Path: {Path}", notification.Path);
        }
    }

    /// <summary>
    /// Reads the queue and sends each notification that is not throttled.
    /// </summary>
    /// <param name="stoppingToken">Stops the loop at shutdown.</param>
    /// <returns>A task that completes at shutdown.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var n in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            var key = ThrottleKey(n);
            var now = DateTimeOffset.UtcNow;
            if (_lastSent.TryGetValue(key, out var last) && now - last < TimeSpan.FromMinutes(options.Value.ThrottleMinutes))
            {
                continue;
            }

            _lastSent[key] = now;
            try
            {
                await sender.SendAsync(options.Value.AdminEmails, Subject(n), Body(n), stoppingToken);
                logger.LogInformation("Error notification e-mail sent. Source: {Source}, Path: {Path}", n.Source, n.Path);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Forget the throttle entry so the same error is tried again next time.
                _lastSent.TryRemove(key, out _);
                logger.LogError(ex, "Error notification e-mail could not be sent. Host: {Host}:{Port}", options.Value.Host, options.Value.Port);
            }
        }
    }

    private static string ThrottleKey(ErrorNotification n) =>
        $"{n.Source}|{n.StatusCode}|{n.ExceptionType}|{(n.Message.Length <= 200 ? n.Message : n.Message[..200])}";

    private string Subject(ErrorNotification n) =>
        $"[TR Market][{environment.EnvironmentName}] {n.Source} {n.StatusCode} - {n.Method} {n.Path}";

    private string Body(ErrorNotification n)
    {
        var sb = new StringBuilder();
        sb.AppendLine("TR Market Events reported an error.");
        sb.AppendLine();
        sb.AppendLine($"Time        : {n.OccurredAt:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"Environment : {environment.EnvironmentName}");
        sb.AppendLine($"Server      : {Environment.MachineName}");
        sb.AppendLine($"Source      : {n.Source}");
        sb.AppendLine($"Request/job : {n.Method} {n.Path}{n.QueryString}");
        sb.AppendLine($"Status      : {n.StatusCode}");
        sb.AppendLine($"TraceId     : {n.TraceId}");
        sb.AppendLine($"Exception   : {n.ExceptionType}");
        sb.AppendLine();
        sb.AppendLine("Message:");
        sb.AppendLine(n.Message);
        sb.AppendLine();
        sb.AppendLine("Stack trace:");
        sb.AppendLine(string.IsNullOrWhiteSpace(n.StackTrace) ? "(none)" : n.StackTrace);
        sb.AppendLine();
        sb.AppendLine($"The same error is not e-mailed again for {options.Value.ThrottleMinutes} min; search the log by TraceId for details.");
        return sb.ToString();
    }
}
