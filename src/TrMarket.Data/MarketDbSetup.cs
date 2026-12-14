using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TrMarket.Data;

/// <summary>
/// Registers MarketDbContext the same way in the API, the Worker and the migration test.
/// </summary>
public static class MarketDbSetup
{
    /// <summary>
    /// Applies the Npgsql settings and keeps the migrations history inside the trmarket schema.
    /// </summary>
    /// <remarks>
    /// Same role as MatchForecast's AppDbContext.UseDatabase: one place for provider settings, so MigrationTests checks the real model.
    /// Without the history table setting, EF Core would use public.__EFMigrationsHistory, which MatchForecast already owns.
    /// </remarks>
    /// <param name="options">The options builder to configure.</param>
    /// <param name="connectionString">The Supabase (or local) connection string.</param>
    public static void UseDatabase(DbContextOptionsBuilder options, string? connectionString) =>
        options.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", MarketDbContext.Schema));

    /// <summary>
    /// Adds MarketDbContext to the service collection with UseDatabase.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">The Supabase (or local) connection string.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMarketDb(this IServiceCollection services, string? connectionString) =>
        services.AddDbContext<MarketDbContext>(o => UseDatabase(o, connectionString));
}
