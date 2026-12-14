using TrMarket.Common.Domain;

namespace TrMarket.Data.Entities;

/// <summary>
/// A company listed on Borsa Istanbul that publishes disclosures on KAP.
/// </summary>
public sealed class Company
{
    public required string Ticker { get; set; }
    public required string Name { get; set; }
    public string? Sector { get; set; }
    public string[] Indices { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// A KAP disclosure together with its English enrichment.
/// </summary>
/// <remarks>
/// The Turkish original is never overwritten.
/// English fields are filled by the enrichment job and stay null until then.
/// </remarks>
public sealed class DisclosureEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public long KapDisclosureId { get; set; }
    public string? Ticker { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
    public DateTimeOffset IngestedAt { get; set; }
    public required string TitleTr { get; set; }
    public required string BodyTr { get; set; }
    public required string SourceUrl { get; set; }

    public EventType Type { get; set; } = EventType.Other;
    public Importance Importance { get; set; } = Importance.Low;
    public string? TitleEn { get; set; }
    public string? SummaryEn { get; set; }

    /// <summary>
    /// Typed event fields serialized as an EventFields JSON document (jsonb).
    /// </summary>
    public string? FieldsJson { get; set; }

    /// <summary>
    /// The date that matters for calendars: ex-date for dividends, rights start for capital increases, trade date for buybacks.
    /// </summary>
    public DateOnly? KeyDate { get; set; }

    public EnrichmentStatus EnrichmentStatus { get; set; } = EnrichmentStatus.Pending;
    public int EnrichmentAttempts { get; set; }
    public DateTimeOffset? EnrichedAt { get; set; }

    /// <summary>
    /// Set once webhook deliveries have been created for this event.
    /// </summary>
    public DateTimeOffset? DispatchedAt { get; set; }
}

/// <summary>
/// An investment fund traded on TEFAS.
/// </summary>
public sealed class Fund
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Manager { get; set; }
    public string? FundType { get; set; }
    public string Currency { get; set; } = "TRY";
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Daily unit price of a fund.
/// </summary>
public sealed class FundPrice
{
    public required string FundCode { get; set; }
    public DateOnly Date { get; set; }
    public decimal Price { get; set; }
}

/// <summary>
/// A customer of the API who logs in with a username and password to get an access token.
/// </summary>
public sealed class ApiClient
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>
    /// Stored lowercase and trimmed; unique.
    /// </summary>
    public required string Username { get; set; }

    /// <summary>
    /// ASP.NET Core Identity PasswordHasher output (PBKDF2), never the plain password.
    /// </summary>
    public required string PasswordHash { get; set; }

    public ClientRole Role { get; set; } = ClientRole.User;

    /// <summary>
    /// SHA-256 of the client's current API key, or null when no key has been created.
    /// </summary>
    public string? ApiKeyHash { get; set; }
    public Plan Plan { get; set; } = Plan.Free;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// A client's request to be notified about matching events.
/// </summary>
/// <remarks>
/// Empty Types or Tickers mean "all".
/// </remarks>
public sealed class WebhookSubscription
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ApiClientId { get; set; }
    public ApiClient ApiClient { get; set; } = null!;
    public required string Url { get; set; }
    public required string Secret { get; set; }
    public EventType[] Types { get; set; } = [];
    public string[] Tickers { get; set; } = [];
    public Importance MinImportance { get; set; } = Importance.Low;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// One event sent to one subscription, retried with exponential backoff.
/// </summary>
public sealed class WebhookDelivery
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid SubscriptionId { get; set; }
    public WebhookSubscription Subscription { get; set; } = null!;
    public Guid EventId { get; set; }
    public DisclosureEvent Event { get; set; } = null!;
    public DeliveryStatus Status { get; set; } = DeliveryStatus.Pending;
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
}

/// <summary>
/// One run of a Worker job, for the admin job history.
/// </summary>
/// <remarks>
/// Like MatchForecast's job_run_details, but written for every Quartz job by one listener instead of by each job.
/// Only runs that processed something or failed are stored; the 15-second webhook job would otherwise add thousands of empty rows a day.
/// </remarks>
public sealed class JobRun
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Job { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset FinishedAt { get; set; }
    public bool Succeeded { get; set; }

    /// <summary>
    /// Records the job reported as processed (context.Result), or 0.
    /// </summary>
    public int Processed { get; set; }

    public string? Error { get; set; }
}

/// <summary>
/// Request count of a client for one UTC day.
/// </summary>
/// <remarks>
/// Daily rows serve both the daily (Free) and the monthly (paid) quotas.
/// </remarks>
public sealed class UsageCounter
{
    public Guid ApiClientId { get; set; }
    public DateOnly Day { get; set; }
    public long Count { get; set; }
}
