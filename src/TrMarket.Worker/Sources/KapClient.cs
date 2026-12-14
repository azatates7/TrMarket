namespace TrMarket.Worker.Sources;

/// <summary>
/// Reads disclosures and the company list from KAP.
/// </summary>
public interface IKapClient
{
    /// <summary>
    /// Returns disclosures published after the given KAP id, oldest first.
    /// </summary>
    /// <param name="lastDisclosureId">The highest KAP id already stored, or 0.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>New disclosures.</returns>
    Task<IReadOnlyList<KapDisclosure>> GetDisclosuresAfterAsync(long lastDisclosureId, CancellationToken ct);

    /// <summary>
    /// Returns all listed companies with their index memberships.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The company list.</returns>
    Task<IReadOnlyList<KapCompany>> GetCompaniesAsync(CancellationToken ct);
}

public sealed record KapDisclosure(long Id, string? Ticker, DateTimeOffset PublishedAt, string Title, string Body, string Url);

public sealed record KapCompany(string Ticker, string Name, string? Sector, string[] Indices);

/// <summary>
/// Placeholder for the MKK KAP Veri Yayın Servisi (REST) client.
/// </summary>
/// <remarks>
/// The service is offered to licensed data vendors; its contract and technical guide come with the MKK agreement.
/// Fill in the two methods once that guide is in hand.
/// Scraping kap.org.tr instead is not recommended for a paid product.
/// </remarks>
/// <param name="http">HTTP client with the base address from Sources:Kap:BaseUrl.</param>
public sealed class KapClient(HttpClient http) : IKapClient
{
    /// <inheritdoc />
    public Task<IReadOnlyList<KapDisclosure>> GetDisclosuresAfterAsync(long lastDisclosureId, CancellationToken ct) =>
        throw new NotImplementedException($"KAP data service contract pending (base address {http.BaseAddress}).");

    /// <inheritdoc />
    public Task<IReadOnlyList<KapCompany>> GetCompaniesAsync(CancellationToken ct) =>
        throw new NotImplementedException($"KAP data service contract pending (base address {http.BaseAddress}).");
}
