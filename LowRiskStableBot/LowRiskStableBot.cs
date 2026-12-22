using System;
using cAlgo.API;
using cAlgo.API.Indicators;
namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class LowRiskStableBot : Robot
    {
        [Parameter("Fast MA Period", DefaultValue = 10, MinValue = 1)]
        public int FastMAPeriod { get; set; }
        [Parameter("Slow MA Period", DefaultValue = 30, MinValue = 2)]
        public int SlowMAPeriod { get; set; }
        [Parameter("ATR Period", DefaultValue = 14, MinValue = 1)]
        public int AtrPeriod { get; set; }
        [Parameter("ATR Multiplier (Risk)", DefaultValue = 2.0, MinValue = 0.1)]
        public double AtrMultiplier { get; set; }
        [Parameter("Lot Size (Fixed)", DefaultValue = 0.1, MinValue = 0.01)]
        public double FixedLotSize { get; set; }
        private MovingAverage _fastMA, _slowMA;
        private AverageTrueRange _atr;
        private const string Label = "LowRiskStableBot";
        protected override void OnStart()
        {
            if (FastMAPeriod >= SlowMAPeriod) { Print("Fast period must be less than slow period."); Stop(); return; }
            _fastMA = Indicators.MovingAverage(Bars.ClosePrices, FastMAPeriod, MovingAverageType.Exponential);
            _slowMA = Indicators.MovingAverage(Bars.ClosePrices, SlowMAPeriod, MovingAverageType.Exponential);
            _atr = Indicators.AverageTrueRange(AtrPeriod, MovingAverageType.Exponential);
            CheckForTrade();
        }
        protected override void OnBar() { CheckForTrade(); }
        private void CheckForTrade()
        {
            if (Positions.FindAll(Label, SymbolName).Length > 0) return;
            if (Bars.Count < Math.Max(SlowMAPeriod, AtrPeriod) + 3) return;
            double fast = _fastMA.Result.Last(1), slow = _slowMA.Result.Last(1);
            double prevFast = _fastMA.Result.Last(2), prevSlow = _slowMA.Result.Last(2);
            double atr = _atr.Result.Last(1);
            if (double.IsNaN(atr) || double.IsInfinity(atr) || atr <= 0) return;
            if (fast > slow && prevFast <= prevSlow) ExecuteTrade(TradeType.Buy, atr);
            else if (fast < slow && prevFast >= prevSlow) ExecuteTrade(TradeType.Sell, atr);
        }
        private void ExecuteTrade(TradeType side, double atr)
        {
            double slPips = atr * AtrMultiplier / Symbol.PipSize;
            double tpPips = atr * 3.0 / Symbol.PipSize;
            double volume = Symbol.NormalizeVolumeInUnits(Symbol.QuantityToVolumeInUnits(FixedLotSize), RoundingMode.Down);
            if (volume < Symbol.VolumeInUnitsMin || volume > Symbol.VolumeInUnitsMax) { Print("Invalid volume: {0}", volume); return; }
            var result = ExecuteMarketOrder(side, SymbolName, volume, Label, slPips, tpPips);
            if (!result.IsSuccessful) Print("Order failed: {0}", result.Error);
        }
    }
}