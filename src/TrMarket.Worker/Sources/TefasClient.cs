namespace TrMarket.Worker.Sources;

/// <summary>
/// Reads the fund list and fund prices from TEFAS.
/// </summary>
/// <remarks>
/// The 2026 TEFAS API returns prices per fund only, with a look-back of 1, 3, 6, 12, 36 or 60 months.
/// Fund size and investor count are no longer published as history, so the daily archive we build is itself an asset.
/// </remarks>
public interface ITefasClient
{
    /// <summary>
    /// Returns all funds traded on TEFAS.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The fund list.</returns>
    Task<IReadOnlyList<TefasFund>> GetFundsAsync(CancellationToken ct);

    /// <summary>
    /// Returns a fund's daily prices.
    /// </summary>
    /// <param name="code">The TEFAS fund code.</param>
    /// <param name="months">Look-back in months: 1, 3, 6, 12, 36 or 60.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Daily prices, any order.</returns>
    Task<IReadOnlyList<TefasPrice>> GetPricesAsync(string code, int months, CancellationToken ct);
}

public sealed record TefasFund(string Code, string Name, string? Manager, string? Type, string Currency);

public sealed record TefasPrice(DateOnly Date, decimal Price);

/// <summary>
/// Placeholder for the TEFAS client (tefas.gov.tr/api/funds/...).
/// </summary>
/// <remarks>
/// Fill in after confirming with Takasbank that the data may be used commercially.
/// The open-source tefas-crawler package documents the endpoints and response shapes.
/// </remarks>
/// <param name="http">HTTP client with the base address from Sources:Tefas:BaseUrl.</param>
public sealed class TefasClient(HttpClient http) : ITefasClient
{
    /// <inheritdoc />
    public Task<IReadOnlyList<TefasFund>> GetFundsAsync(CancellationToken ct) =>
        throw new NotImplementedException($"TEFAS client not implemented yet (base address {http.BaseAddress}).");

    /// <inheritdoc />
    public Task<IReadOnlyList<TefasPrice>> GetPricesAsync(string code, int months, CancellationToken ct) =>
        throw new NotImplementedException($"TEFAS client not implemented yet (base address {http.BaseAddress}).");
}
