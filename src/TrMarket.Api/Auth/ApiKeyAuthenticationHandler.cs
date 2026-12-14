using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TrMarket.Common.Domain;
using TrMarket.Data;

namespace TrMarket.Api.Auth;

/// <summary>
/// Authenticates requests by the X-Api-Key header, for server-to-server clients that do not log in.
/// </summary>
/// <remarks>
/// The key is looked up by its SHA-256 hash and the result is cached for five minutes.
/// Rotating a key through the API evicts the old key from the cache at once.
/// </remarks>
/// <param name="options">Authentication scheme options.</param>
/// <param name="logger">Logger factory required by the base handler.</param>
/// <param name="encoder">URL encoder required by the base handler.</param>
/// <param name="db">Database used to look up the key hash.</param>
/// <param name="cache">Cache for key lookups, including misses.</param>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    MarketDbContext db,
    IMemoryCache cache)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiKey";
    public const string HeaderName = "X-Api-Key";

    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Resolves the API key to a client.
    /// </summary>
    /// <returns>No result when the header is missing, failure when the key is unknown, otherwise a ticket with the client claims.</returns>
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var key = Request.Headers[HeaderName].ToString();
        if (string.IsNullOrWhiteSpace(key))
        {
            return AuthenticateResult.NoResult();
        }

        var hash = ApiKeys.Hash(key);
        var client = await cache.GetOrCreateAsync(ApiKeys.CacheKey(hash), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            return await db.ApiClients
                .AsNoTracking()
                .Where(c => c.ApiKeyHash == hash && c.IsActive)
                .Select(c => new CachedClient(c.Id, c.Username, c.Plan, c.Role))
                .FirstOrDefaultAsync(Context.RequestAborted);
        });

        if (client is null)
        {
            return AuthenticateResult.Fail("Invalid API key.");
        }

        var identity = new ClaimsIdentity(
            ClientClaims.Build(client.Id, client.Username, client.Plan, client.Role),
            SchemeName,
            ClientClaims.NameType,
            ClientClaims.RoleType);

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    private sealed record CachedClient(Guid Id, string Username, Plan Plan, ClientRole Role);
}

/// <summary>
/// Creates API keys and hashes them for storage.
/// </summary>
public static class ApiKeys
{
    /// <summary>
    /// Creates a new random API key.
    /// </summary>
    /// <returns>The key to show to the client once and the hash to store.</returns>
    public static (string Key, string Hash) Generate()
    {
        var key = "trm_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        return (key, Hash(key));
    }

    /// <summary>
    /// Hashes an API key with SHA-256.
    /// </summary>
    /// <remarks>
    /// A fast hash is enough here because the key is 192 random bits, unlike a password.
    /// </remarks>
    /// <param name="key">The API key as sent in the header.</param>
    /// <returns>The lowercase hex hash.</returns>
    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    /// <summary>
    /// Returns the cache entry name for a key hash.
    /// </summary>
    /// <param name="hash">The key hash.</param>
    /// <returns>The cache key.</returns>
    public static string CacheKey(string hash) => $"apikey:{hash}";
}
