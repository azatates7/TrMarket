using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TrMarket.Api.Auth;
using TrMarket.Api.Contracts;
using TrMarket.Common;
using TrMarket.Common.Domain;

namespace TrMarket.Tests;

/// <summary>
/// Login, JWT and API key flows end to end through the HTTP pipeline.
/// </summary>
/// <param name="factory">Shared factory; each test builds its own host with WithTestServices.</param>
public class AuthIntegrationTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Healthz_ReturnsOk_WithoutCredentials()
    {
        var client = factory.WithTestServices().CreateClient();

        var response = await client.GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Events_WithoutCredentials_Returns401()
    {
        var client = factory.WithTestServices().CreateClient();

        var response = await client.GetAsync("/v1/events");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Token_WithValidPassword_ReturnsBearerToken()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("acme", Plan.Pro);

        var response = await host.CreateClient().PostAsJsonAsync("/v1/auth/token", new { username = "ACME ", password = TestHost.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = await response.Content.ReadFromJsonAsync<TokenResult>(JsonDefaults.Options);
        Assert.False(string.IsNullOrWhiteSpace(token!.AccessToken));
        Assert.Equal("Bearer", token.TokenType);
    }

    [Fact]
    public async Task Token_WithWrongPassword_Returns401()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("acme", Plan.Pro);

        var response = await host.CreateClient().PostAsJsonAsync("/v1/auth/token", new { username = "acme", password = "wrong" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Token_ForInactiveClient_Returns401()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("closed", Plan.Pro, isActive: false);

        var response = await host.CreateClient().PostAsJsonAsync("/v1/auth/token", new { username = "closed", password = TestHost.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Events_WithJwt_Returns200()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("acme", Plan.Pro);
        var client = await host.LoginAsync("acme");

        var response = await client.GetAsync("/v1/events");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ApiKey_CreatedWithJwt_AuthenticatesWithoutToken()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("acme", Plan.Pro);
        var jwtClient = await host.LoginAsync("acme");

        var created = await jwtClient.PostAsync("/v1/account/api-key", null);
        var key = await created.Content.ReadFromJsonAsync<ApiKeyCreatedDto>(JsonDefaults.Options);

        var keyClient = host.CreateClient();
        keyClient.DefaultRequestHeaders.Add(ApiKeyAuthenticationHandler.HeaderName, key!.ApiKey);
        var response = await keyClient.GetAsync("/v1/events");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("trm_", key.ApiKey);
    }

    [Fact]
    public async Task ApiKey_AfterRotation_OldKeyIsRejected()
    {
        var host = factory.WithTestServices();
        await host.SeedClientAsync("acme", Plan.Pro);
        var jwtClient = await host.LoginAsync("acme");

        var first = await (await jwtClient.PostAsync("/v1/account/api-key", null)).Content.ReadFromJsonAsync<ApiKeyCreatedDto>(JsonDefaults.Options);
        var oldKeyClient = host.CreateClient();
        oldKeyClient.DefaultRequestHeaders.Add(ApiKeyAuthenticationHandler.HeaderName, first!.ApiKey);
        await oldKeyClient.GetAsync("/v1/events"); // puts the old key into the lookup cache

        await jwtClient.PostAsync("/v1/account/api-key", null);
        var response = await oldKeyClient.GetAsync("/v1/events");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ApiKey_Unknown_Returns401()
    {
        var client = factory.WithTestServices().CreateClient();
        client.DefaultRequestHeaders.Add(ApiKeyAuthenticationHandler.HeaderName, "trm_not-a-real-key");

        var response = await client.GetAsync("/v1/events");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
