using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using TrMarket.Api.Auth;

namespace TrMarket.Api.OpenApi;

/// <summary>
/// Adds the title, the Bearer (JWT) and ApiKey security schemes, and marks every protected operation with them.
/// </summary>
/// <remarks>
/// Built like MatchForecast's BearerSecurityTransformer: a document transformer for the schemes, an operation transformer for the lock icon.
/// Anonymous operations (login, health) get no security requirement, so Scalar shows the lock only where it applies.
/// Two requirement objects mean OR in OpenAPI: either a JWT or an API key satisfies the operation.
/// </remarks>
public sealed class SecuritySchemeTransformer : IOpenApiDocumentTransformer, IOpenApiOperationTransformer
{
    public const string BearerScheme = "Bearer";
    public const string ApiKeyScheme = "ApiKey";

    /// <summary>
    /// Sets the document title and declares both security schemes.
    /// </summary>
    /// <param name="document">The OpenAPI document being built.</param>
    /// <param name="context">Transformer context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A completed task.</returns>
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Info = new OpenApiInfo
        {
            Title = "TR Market Events API",
            Version = "v1",
            Description = "Turkish corporate disclosures (KAP) and fund data (TEFAS) in English, as structured events."
        };

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();

        document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Access token from POST /v1/auth/token."
        };

        document.Components.SecuritySchemes[ApiKeyScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Name = ApiKeyAuthenticationHandler.HeaderName,
            Description = "Key from POST /v1/account/api-key."
        };

        return Task.CompletedTask;
    }

    /// <summary>
    /// Marks a protected operation as accepting either scheme and documents its 401 response.
    /// </summary>
    /// <param name="operation">The operation being built.</param>
    /// <param name="context">Transformer context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A completed task.</returns>
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
        {
            return Task.CompletedTask;
        }

        operation.Security =
        [
            new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(BearerScheme, context.Document)] = [] },
            new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(ApiKeyScheme, context.Document)] = [] }
        ];

        operation.Responses ??= new OpenApiResponses();
        operation.Responses.TryAdd("401", new OpenApiResponse { Description = "Unauthorized: a valid Bearer token or X-Api-Key is required." });
        return Task.CompletedTask;
    }
}
