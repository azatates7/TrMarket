using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TrMarket.Api.Auth;
using TrMarket.Api.Usage;
using TrMarket.Common;
using TrMarket.Common.Domain;
using TrMarket.Data;
using TrMarket.Data.Entities;

namespace TrMarket.Tests;

/// <summary>
/// Starts the API for integration tests without Supabase, user-secrets or a real signing key.
/// </summary>
/// <remarks>
/// Same approach as MatchForecast's TestAuth: the "Testing" environment skips user-secrets, Npgsql is replaced by the in-memory provider and the JWT key is fixed.
/// Each host gets its own empty database, so tests do not affect each other.
/// The in-memory provider has no migrations, so MarketDbMigrations skips itself and HasData seed accounts are not created; tests seed what they need.
/// </remarks>
internal static class TestHost
{
    public const string SigningKey = "trmarket-test-signing-key-at-least-32-characters";
    public const string Password = "Test-Password-123";

    /// <summary>
    /// Returns a factory whose host uses an in-memory database, an in-memory usage counter and a fixed signing key.
    /// </summary>
    /// <param name="factory">The class fixture factory.</param>
    /// <returns>A new factory with the test services.</returns>
    public static WebApplicationFactory<Program> WithTestServices(this WebApplicationFactory<Program> factory)
    {
        var databaseName = Guid.NewGuid().ToString();

        return factory.WithWebHostBuilder(builder => builder
            .UseEnvironment("Testing")
            .ConfigureTestServices(services =>
            {
                services.PostConfigure<JwtOptions>(o => o.SigningKey = SigningKey);

                // EF Core 9+ collects provider settings as IDbContextOptionsConfiguration; remove Npgsql before adding in-memory.
                services.RemoveAll<IDbContextOptionsConfiguration<MarketDbContext>>();
                services.RemoveAll<DbContextOptions<MarketDbContext>>();
                services.AddDbContext<MarketDbContext>(o => o.UseInMemoryDatabase(databaseName));

                // The production store uses a PostgreSQL upsert, which the in-memory provider cannot run.
                services.RemoveAll<IUsageStore>();
                services.AddSingleton<IUsageStore, InMemoryUsageStore>();
            }));
    }

    /// <summary>
    /// Adds a client whose password is Password.
    /// </summary>
    /// <param name="factory">A factory returned by WithTestServices.</param>
    /// <param name="username">Lowercase username.</param>
    /// <param name="plan">The client's plan.</param>
    /// <param name="isActive">False to test a closed account.</param>
    /// <param name="role">Admin to test admin-only endpoints.</param>
    /// <returns>The stored client.</returns>
    public static async Task<ApiClient> SeedClientAsync(this WebApplicationFactory<Program> factory, string username, Plan plan, bool isActive = true, ClientRole role = ClientRole.User)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MarketDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<ApiClient>>();

        var client = new ApiClient { Username = username, PasswordHash = string.Empty, Plan = plan, Role = role, IsActive = isActive, CreatedAt = DateTimeOffset.UtcNow };
        client.PasswordHash = hasher.HashPassword(client, Password);
        db.ApiClients.Add(client);
        await db.SaveChangesAsync();
        return client;
    }

    /// <summary>
    /// Adds a disclosure event.
    /// </summary>
    /// <param name="factory">A factory returned by WithTestServices.</param>
    /// <param name="publishedAt">Publish time; compared with the plan's delay.</param>
    /// <param name="status">Enrichment status; Pending events are hidden.</param>
    /// <param name="type">Event type.</param>
    /// <param name="keyDate">Calendar date, for dividend calendar tests.</param>
    /// <returns>The stored event.</returns>
    public static async Task<DisclosureEvent> SeedEventAsync(
        this WebApplicationFactory<Program> factory,
        DateTimeOffset publishedAt,
        EnrichmentStatus status = EnrichmentStatus.Done,
        EventType type = EventType.Dividend,
        DateOnly? keyDate = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MarketDbContext>();

        var e = new DisclosureEvent
        {
            KapDisclosureId = Random.Shared.NextInt64(1, long.MaxValue),
            Ticker = "XYZ",
            PublishedAt = publishedAt,
            IngestedAt = publishedAt,
            TitleTr = "Kâr payı dağıtımı",
            BodyTr = "Hisse başına brüt 2,50 TL kâr payı dağıtılmasına karar verilmiştir.",
            SourceUrl = "https://www.kap.org.tr/tr/Bildirim/1",
            Type = type,
            Importance = Importance.High,
            TitleEn = status == EnrichmentStatus.Done ? "Board proposes TRY 2.50 dividend" : null,
            SummaryEn = status == EnrichmentStatus.Done ? "Gross TRY 2.50 per share." : null,
            KeyDate = keyDate,
            EnrichmentStatus = status
        };

        db.Events.Add(e);
        await db.SaveChangesAsync();
        return e;
    }

    /// <summary>
    /// Logs in through POST /v1/auth/token and returns a client that sends the Bearer token.
    /// </summary>
    /// <param name="factory">A factory returned by WithTestServices.</param>
    /// <param name="username">A seeded username.</param>
    /// <returns>An authorized HttpClient.</returns>
    public static async Task<HttpClient> LoginAsync(this WebApplicationFactory<Program> factory, string username)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/v1/auth/token", new { username, password = Password });
        response.EnsureSuccessStatusCode();

        var token = await response.Content.ReadFromJsonAsync<TokenResult>(JsonDefaults.Options);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);
        return client;
    }
}

/// <summary>
/// Usage counter kept in memory for integration tests.
/// </summary>
internal sealed class InMemoryUsageStore : IUsageStore
{
    private readonly ConcurrentDictionary<(Guid ClientId, DateOnly Day), long> _counts = new();

    /// <inheritdoc />
    public Task<(long Today, long Month)> GetAsync(Guid clientId, DateOnly today, CancellationToken ct)
    {
        var mine = _counts.Where(c => c.Key.ClientId == clientId && c.Key.Day.Year == today.Year && c.Key.Day.Month == today.Month).ToList();
        return Task.FromResult((mine.Where(c => c.Key.Day == today).Sum(c => c.Value), mine.Sum(c => c.Value)));
    }

    /// <inheritdoc />
    public Task IncrementAsync(Guid clientId, DateOnly today, CancellationToken ct)
    {
        _counts.AddOrUpdate((clientId, today), 1, (_, count) => count + 1);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Sets a counter directly, to test quota limits without sending hundreds of requests.
    /// </summary>
    /// <param name="clientId">The client.</param>
    /// <param name="day">The UTC day.</param>
    /// <param name="count">The request count.</param>
    public void Set(Guid clientId, DateOnly day, long count) => _counts[(clientId, day)] = count;
}
