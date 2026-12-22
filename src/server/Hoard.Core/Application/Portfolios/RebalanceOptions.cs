namespace Hoard.Core.Application.Portfolios;

public sealed class RebalanceOptions
{
    public const string SectionName = "Rebalancing";

    /// <summary>Smallest trade worth suggesting, in the portfolio's base currency.</summary>
    public decimal MinimumTradeValue { get; set; } = 1000m;

    /// <summary>Upper limit on a subclass's sell band, in percentage points of the whole portfolio.</summary>
    public decimal SellBandMaxPercentagePoints { get; set; } = 2.5m;

    /// <summary>Sell band as a percentage of the subclass's own target.</summary>
    public decimal SellBandRelativePercentage { get; set; } = 20m;
}
