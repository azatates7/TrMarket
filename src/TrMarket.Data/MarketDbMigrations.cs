using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TrMarket.Data;

/// <summary>
/// Applies EF Core migrations when the application starts, as MatchForecast does.
/// </summary>
/// <remarks>
/// Only the API applies migrations, so two processes never migrate the same schema at once.
/// The Worker waits until the API has applied them.
/// Both steps are skipped under "dotnet ef" (EF.IsDesignTime), which also runs Program.cs.
/// The seed accounts in SeedClients are part of the migrations (HasData), so they arrive with them.
/// </remarks>
public static class MarketDbMigrations
{
    private static readonly TimeSpan WaitInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Applies pending migrations; called by the API before it starts serving requests.
    /// </summary>
    /// <remarks>
    /// Since EF Core 9, MigrateAsync throws when the model has changes without a migration.
    /// The API then does not start, which is the intended signal that "dotnet ef migrations add" was forgotten.
    /// </remarks>
    /// <param name="services">The application's root service provider.</param>
    /// <param name="logger">Startup logger.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the schema is up to date.</returns>
    public static async Task ApplyAsync(IServiceProvider services, ILogger logger, CancellationToken ct = default)
    {
        if (EF.IsDesignTime)
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MarketDbContext>();

        // Integration tests use the in-memory provider, which has no migrations.
        if (!db.Database.IsRelational())
        {
            return;
        }

        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        if (pending.Count == 0)
        {
            logger.LogInformation("Database schema is up to date.");
            return;
        }

        logger.LogInformation("Applying {Count} migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
        await db.Database.MigrateAsync(ct);
        logger.LogInformation("Migrations applied.");
    }

    /// <summary>
    /// Blocks until the database is reachable and has no pending migrations; called by the Worker before its jobs start.
    /// </summary>
    /// <param name="services">The application's root service provider.</param>
    /// <param name="logger">Startup logger.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the schema matches this build.</returns>
    public static async Task WaitUntilAppliedAsync(IServiceProvider services, ILogger logger, CancellationToken ct = default)
    {
        if (EF.IsDesignTime)
        {
            return;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<MarketDbContext>();
                var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
                if (pending.Count == 0)
                {
                    logger.LogInformation("Database schema is up to date.");
                    return;
                }

                logger.LogInformation("Waiting for the API to apply {Count} migration(s) (attempt {Attempt})", pending.Count, attempt);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Database is not reachable yet (attempt {Attempt})", attempt);
            }

            await Task.Delay(WaitInterval, ct);
        }
    }
}
