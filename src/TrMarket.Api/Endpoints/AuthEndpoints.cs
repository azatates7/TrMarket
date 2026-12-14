using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TrMarket.Api.Auth;
using TrMarket.Data;
using TrMarket.Data.Entities;

namespace TrMarket.Api.Endpoints;

public sealed record TokenRequest(string Username, string Password);

/// <summary>
/// Username and password login that returns a Bearer access token.
/// </summary>
public static class AuthEndpoints
{
    public const string LoginRateLimitPolicy = "login";

    /// <summary>
    /// Maps POST /v1/auth/token, open to anonymous callers and rate limited per IP.
    /// </summary>
    /// <param name="app">The endpoint route builder.</param>
    /// <returns>The same builder.</returns>
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/v1/auth/token", IssueToken)
            .AllowAnonymous()
            .RequireRateLimiting(LoginRateLimitPolicy)
            .WithTags("Auth")
            .WithSummary("Exchange username and password for an access token.");
        return app;
    }

    private static async Task<Results<Ok<TokenResult>, UnauthorizedHttpResult>> IssueToken(
        TokenRequest request, MarketDbContext db, IPasswordHasher<ApiClient> hasher, TokenService tokens, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password))
        {
            return TypedResults.Unauthorized();
        }

        var username = request.Username.Trim().ToLowerInvariant();
        var client = await db.ApiClients.FirstOrDefaultAsync(c => c.Username == username && c.IsActive, ct);
        if (client is null)
        {
            return TypedResults.Unauthorized();
        }

        var result = hasher.VerifyHashedPassword(client, client.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            return TypedResults.Unauthorized();
        }

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            client.PasswordHash = hasher.HashPassword(client, request.Password);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.Ok(tokens.Create(client));
    }
}
