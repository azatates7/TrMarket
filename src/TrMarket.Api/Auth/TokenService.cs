using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TrMarket.Data.Entities;

namespace TrMarket.Api.Auth;

/// <summary>
/// JWT settings, bound from the "Jwt" configuration section.
/// </summary>
/// <remarks>
/// SigningKey must be at least 32 characters and must come from user-secrets or an environment variable, never appsettings.json.
/// </remarks>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "trmarket";
    public string Audience { get; set; } = "trmarket-api";
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 60;

    /// <summary>
    /// Builds the symmetric key used to sign and validate tokens.
    /// </summary>
    /// <returns>The HMAC-SHA256 signing key.</returns>
    public SymmetricSecurityKey CreateSigningKey()
    {
        if (SigningKey.Length < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 characters.");
        }

        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
    }
}

public sealed record TokenResult(string AccessToken, string TokenType, int ExpiresIn);

/// <summary>
/// Issues access tokens that carry the client id and plan.
/// </summary>
/// <remarks>
/// Because the plan travels in the token, the API does not hit the database to authenticate a request.
/// A plan change or a deactivation takes effect when the current token expires.
/// </remarks>
/// <param name="options">JWT settings.</param>
/// <param name="time">Clock.</param>
public sealed class TokenService(IOptions<JwtOptions> options, TimeProvider time)
{
    private readonly JsonWebTokenHandler _handler = new();

    /// <summary>
    /// Creates a signed access token for a client.
    /// </summary>
    /// <param name="client">The client that just proved its password.</param>
    /// <returns>The token and its lifetime in seconds.</returns>
    public TokenResult Create(ApiClient client)
    {
        var o = options.Value;
        var now = time.GetUtcNow().UtcDateTime;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = o.Issuer,
            Audience = o.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(o.AccessTokenMinutes),
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, client.Id.ToString()),
                .. ClientClaims.Build(client.Id, client.Username, client.Plan, client.Role)
            ]),
            SigningCredentials = new SigningCredentials(o.CreateSigningKey(), SecurityAlgorithms.HmacSha256)
        };

        return new TokenResult(_handler.CreateToken(descriptor), "Bearer", o.AccessTokenMinutes * 60);
    }
}
