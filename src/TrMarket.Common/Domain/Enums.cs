namespace TrMarket.Common.Domain;

/// <summary>
/// Corporate event categories extracted from KAP disclosures.
/// </summary>
/// <remarks>
/// Serialized as snake_case in the public API (dividend, capital_increase_rights, ...).
/// </remarks>
public enum EventType
{
    Other = 0,
    Dividend,
    CapitalIncreaseRights,
    CapitalIncreaseBonus,
    ShareBuyback,
    MergerAcquisition,
    BoardChange,
    FinancialReport,
    MaterialEvent,
    InsiderTrade
}

/// <summary>
/// How much an event is likely to move the stock, as judged during enrichment.
/// </summary>
public enum Importance
{
    Low = 0,
    Medium = 1,
    High = 2
}

/// <summary>
/// Subscription plan of an API client.
/// </summary>
public enum Plan
{
    Free = 0,
    Developer = 1,
    Pro = 2,
    Business = 3
}

/// <summary>
/// What a client may do beyond its plan.
/// </summary>
/// <remarks>
/// Admin is carried in the token's role claim and checked by the "Admin" authorization policy.
/// </remarks>
public enum ClientRole
{
    User = 0,
    Admin = 1
}

/// <summary>
/// Where a disclosure is in the translation and extraction pipeline.
/// </summary>
public enum EnrichmentStatus
{
    Pending = 0,
    Done = 1,
    Failed = 2
}

/// <summary>
/// State of a single webhook delivery attempt chain.
/// </summary>
public enum DeliveryStatus
{
    Pending = 0,
    Delivered = 1,
    Failed = 2
}
