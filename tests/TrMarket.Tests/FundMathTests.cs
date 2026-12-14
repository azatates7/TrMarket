using TrMarket.Api.Contracts;
using TrMarket.Api.Endpoints;

namespace TrMarket.Tests;

public class FundMathTests
{
    private static List<FundPricePoint> Series(params decimal[] prices) =>
        prices.Select((p, i) => new FundPricePoint(new DateOnly(2026, 1, 1).AddDays(i), p)).ToList();

    [Fact]
    public void ReturnSince_UsesLastPriceOnOrBeforeStart()
    {
        var prices = Series(100m, 110m, 120m);

        var result = FundMath.ReturnSince(prices, new DateOnly(2026, 1, 2));

        // Base is 110 (Jan 2), latest is 120.
        Assert.Equal(9.0909m, result);
    }

    [Fact]
    public void ReturnSince_NoPriceBeforeStart_ReturnsNull()
    {
        var prices = Series(100m, 110m);

        Assert.Null(FundMath.ReturnSince(prices, new DateOnly(2025, 12, 31)));
    }

    [Fact]
    public void MaxDrawdownPercent_FindsLargestFallFromPeak()
    {
        var prices = Series(100m, 120m, 90m, 130m, 117m);

        // 120 -> 90 is -25 %, larger than 130 -> 117 (-10 %).
        Assert.Equal(-25d, FundMath.MaxDrawdownPercent(prices));
    }

    [Fact]
    public void AnnualizedVolatilityPercent_FewerThan20Prices_ReturnsNull()
    {
        Assert.Null(FundMath.AnnualizedVolatilityPercent(Series(100m, 101m, 102m)));
    }

    [Fact]
    public void AnnualizedVolatilityPercent_ConstantPrice_IsZero()
    {
        var prices = Series(Enumerable.Repeat(100m, 30).ToArray());

        Assert.Equal(0d, FundMath.AnnualizedVolatilityPercent(prices));
    }
}
