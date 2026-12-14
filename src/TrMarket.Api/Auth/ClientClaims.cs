using System.Security.Claims;
using TrMarket.Common.Domain;

namespace TrMarket.Api.Auth;

/// <summary>
/// The claims that identify a client, the same for a JWT and an API key request.
/// </summary>
public static class ClientClaims
{
    public const string ClientIdType = "client_id";
    public const string NameType = "name";
    public const string PlanType = "plan";
    public const string RoleType = "role";
    public const string AdminPolicy = "Admin";

    /// <summary>
    /// Builds the client claims written into a JWT or attached by the API key handler.
    /// </summary>
    /// <param name="id">The client id.</param>
    /// <param name="username">The client's username.</param>
    /// <param name="plan">The client's plan.</param>
    /// <param name="role">The client's role.</param>
    /// <returns>The claims, without the JWT-only sub claim.</returns>
    public static Claim[] Build(Guid id, string username, Plan plan, ClientRole role) =>
    [
        new Claim(ClientIdType, id.ToString()),
        new Claim(NameType, username),
        new Claim(PlanType, plan.ToString()),
        new Claim(RoleType, role.ToString())
    ];

    /// <summary>
    /// Returns the authenticated client's id.
    /// </summary>
    /// <param name="user">The request's principal.</param>
    /// <returns>The client id, or null when the request is not authenticated.</returns>
    public static Guid? GetClientId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClientIdType), out var id) ? id : null;

    /// <summary>
    /// Returns the authenticated client's plan.
    /// </summary>
    /// <param name="user">The request's principal.</param>
    /// <returns>The plan, or Free when the claim is missing.</returns>
    public static Plan GetPlan(this ClaimsPrincipal user) =>
        Enum.TryParse<Plan>(user.FindFirstValue(PlanType), out var plan) ? plan : Plan.Free;
}
