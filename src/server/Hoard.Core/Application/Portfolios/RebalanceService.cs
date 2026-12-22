using Hoard.Core.Domain.Entities;
using Microsoft.Extensions.Options;

namespace Hoard.Core.Application.Portfolios;

public interface IRebalanceService
{
    List<RebalanceActionDto> DeriveRebalanceActions(decimal totalValue, List<AssetSubclassExposureDto> subclassExposureDtos);
}

public class RebalanceService(IOptions<RebalanceOptions> options) : IRebalanceService
{
    private readonly RebalanceOptions _options = options.Value;

    public List<RebalanceActionDto> DeriveRebalanceActions(decimal totalValue, List<AssetSubclassExposureDto> subclassExposureDtos)
    {
        var cash = subclassExposureDtos
            .SingleOrDefault(x => x.Id == AssetSubclass.Cash)?.Value ?? 0m;

        var nonCash = subclassExposureDtos
            .Where(x => x.Id != AssetSubclass.Cash)
            .ToList();

        var reductions = nonCash
            .Where(IsAboveSellBand)
            .Where(x => IsTradeable(x.DeviationValue))
            .Select(x => CreateAction(x, "Reduce", x.DeviationValue))
            .OrderByDescending(x => x.Amount)
            .ToList();

        var additions = AllocateTopUps(nonCash, cash + reductions.Sum(x => x.Amount))
            .Select(x => CreateAction(x.Subclass, "Add", x.Amount))
            .OrderByDescending(x => x.Amount);

        return [.. reductions, .. additions];
    }

    private bool IsAboveSellBand(AssetSubclassExposureDto subclass)
    {
        var band = Math.Min(
            _options.SellBandMaxPercentagePoints,
            _options.SellBandRelativePercentage / 100m * subclass.TargetPercentage);

        return subclass.Percentage > subclass.TargetPercentage + band;
    }

    private bool IsTradeable(decimal amount) => amount > 0m && amount >= _options.MinimumTradeValue;

    private List<TopUp> AllocateTopUps(IEnumerable<AssetSubclassExposureDto> subclasses, decimal cash)
    {
        var candidates = subclasses
            .Where(x => x.DeviationValue < 0m && x.TargetValue > 0m)
            .OrderByDescending(RelativeShortfall)
            .ToList();

        while (cash > 0m && candidates.Count > 0)
        {
            var topUps = WaterFill(candidates, cash);

            var smallest = topUps
                .OrderBy(x => x.Amount)
                .ThenBy(x => RelativeShortfall(x.Subclass))
                .First();

            if (IsTradeable(smallest.Amount))
            {
                return topUps;
            }

            candidates.Remove(smallest.Subclass);
        }

        return [];
    }

    /// <summary>
    /// Raises the worst relative shortfalls together until the cash runs out, leaving every
    /// topped-up subclass the same percentage below its target.
    /// </summary>
    /// <param name="candidates">Underweight subclasses, largest relative shortfall first.</param>
    /// <param name="cash">Cash available to spend.</param>
    private static List<TopUp> WaterFill(List<AssetSubclassExposureDto> candidates, decimal cash)
    {
        var spend = Math.Min(cash, candidates.Sum(Shortfall));
        var remainingShortfall = 0m;
        var shortfallSum = 0m;
        var targetSum = 0m;

        for (var i = 0; i < candidates.Count; i++)
        {
            shortfallSum += Shortfall(candidates[i]);
            targetSum += candidates[i].TargetValue;
            remainingShortfall = (shortfallSum - spend) / targetSum;

            if (i + 1 < candidates.Count && remainingShortfall >= RelativeShortfall(candidates[i + 1]))
            {
                break;
            }
        }

        return candidates
            .Select(x => new TopUp(
                x,
                RoundDownTo2Dp(Math.Max(0m, Shortfall(x) - remainingShortfall * x.TargetValue))))
            .ToList();
    }

    /// <summary>
    /// Rounds down so that top-ups never add up to more than the available cash. The first
    /// rounding removes division noise, which would otherwise turn 1000 into 999.99.
    /// </summary>
    private static decimal RoundDownTo2Dp(decimal value) =>
        Math.Round(Math.Round(value, 10), 2, MidpointRounding.ToZero);

    private static decimal Shortfall(AssetSubclassExposureDto subclass) => -subclass.DeviationValue;

    private static decimal RelativeShortfall(AssetSubclassExposureDto subclass) =>
        Shortfall(subclass) / subclass.TargetValue;

    private static RebalanceActionDto CreateAction(AssetSubclassExposureDto subclass, string action, decimal amount) =>
        new()
        {
            AssetSubclassId = subclass.Id,
            AssetSubclassName = subclass.Name,
            Colour = subclass.Colour,
            RebalanceAction = action,
            Amount = amount
        };

    private sealed record TopUp(AssetSubclassExposureDto Subclass, decimal Amount);
}
