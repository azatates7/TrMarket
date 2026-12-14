using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TrMarket.Api.Network;
using TrMarket.Logger.Middleware;

namespace TrMarket.Tests;

/// <summary>
/// Secret masking in request logs and client IP resolution behind Cloudflare.
/// </summary>
public class LoggingAndNetworkTests
{
    [Fact]
    public void Redact_MasksSecretsAtAnyDepth()
    {
        var json = """{"username":"acme","password":"p@ss","nested":{"apiKey":"trm_x","items":[{"accessToken":"eyJ"}]}}""";

        var result = LoggingMiddleware.Redact(json);

        Assert.Contains("\"username\":\"acme\"", result);
        Assert.DoesNotContain("p@ss", result);
        Assert.DoesNotContain("trm_x", result);
        Assert.DoesNotContain("eyJ", result);
        Assert.Equal(3, result.Split("\"***\"").Length - 1);
    }

    [Fact]
    public void Redact_LongBody_IsCut()
    {
        var body = new string('x', 10_000);

        var result = LoggingMiddleware.Redact(body);

        Assert.True(result.Length < 4_100);
        Assert.EndsWith("(10000 chars)", result);
    }

    [Fact]
    public void Redact_NonJson_IsReturnedAsIs()
    {
        Assert.Equal("plain text", LoggingMiddleware.Redact("plain text"));
    }

    [Theory]
    [InlineData(true, "203.0.113.7")]
    [InlineData(false, "10.0.0.5")]
    public void ClientIp_UsesCloudflareHeaderOnlyWhenTrusted(bool trust, string expected)
    {
        var services = new ServiceCollection()
            .AddSingleton(Options.Create(new NetworkOptions { TrustCloudflareHeader = trust }))
            .BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.5");
        http.Request.Headers[ClientIp.CloudflareHeader] = "203.0.113.7";

        Assert.Equal(expected, ClientIp.Of(http));
    }
}
