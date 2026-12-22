using System;
using cAlgo.API;
using cAlgo.API.Indicators;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class UltraLowRiskMiniBot : Robot
    {
        [Parameter("Fast MA Period", DefaultValue = 8, MinValue = 1)]
        public int FastMAPeriod { get; set; }
        [Parameter("Slow MA Period", DefaultValue = 21, MinValue = 2)]
        public int SlowMAPeriod { get; set; }
        [Parameter("ATR Period", DefaultValue = 10, MinValue = 1)]
        public int AtrPeriod { get; set; }
        [Parameter("ATR Multiplier (Risk)", DefaultValue = 2.5, MinValue = 0.1)]
        public double AtrMultiplier { get; set; }
        [Parameter("Target R:R Ratio", DefaultValue = 2.0, MinValue = 0.1)]
        public double RewardToRiskRatio { get; set; }
        [Parameter("Risk Percentage per Trade", DefaultValue = 1.0, MinValue = 0.01, MaxValue = 100)]
        public double RiskPerTradePercentage { get; set; }

        private MovingAverage fastMA;
        private MovingAverage slowMA;
        private AverageTrueRange atr;
        private const string Label = "UltraLowRiskMiniBot";

        protected override void OnStart()
        {
            if (FastMAPeriod >= SlowMAPeriod)
            {
                Print("Fast MA period must be lower than slow MA period.");
                Stop();
                return;
            }

            fastMA = Indicators.MovingAverage(Bars.ClosePrices, FastMAPeriod, MovingAverageType.Exponential);
            slowMA = Indicators.MovingAverage(Bars.ClosePrices, SlowMAPeriod, MovingAverageType.Exponential);
            atr = Indicators.AverageTrueRange(AtrPeriod, MovingAverageType.Exponential);
        }

        protected override void OnBar()
        {
            if (Bars.Count < Math.Max(SlowMAPeriod, AtrPeriod) + 3)
                return;

            if (Positions.Find(Label, SymbolName) != null)
                return;

            double fast = fastMA.Result.Last(1);
            double slow = slowMA.Result.Last(1);
            double previousFast = fastMA.Result.Last(2);
            double previousSlow = slowMA.Result.Last(2);
            double atrPrice = atr.Result.Last(1);

            if (double.IsNaN(atrPrice) || double.IsInfinity(atrPrice) || atrPrice < Symbol.PipSize * 0.5)
                return;

            if (fast > slow && previousFast <= previousSlow)
                Enter(TradeType.Buy, atrPrice);
            else if (fast < slow && previousFast >= previousSlow)
                Enter(TradeType.Sell, atrPrice);
        }

        private void Enter(TradeType side, double atrPrice)
        {
            double stopLossPips = atrPrice * AtrMultiplier / Symbol.PipSize;
            double takeProfitPips = stopLossPips * RewardToRiskRatio;
            if (stopLossPips <= 0 || takeProfitPips <= 0)
                return;

            double riskAmount = Account.Balance * RiskPerTradePercentage / 100.0;
            if (riskAmount <= 0)
                return;

            // cTrader returns volume in units. Do not force the minimum if it would exceed the requested risk.
            double volume = Symbol.VolumeForFixedRisk(riskAmount, stopLossPips, RoundingMode.Down);
            volume = Symbol.NormalizeVolumeInUnits(volume, RoundingMode.Down);

            if (volume < Symbol.VolumeInUnitsMin)
            {
                Print("Trade skipped: calculated volume {0} is below symbol minimum {1}; risk limit preserved.", volume, Symbol.VolumeInUnitsMin);
                return;
            }
            if (volume > Symbol.VolumeInUnitsMax)
                volume = Symbol.NormalizeVolumeInUnits(Symbol.VolumeInUnitsMax, RoundingMode.Down);

            var result = ExecuteMarketOrder(side, SymbolName, volume, Label, stopLossPips, takeProfitPips);
            if (!result.IsSuccessful)
                Print("Order failed: {0}", result.Error);
            else
                Print("{0} opened. Volume={1}, SL={2} pips, TP={3} pips, planned risk={4}.", side, volume, stopLossPips, takeProfitPips, riskAmount);
        }
    }
}