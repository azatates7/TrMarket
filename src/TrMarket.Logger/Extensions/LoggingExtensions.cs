using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NLog.Extensions.Logging;
using TrMarket.Logger.Email;
using TrMarket.Logger.Middleware;
using TrMarket.Logger.Notifications;

namespace TrMarket.Logger.Extensions;

/// <summary>
/// One-line registrations for the API and the Worker.
/// </summary>
public static class LoggingExtensions
{
    /// <summary>
    /// Replaces the default providers with NLog (nlog.config next to the binaries).
    /// </summary>
    /// <param name="logging">The host's logging builder.</param>
    /// <returns>The same builder.</returns>
    public static ILoggingBuilder AddTrMarketNLog(this ILoggingBuilder logging)
    {
        logging.ClearProviders();
        logging.AddNLog();
        return logging;
    }

    /// <summary>
    /// Registers admin error e-mails (Smtp section); when Smtp:Enabled is false, Notify does nothing.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Configuration holding the Smtp section.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddErrorEmails(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SmtpOptions>()
            .Bind(configuration.GetSection(SmtpOptions.Section))
            .Validate(o => !o.Enabled || !string.IsNullOrWhiteSpace(o.Host), "Smtp:Host is required when Smtp:Enabled is true.")
            .Validate(o => !o.Enabled || !string.IsNullOrWhiteSpace(o.Username), "Smtp:Username is required when Smtp:Enabled is true.")
            .Validate(o => !o.Enabled || !string.IsNullOrWhiteSpace(o.Password), "Smtp:Password is required when Smtp:Enabled is true.")
            .Validate(o => !o.Enabled || o.AdminEmails.Any(a => !string.IsNullOrWhiteSpace(a)), "Smtp:AdminEmails needs at least one address when Smtp:Enabled is true.")
            .ValidateOnStart();

        services.AddSingleton<SmtpEmailSender>();

        // The same instance is the IErrorNotifier (writes to the queue) and the hosted service (reads and sends).
        services.AddSingleton<EmailErrorNotifier>();
        services.AddSingleton<IErrorNotifier>(sp => sp.GetRequiredService<EmailErrorNotifier>());
        services.AddHostedService(sp => sp.GetRequiredService<EmailErrorNotifier>());
        return services;
    }

    /// <summary>
    /// Adds ExceptionMiddleware; register it first so it wraps everything else.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The same builder.</returns>
    public static IApplicationBuilder UseTrMarketExceptionHandling(this IApplicationBuilder app) =>
        app.UseMiddleware<ExceptionMiddleware>();

    /// <summary>
    /// Adds LoggingMiddleware; register it right after exception handling.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The same builder.</returns>
    public static IApplicationBuilder UseTrMarketLogging(this IApplicationBuilder app) =>
        app.UseMiddleware<LoggingMiddleware>();
}
