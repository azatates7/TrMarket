using System.Reflection;
using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using TrMarket.Api.Auth;
using TrMarket.Api.Endpoints;
using TrMarket.Api.Health;
using TrMarket.Api.Network;
using TrMarket.Api.OpenApi;
using TrMarket.Api.Usage;
using TrMarket.Common;
using TrMarket.Common.Domain;
using TrMarket.Common.Plans;
using TrMarket.Data;
using TrMarket.Data.Entities;
using TrMarket.Logger.Extensions;

var builder = WebApplication.CreateBuilder(args);

// NLog (TrMarket.Logger/nlog.config) and admin error e-mails (Smtp section; off unless Smtp:Enabled).
builder.Logging.AddTrMarketNLog();
builder.Services.AddErrorEmails(builder.Configuration);
builder.Services.Configure<NetworkOptions>(builder.Configuration.GetSection(NetworkOptions.Section));

// /healthz = liveness (no dependency), /healthz/ready = can reach the database.
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

builder.Services.AddMarketDb(builder.Configuration.GetConnectionString("Market"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(o => JsonDefaults.Apply(o.SerializerOptions));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(o =>
{
    o.AddDocumentTransformer<SecuritySchemeTransformer>();
    o.AddOperationTransformer<SecuritySchemeTransformer>();
});
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IUsageStore, PostgresUsageStore>();

// Two ways in, either one is enough:
//   1. Login: username + password -> JWT, then "Authorization: Bearer <token>" (people, Scalar).
//   2. API key: "X-Api-Key: trm_..." created with POST /v1/account/api-key (servers, scripts).
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<IPasswordHasher<ApiClient>, PasswordHasher<ApiClient>>();

const string JwtOrApiKey = "JwtOrApiKey";
builder.Services
    .AddAuthentication(JwtOrApiKey)
    .AddPolicyScheme(JwtOrApiKey, "JWT or API key", o =>
        o.ForwardDefaultSelector = http => http.Request.Headers.ContainsKey(ApiKeyAuthenticationHandler.HeaderName)
            ? ApiKeyAuthenticationHandler.SchemeName
            : JwtBearerDefaults.AuthenticationScheme)
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null)
    .AddJwtBearer();

// Configured lazily so that "dotnet ef" and "create-client" run without a signing key.
builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((o, jwtOptions) =>
    {
        var jwt = jwtOptions.Value;

        // Keep claim names as issued (client_id, plan) instead of mapping them to long URIs.
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = jwt.CreateSigningKey(),
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClientClaims.NameType,
            RoleClaimType = ClientClaims.RoleType
        };
    });

// Admin-only endpoints (AdminEndpoints) use .RequireAuthorization(ClientClaims.AdminPolicy).
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(ClientClaims.AdminPolicy, p => p.RequireRole(nameof(ClientRole.Admin)));

// Short bursts are limited in memory; daily and monthly quotas are enforced by QuotaFilter in the database.
// Anonymous callers are keyed by ClientIp, which reads CF-Connecting-IP behind Cloudflare (Network:TrustCloudflareHeader).
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    o.AddPolicy("per-client", http =>
    {
        // The plan is part of the key: a limiter keeps the limit it was created with, so a plan change gets a new limiter.
        var plan = http.User.GetPlan();
        var partitionKey = $"{http.User.GetClientId()?.ToString() ?? ClientIp.Of(http)}:{plan}";
        var perMinute = PlanPolicy.For(plan).RequestsPerMinute;
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = perMinute,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });

    // Slows down password guessing: 10 login attempts per minute per IP.
    o.AddPolicy(AuthEndpoints.LoginRateLimitPolicy, http =>
        RateLimitPartition.GetFixedWindowLimiter(ClientIp.Of(http), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

var app = builder.Build();

var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
app.Logger.LogInformation("TR Market API {Version} starting ({Environment})", version, app.Environment.EnvironmentName);

// Pending migrations (and the seed accounts in them) are applied here, before any request or create-client.
await MarketDbMigrations.ApplyAsync(app.Services, app.Logger);

// Usage: dotnet run -- create-client acme-capital pro
// Prints a generated password once; only its hash is stored.
if (args is ["create-client", var usernameArg, var planName])
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<MarketDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<ApiClient>>();
    var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));

    var client = new ApiClient
    {
        Username = usernameArg.Trim().ToLowerInvariant(),
        PasswordHash = string.Empty,
        Plan = Enum.Parse<Plan>(planName, ignoreCase: true),
        CreatedAt = DateTimeOffset.UtcNow
    };
    client.PasswordHash = hasher.HashPassword(client, password);

    db.ApiClients.Add(client);
    await db.SaveChangesAsync();

    Console.WriteLine($"Client {client.Username} ({client.Plan}) created.");
    Console.WriteLine($"Password: {password}");
    Console.WriteLine("Only the hash is stored, copy the password now.");
    return;
}

// Exception handling wraps everything, request logging sits inside it (same order as MatchForecast).
app.UseTrMarketExceptionHandling();
app.UseTrMarketLogging();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

// OpenAPI JSON at /openapi/v1.json, Scalar UI at /scalar.
app.MapOpenApi();
// Same call as MatchForecast (Scalar 3.x); title and auth schemes come from the OpenAPI document (SecuritySchemeTransformer).
app.MapScalarApiReference().AllowAnonymous();

// Liveness for the Docker healthcheck (process up, no dependency checks) and readiness (database reachable).
app.MapHealthChecks("/healthz", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/healthz/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();

app.MapAuthEndpoints();

var v1 = app.MapGroup("/v1")
    .RequireAuthorization()
    .RequireRateLimiting("per-client")
    .AddEndpointFilter<QuotaFilter>();

v1.MapEventEndpoints();
v1.MapFundEndpoints();
v1.MapAccountEndpoints();
v1.MapAdminEndpoints();

await app.RunAsync();

/// <summary>
/// Makes the top-level Program class visible to WebApplicationFactory in TrMarket.Tests.
/// </summary>
public partial class Program { }
