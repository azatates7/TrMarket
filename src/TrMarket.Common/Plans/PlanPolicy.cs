using TrMarket.Common.Domain;

namespace TrMarket.Common.Plans;

/// <summary>
/// What each plan is allowed to do.
/// </summary>
/// <remarks>
/// Lives in Core because both the API (query delay, quotas) and the Worker (webhook delay) need it.
/// Null quota or history means unlimited.
/// </remarks>
public sealed record PlanPolicy(
    TimeSpan EventDelay,
    int? FundHistoryDays,
    int RequestsPerMinute,
    long? DailyQuota,
    long? MonthlyQuota,
    int MaxWebhooks,
    bool CanUseMetrics,
    bool CanUseCalendar)
{
    private static readonly PlanPolicy Free = new(TimeSpan.FromHours(24), 365, 30, 100, null, 0, false, false);
    private static readonly PlanPolicy Developer = new(TimeSpan.FromMinutes(15), null, 60, null, 10_000, 1, false, false);
    private static readonly PlanPolicy Pro = new(TimeSpan.Zero, null, 300, null, 100_000, 10, true, true);
    private static readonly PlanPolicy Business = new(TimeSpan.Zero, null, 1_000, null, null, 100, true, true);

    /// <summary>
    /// Returns the limits of a plan.
    /// </summary>
    /// <param name="plan">The client's plan.</param>
    /// <returns>The plan's policy.</returns>
    public static PlanPolicy For(Plan plan) => plan switch
    {
        Plan.Developer => Developer,
        Plan.Pro => Pro,
        Plan.Business => Business,
        _ => Free
    };
}
