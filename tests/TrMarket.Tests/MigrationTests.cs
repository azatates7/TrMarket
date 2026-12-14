using Microsoft.EntityFrameworkCore;
using TrMarket.Data;

namespace TrMarket.Tests;

/// <summary>
/// Catches a model change that has no migration, as MatchForecast's MigrationTests does.
/// </summary>
/// <remarks>
/// Without this test the pipeline stays green and the API fails at startup, because MigrateAsync throws on pending model changes (EF Core 9+).
/// The check compares the model with the last migration snapshot and never connects; the connection string only lets Npgsql build the model.
/// It uses MarketDbSetup.UseDatabase so schema and history table match the application; the in-memory provider cannot do this check.
/// </remarks>
public class MigrationTests
{
    [Fact]
    public void Model_HasNoPendingChanges()
    {
        var builder = new DbContextOptionsBuilder<MarketDbContext>();
        MarketDbSetup.UseDatabase(builder, "Host=localhost;Database=migration_check");
        using var db = new MarketDbContext(builder.Options);

        Assert.False(db.Database.HasPendingModelChanges(),
            "The model has changes without a migration. Create one: " +
            "dotnet ef migrations add <Name> -p src/TrMarket.Data -s src/TrMarket.Api -o Migrations");
    }
}
