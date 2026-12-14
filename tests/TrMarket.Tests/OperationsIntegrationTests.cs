using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using TrMarket.Api.Contracts;
using TrMarket.Common;
using TrMarket.Common.Domain;
using TrMarket.Data;
using TrMarket.Data.Entities;

namespace TrMarket.Tests;

/// <summary>
/// Health checks, the account endpoint and the admin job history.
/// </summary>
/// <param name="factory">Shared factory; each test builds its own host with WithTestServices.</param>
public class OperationsIntegrationTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Healthz_ReturnsHealthy_WithoutCredentials()
    {
        var client = factory.WithTestServices().CreateClient();

        var response = await client.GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HealthzReady_DatabaseReachable_ReturnsHealthy()
    {
        var client = factory.WithTestServices().CreateClient();

        var response = await client.GetAsync("/healthz/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Me_ReturnsPlanRoleAndKeyState()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("acme", Plan.Pro);
        var client = await host.LoginAsync("acme");

        var me = await client.GetFromJsonAsync<MeDto>("/v1/me", JsonDefaults.Options);

        Assert.Equal("acme", me!.Username);
        Assert.Equal(Plan.Pro, me.Plan);
        Assert.Equal(ClientRole.User, me.Role);
        Assert.False(me.HasApiKey);
    }

    [Fact]
    public async Task JobRuns_NonAdmin_Returns403()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("acme", Plan.Business);
        var client = await host.LoginAsync("acme");

        var response = await client.GetAsync("/v1/admin/job-runs");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task JobRuns_Admin_ReturnsNewestFirst()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("root", Plan.Business, role: ClientRole.Admin);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MarketDbContext>();
            var now = DateTimeOffset.UtcNow;
            db.JobRuns.Add(new JobRun { Job = "enrichment", StartedAt = now.AddMinutes(-10), FinishedAt = now.AddMinutes(-10), Succeeded = true, Processed = 3 });
            db.JobRuns.Add(new JobRun { Job = "kap-ingest", StartedAt = now.AddMinutes(-1), FinishedAt = now.AddMinutes(-1), Succeeded = false, Error = "HttpRequestException: timeout" });
            await db.SaveChangesAsync();
        }

        var client = await host.LoginAsync("root");
        var runs = await client.GetFromJsonAsync<List<JobRunDto>>("/v1/admin/job-runs", JsonDefaults.Options);

        Assert.Equal(new[] { "kap-ingest", "enrichment" }, runs!.Select(r => r.Job));
        Assert.False(runs[0].Succeeded);
    }
}
