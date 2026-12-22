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
        [Parameter("Lot Size (Fixed)", DefaultValue = 0.1, MinValue = 0.001)]
        public double FixedLotSize { get; set; }
        private MovingAverage fast, slow;
        private AverageTrueRange atr;
        private const string Label = "LowRiskStableBot";
        protected override void OnStart()
        {
            if (FastMAPeriod >= SlowMAPeriod) { Print("Fast period must be below slow period."); Stop(); return; }
            fast = Indicators.MovingAverage(Bars.ClosePrices, FastMAPeriod, MovingAverageType.Exponential);
            slow = Indicators.MovingAverage(Bars.ClosePrices, SlowMAPeriod, MovingAverageType.Exponential);
            atr = Indicators.AverageTrueRange(AtrPeriod, MovingAverageType.Exponential);
        }
        protected override void OnBar()
        {
            if (Bars.Count < Math.Max(SlowMAPeriod, AtrPeriod) + 3) return;
            if (Positions.Find(Label, SymbolName) != null) return;
            double f = fast.Result.Last(1), s = slow.Result.Last(1);
            double fp = fast.Result.Last(2), sp = slow.Result.Last(2);
            double a = atr.Result.Last(1);
            if (double.IsNaN(a) || double.IsInfinity(a) || a <= 0) return;
            if (f > s && fp <= sp) Enter(TradeType.Buy, a);
            else if (f < s && fp >= sp) Enter(TradeType.Sell, a);
        }
        private void Enter(TradeType side, double a)
        {
            double sl = a * AtrMultiplier / Symbol.PipSize;
            double tp = a * 3.0 / Symbol.PipSize;
            double volume = Symbol.NormalizeVolumeInUnits(Symbol.QuantityToVolumeInUnits(FixedLotSize), RoundingMode.Down);
            if (volume < Symbol.VolumeInUnitsMin || volume > Symbol.VolumeInUnitsMax) { Print("Invalid volume: {0}", volume); return; }
            var result = ExecuteMarketOrder(side, SymbolName, volume, Label, sl, tp);
            if (!result.IsSuccessful) Print("Order failed: {0}", result.Error);
        }
    }
}