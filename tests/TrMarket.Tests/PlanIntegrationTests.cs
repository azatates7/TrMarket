using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using TrMarket.Api.Contracts;
using TrMarket.Api.Usage;
using TrMarket.Common;
using TrMarket.Common.Contracts;
using TrMarket.Common.Domain;

namespace TrMarket.Tests;

/// <summary>
/// Plan rules as the client sees them: event delay, gated endpoints and quotas.
/// </summary>
/// <param name="factory">Shared factory; each test builds its own host with WithTestServices.</param>
public class PlanIntegrationTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Events_FreePlan_HidesEventsYoungerThan24Hours()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("free", Plan.Free);
        await host.SeedEventAsync(DateTimeOffset.UtcNow.AddHours(-1));
        var old = await host.SeedEventAsync(DateTimeOffset.UtcNow.AddHours(-25));
        var client = await host.LoginAsync("free");

        var page = await client.GetFromJsonAsync<Page<EventDto>>("/v1/events", JsonDefaults.Options);

        Assert.Equal(old.Id, Assert.Single(page!.Items).Id);
    }

    [Fact]
    public async Task Events_ProPlan_ShowsEnrichedEventsImmediately()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("pro", Plan.Pro);
        await host.SeedEventAsync(DateTimeOffset.UtcNow.AddMinutes(-1));
        var client = await host.LoginAsync("pro");

        var page = await client.GetFromJsonAsync<Page<EventDto>>("/v1/events", JsonDefaults.Options);

        var item = Assert.Single(page!.Items);
        Assert.True(item.Translation.Available);
        Assert.Equal("Board proposes TRY 2.50 dividend", item.Title);
    }

    [Fact]
    public async Task Events_PendingEnrichment_IsHidden()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("pro", Plan.Pro);
        await host.SeedEventAsync(DateTimeOffset.UtcNow.AddHours(-2), EnrichmentStatus.Pending);
        var client = await host.LoginAsync("pro");

        var page = await client.GetFromJsonAsync<Page<EventDto>>("/v1/events", JsonDefaults.Options);

        Assert.Empty(page!.Items);
    }

    [Fact]
    public async Task Events_UnknownType_Returns400()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("pro", Plan.Pro);
        var client = await host.LoginAsync("pro");

        var response = await client.GetAsync("/v1/events?type=not_a_type");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DividendCalendar_FreePlan_Returns403()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("free", Plan.Free);
        var client = await host.LoginAsync("free");

        var response = await client.GetAsync("/v1/calendar/dividends");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DividendCalendar_ProPlan_ReturnsUpcomingDividends()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("pro", Plan.Pro);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await host.SeedEventAsync(DateTimeOffset.UtcNow.AddHours(-1), keyDate: today.AddDays(10));
        await host.SeedEventAsync(DateTimeOffset.UtcNow.AddHours(-1), keyDate: today.AddDays(-10));
        var client = await host.LoginAsync("pro");

        var items = await client.GetFromJsonAsync<List<EventDto>>("/v1/calendar/dividends", JsonDefaults.Options);

        Assert.Single(items!);
    }

    [Fact]
    public async Task Webhooks_FreePlan_Returns403()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("free", Plan.Free);
        var client = await host.LoginAsync("free");

        var response = await client.PostAsJsonAsync("/v1/webhooks", new { url = "https://example.com/hook" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AnyEndpoint_FreePlanDailyQuotaUsed_Returns429()
    {
        var host = factory.WithTestServices();
        var seeded = await host.SeedClientAsync("free", Plan.Free);
        var client = await host.LoginAsync("free");
        var store = (InMemoryUsageStore)host.Services.GetRequiredService<IUsageStore>();
        store.Set(seeded.Id, DateOnly.FromDateTime(DateTime.UtcNow), 100);

        var response = await client.GetAsync("/v1/events");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task Usage_CountsEachRequest()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("dev", Plan.Developer);
        var client = await host.LoginAsync("dev");
        await client.GetAsync("/v1/events");

        var usage = await client.GetFromJsonAsync<UsageDto>("/v1/usage", JsonDefaults.Options);

        // The /v1/events call and the /v1/usage call itself.
        Assert.Equal(2, usage!.UsedToday);
        Assert.Equal(10_000, usage.MonthlyQuota);
    }
}
