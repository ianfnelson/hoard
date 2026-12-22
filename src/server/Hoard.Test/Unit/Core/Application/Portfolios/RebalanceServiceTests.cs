using Hoard.Core.Application.Portfolios;
using Hoard.Core.Domain.Entities;
using Microsoft.Extensions.Options;

namespace Hoard.Test.Unit.Core.Application.Portfolios;

public class RebalanceServiceTests
{
    private const decimal TotalValue = 100_000m;

    private readonly RebalanceService _service = CreateService();

    [Fact]
    public void DeriveRebalanceActions_EmptyPortfolio_ReturnsEmptyList()
    {
        var result = _service.DeriveRebalanceActions(0m, []);

        Assert.Empty(result);
    }

    [Fact]
    public void DeriveRebalanceActions_NoDeviations_ReturnsEmptyList()
    {
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(1, "Stocks", target: 60m, value: 60_000m),
            CreateSubclass(2, "Bonds", target: 40m, value: 40_000m)
        ]);

        Assert.Empty(result);
    }

    [Fact]
    public void DeriveRebalanceActions_WorkedExample_TopsUpWorstRelativeShortfalls()
    {
        const decimal total = 495_941.87m;

        var result = _service.DeriveRebalanceActions(total,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", 0m, 2_730.35m, total),
            CreateSubclass(101, "Global", 30m, 145_202.99m, total),
            CreateSubclass(102, "Govt Bonds", 20m, 100_904.00m, total),
            CreateSubclass(103, "Infrastructure", 10m, 52_692.43m, total),
            CreateSubclass(104, "EM", 8m, 38_740.05m, total),
            CreateSubclass(105, "Japan", 6m, 32_894.94m, total),
            CreateSubclass(106, "UK Large-Cap", 6m, 30_719.04m, total),
            CreateSubclass(107, "Money Market", 5m, 25_026.99m, total),
            CreateSubclass(108, "Europe", 5m, 23_970.24m, total),
            CreateSubclass(109, "Precious Metals", 5m, 21_685.76m, total),
            CreateSubclass(110, "Commodities", 5m, 21_375.08m, total)
        ]);

        Assert.Equal(2, result.Count);
        AssertAction(result[0], "Add", 110, 1_520.51m, tolerance: 0.01m);
        AssertAction(result[1], "Add", 109, 1_209.84m, tolerance: 0.01m);
        Assert.True(result.Sum(x => x.Amount) <= 2_730.35m);

        const decimal target = total * 0.05m;
        Assert.Equal(7.67m, 100m * (target - 21_375.08m - result[0].Amount) / target, 2);
        Assert.Equal(7.67m, 100m * (target - 21_685.76m - result[1].Amount) / target, 2);
    }

    [Theory]
    [InlineData(30, 32_499.99, false)]
    [InlineData(30, 32_500.00, false)]
    [InlineData(30, 32_500.01, true)]
    [InlineData(20, 22_500.00, false)]
    [InlineData(20, 22_500.01, true)]
    [InlineData(10, 12_000.00, false)]
    [InlineData(10, 12_000.01, true)]
    [InlineData(8, 9_600.00, false)]
    [InlineData(8, 9_600.01, true)]
    [InlineData(6, 7_200.00, false)]
    [InlineData(6, 7_200.01, true)]
    [InlineData(5, 5_999.99, false)]
    [InlineData(5, 6_000.00, false)]
    [InlineData(5, 6_000.01, true)]
    public void DeriveRebalanceActions_SellBand_ReducesToTargetOnlyWhenStrictlyAbove(
        decimal target, decimal value, bool expectReduce)
    {
        var result = _service.DeriveRebalanceActions(TotalValue,
            [CreateSubclass(1, "Stocks", target, value, assetClassId: 10)]);

        if (expectReduce)
        {
            AssertAction(Assert.Single(result), "Reduce", 1, value - target * 1_000m);
        }
        else
        {
            Assert.Empty(result);
        }
    }

    [Fact]
    public void DeriveRebalanceActions_AboveSellBandButBelowMinimumTrade_NoReduceAction()
    {
        // 2% target sells above 2.4%, but trimming 2.9% back to target is only 900.
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(1, "Stocks", target: 2m, value: 2_900m),
            CreateSubclass(2, "Bonds", target: 50m, value: 40_000m)
        ]);

        Assert.Empty(result);
    }

    [Theory]
    [InlineData(1_000.00, true)]
    [InlineData(999.99, false)]
    public void DeriveRebalanceActions_ZeroTargetHolding_FullyReducedWhenAtLeastMinimum(decimal value, bool expectReduce)
    {
        var result = _service.DeriveRebalanceActions(TotalValue,
            [CreateSubclass(1, "Legacy", target: 0m, value)]);

        if (expectReduce)
        {
            AssertAction(Assert.Single(result), "Reduce", 1, value);
        }
        else
        {
            Assert.Empty(result);
        }
    }

    [Fact]
    public void DeriveRebalanceActions_SufficientCash_FillsToTargetAndLeavesTheRestAsCash()
    {
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: 5_000m),
            CreateSubclass(2, "Bonds", target: 20m, value: 18_000m, assetClassId: 20)
        ]);

        AssertAction(Assert.Single(result), "Add", 2, 2_000m);
    }

    [Theory]
    [InlineData(1_000)]
    [InlineData(2_000)]
    public void DeriveRebalanceActions_InsufficientCash_SpendsExactlyTheAvailableCash(decimal cash)
    {
        // These targets make the water level a recurring decimal in both rounding directions.
        foreach (var target in new[] { 7m, 11m, 13m, 17m, 19m, 23m, 35m })
        {
            var result = _service.DeriveRebalanceActions(TotalValue,
            [
                CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: cash),
                CreateSubclass(2, "Bonds", target, value: target * 1_000m - 5_000m)
            ]);

            AssertAction(Assert.Single(result), "Add", 2, cash);
        }
    }

    [Fact]
    public void DeriveRebalanceActions_CashBelowMinimumTrade_NoAddActions()
    {
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: 999.99m),
            CreateSubclass(2, "Bonds", target: 20m, value: 15_000m)
        ]);

        Assert.Empty(result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5_000)]
    public void DeriveRebalanceActions_NoPositiveCash_NoAddActions(decimal cash)
    {
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: cash),
            CreateSubclass(2, "Bonds", target: 20m, value: 15_000m)
        ]);

        Assert.Empty(result);
    }

    [Fact]
    public void DeriveRebalanceActions_LowerBandBreached_DoesNotSellElsewhereToFundIt()
    {
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(1, "Stocks", target: 30m, value: 32_000m),
            CreateSubclass(2, "Commodities", target: 5m, value: 1_000m)
        ]);

        Assert.Empty(result);
    }

    [Fact]
    public void DeriveRebalanceActions_SufficientCash_OrdersAddsByAmountDescending()
    {
        // Relative shortfalls run the other way (10%, 20%, 30%).
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: 10_000m),
            CreateSubclass(3, "Commodities", target: 5m, value: 3_500m),
            CreateSubclass(2, "Bonds", target: 10m, value: 8_000m),
            CreateSubclass(1, "Stocks", target: 40m, value: 36_000m)
        ]);

        Assert.Collection(result,
            x => AssertAction(x, "Add", 1, 4_000m),
            x => AssertAction(x, "Add", 2, 2_000m),
            x => AssertAction(x, "Add", 3, 1_500m));
    }

    [Fact]
    public void DeriveRebalanceActions_LimitedCash_PrefersRelativeOverAbsoluteShortfall()
    {
        // Stocks is short by more money (2,000 vs 1,500) but by less of its target (5% vs 30%).
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: 1_200m),
            CreateSubclass(1, "Stocks", target: 40m, value: 38_000m),
            CreateSubclass(2, "Commodities", target: 5m, value: 3_500m)
        ]);

        AssertAction(Assert.Single(result), "Add", 2, 1_200m);
    }

    [Fact]
    public void DeriveRebalanceActions_LimitedCash_LeavesToppedUpSubclassesEquallyShort()
    {
        // Shortfalls of 40% and 30% both end at 20%; the 10% shortfall is never reached.
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: 4_000m),
            CreateSubclass(1, "Stocks", target: 30m, value: 27_000m),
            CreateSubclass(2, "Bonds", target: 20m, value: 14_000m),
            CreateSubclass(3, "Commodities", target: 10m, value: 6_000m)
        ]);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, x => x is { AssetSubclassId: 2, Amount: 2_000m });
        Assert.Contains(result, x => x is { AssetSubclassId: 3, Amount: 2_000m });
    }

    [Fact]
    public void DeriveRebalanceActions_TopUpBelowMinimum_IsDroppedAndItsShareGoesToTheOthers()
    {
        // Evening out would give Commodities 1,600 and Property 800.
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: 2_400m),
            CreateSubclass(1, "Commodities", target: 10m, value: 6_000m),
            CreateSubclass(2, "Property", target: 5m, value: 3_000m)
        ]);

        AssertAction(Assert.Single(result), "Add", 1, 2_400m);
    }

    [Fact]
    public void DeriveRebalanceActions_SeveralTopUpsBelowMinimum_DropsSmallestUntilTheRestQualify()
    {
        // Evening out gives 700/600/500, then 950/850 without Property, then 1,800 to Commodities alone.
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: 1_800m),
            CreateSubclass(1, "Property", target: 5m, value: 3_200m),
            CreateSubclass(2, "Commodities", target: 5m, value: 3_000m),
            CreateSubclass(3, "Precious Metals", target: 5m, value: 3_100m)
        ]);

        AssertAction(Assert.Single(result), "Add", 2, 1_800m);
    }

    [Fact]
    public void DeriveRebalanceActions_SaleProceeds_FundAddsInTheSameRun()
    {
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: 500m),
            CreateSubclass(2, "Bonds", target: 20m, value: 15_000m),
            CreateSubclass(1, "Stocks", target: 30m, value: 33_000m)
        ]);

        Assert.Collection(result,
            x => AssertAction(x, "Reduce", 1, 3_000m),
            x => AssertAction(x, "Add", 2, 3_500m));
    }

    [Fact]
    public void DeriveRebalanceActions_ListsReducesBeforeAdds_EachLargestFirst()
    {
        var result = _service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(1, "Property", target: 20m, value: 15_000m),
            CreateSubclass(2, "Commodities", target: 10m, value: 13_000m),
            CreateSubclass(3, "Bonds", target: 40m, value: 32_000m),
            CreateSubclass(4, "Stocks", target: 30m, value: 40_000m)
        ]);

        Assert.Equal([4, 2, 3, 1], result.Select(x => x.AssetSubclassId));
        Assert.Equal(["Reduce", "Reduce", "Add", "Add"], result.Select(x => x.RebalanceAction));
    }

    [Theory]
    [InlineData(0, 5_000)]
    [InlineData(20, 5_000)]
    [InlineData(5, 30_000)]
    public void DeriveRebalanceActions_NeverSuggestsActionForCash(decimal target, decimal value)
    {
        var result = _service.DeriveRebalanceActions(TotalValue,
            [CreateSubclass(AssetSubclass.Cash, "Cash", target, value)]);

        Assert.Empty(result);
    }

    [Theory]
    [InlineData(30, 35_000.00, false)]
    [InlineData(30, 35_000.01, true)]
    [InlineData(10, 12_500.00, false)]
    [InlineData(10, 12_500.01, true)]
    public void DeriveRebalanceActions_ConfiguredBands_AreHonoured(decimal target, decimal value, bool expectReduce)
    {
        var service = CreateService(new RebalanceOptions
        {
            MinimumTradeValue = 0m,
            SellBandMaxPercentagePoints = 5m,
            SellBandRelativePercentage = 25m
        });

        var result = service.DeriveRebalanceActions(TotalValue, [CreateSubclass(1, "Stocks", target, value)]);

        Assert.Equal(expectReduce, result.Count == 1);
    }

    [Fact]
    public void DeriveRebalanceActions_ZeroMinimumTrade_AllowsSmallTopUpsButNotEmptyOnes()
    {
        var service = CreateService(new RebalanceOptions { MinimumTradeValue = 0m });

        // 10 brings Commodities only part of the way down to Stocks' shortfall.
        var result = service.DeriveRebalanceActions(TotalValue,
        [
            CreateSubclass(AssetSubclass.Cash, "Cash", target: 0m, value: 10m),
            CreateSubclass(1, "Stocks", target: 40m, value: 38_000m),
            CreateSubclass(2, "Commodities", target: 5m, value: 3_500m)
        ]);

        AssertAction(Assert.Single(result), "Add", 2, 10m);
    }

    private static RebalanceService CreateService(RebalanceOptions? options = null) =>
        new(Options.Create(options ?? new RebalanceOptions()));

    private static void AssertAction(
        RebalanceActionDto action, string expectedAction, int expectedSubclassId, decimal expectedAmount, decimal tolerance = 0m)
    {
        Assert.Equal(expectedAction, action.RebalanceAction);
        Assert.Equal(expectedSubclassId, action.AssetSubclassId);
        Assert.InRange(action.Amount, expectedAmount - tolerance, expectedAmount + tolerance);
    }

    private static AssetSubclassExposureDto CreateSubclass(
        int id,
        string name,
        decimal target,
        decimal value,
        decimal totalValue = TotalValue,
        int assetClassId = 999)
    {
        var targetValue = totalValue * target / 100m;

        return new AssetSubclassExposureDto
        {
            Id = id,
            Name = name,
            Colour = "#000000",
            AssetClassId = assetClassId,
            AssetClassName = "Test Class",
            AssetClassColour = "#111111",
            Value = value,
            Percentage = value / totalValue * 100m,
            TargetValue = Math.Round(targetValue, 2, MidpointRounding.AwayFromZero),
            TargetPercentage = target,
            DeviationValue = Math.Round(value - targetValue, 2, MidpointRounding.AwayFromZero)
        };
    }
}
