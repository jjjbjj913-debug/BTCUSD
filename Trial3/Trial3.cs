using System;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class Trial3 : Robot
    {
        [Parameter("Entry timeframe", DefaultValue = "Minute5")] public TimeFrame EntryTimeFrame { get; set; }
        [Parameter("Trend timeframe", DefaultValue = "Minute15")] public TimeFrame TrendTimeFrame { get; set; }
        [Parameter("Entry fast EMA", DefaultValue = 8, MinValue = 1)] public int EntryFastEma { get; set; }
        [Parameter("Entry slow EMA", DefaultValue = 21, MinValue = 2)] public int EntrySlowEma { get; set; }
        [Parameter("Trend fast EMA", DefaultValue = 50, MinValue = 1)] public int TrendFastEma { get; set; }
        [Parameter("Trend slow EMA", DefaultValue = 200, MinValue = 2)] public int TrendSlowEma { get; set; }
        [Parameter("RSI period", DefaultValue = 14, MinValue = 2)] public int RsiPeriod { get; set; }
        [Parameter("Buy RSI minimum", DefaultValue = 55, MinValue = 50, MaxValue = 100)] public double BuyRsiMinimum { get; set; }
        [Parameter("Sell RSI maximum", DefaultValue = 45, MinValue = 0, MaxValue = 50)] public double SellRsiMaximum { get; set; }
        [Parameter("ADX period", DefaultValue = 14, MinValue = 2)] public int AdxPeriod { get; set; }
        [Parameter("Minimum ADX", DefaultValue = 20, MinValue = 0)] public double MinimumAdx { get; set; }
        [Parameter("ATR period", DefaultValue = 14, MinValue = 1)] public int AtrPeriod { get; set; }
        [Parameter("ATR stop multiplier", DefaultValue = 2.5, MinValue = 0.1)] public double AtrStopMultiplier { get; set; }
        [Parameter("Reward to risk", DefaultValue = 2.0, MinValue = 0.1)] public double RewardToRisk { get; set; }
        [Parameter("Risk per trade (%)", DefaultValue = 0.5, MinValue = 0.01, MaxValue = 100)] public double RiskPercent { get; set; }
        [Parameter("Bot label", DefaultValue = "trial3")] public string BotLabel { get; set; }

        private Bars entryBars, trendBars;
        private MovingAverage entryFast, entrySlow, trendFast, trendSlow;
        private RelativeStrengthIndex rsi;
        private DirectionalMovementSystem dms;
        private AverageTrueRange atr;

        protected override void OnStart()
        {
            if (EntryFastEma >= EntrySlowEma || TrendFastEma >= TrendSlowEma ||
                BuyRsiMinimum <= 50 || BuyRsiMinimum >= 100 ||
                SellRsiMaximum <= 0 || SellRsiMaximum >= 50 ||
                string.IsNullOrWhiteSpace(BotLabel) || Bars.TimeFrame != EntryTimeFrame)
            {
                Print("Invalid settings. Attach to the selected entry timeframe (default M5) and check EMA/RSI settings.");
                Stop();
                return;
            }

            entryBars = MarketData.GetBars(EntryTimeFrame, SymbolName);
            trendBars = MarketData.GetBars(TrendTimeFrame, SymbolName);
            entryFast = Indicators.MovingAverage(entryBars.ClosePrices, EntryFastEma, MovingAverageType.Exponential);
            entrySlow = Indicators.MovingAverage(entryBars.ClosePrices, EntrySlowEma, MovingAverageType.Exponential);
            trendFast = Indicators.MovingAverage(trendBars.ClosePrices, TrendFastEma, MovingAverageType.Exponential);
            trendSlow = Indicators.MovingAverage(trendBars.ClosePrices, TrendSlowEma, MovingAverageType.Exponential);
            rsi = Indicators.RelativeStrengthIndex(entryBars.ClosePrices, RsiPeriod);
            dms = Indicators.DirectionalMovementSystem(AdxPeriod);
            atr = Indicators.AverageTrueRange(AtrPeriod, MovingAverageType.Exponential);
            Print("trial3 running on ", SymbolName, ". Entry ", EntryTimeFrame, ", trend ", TrendTimeFrame, ", risk ", RiskPercent, "%.");
        }

        protected override void OnBar()
        {
            if (entryBars.Count < Math.Max(EntrySlowEma, Math.Max(RsiPeriod, AtrPeriod)) + 5 ||
                trendBars.Count < TrendSlowEma + 5 || Positions.Find(BotLabel, SymbolName) != null)
                return;

            int a = entryBars.Count - 2, b = entryBars.Count - 3, t = trendBars.Count - 2;
            if (b < 0 || t < 0) return;

            double ef = entryFast.Result[a], es = entrySlow.Result[a];
            double epf = entryFast.Result[b], eps = entrySlow.Result[b];
            double tf = trendFast.Result[t], ts = trendSlow.Result[t];
            double rv = rsi.Result[a], av = dms.ADX[a];
            double dp = dms.DIPlus[a], dm = dms.DIMinus[a], atrValue = atr.Result[a];

            if (double.IsNaN(atrValue) || double.IsInfinity(atrValue) || atrValue <= 0 ||
                double.IsNaN(av) || double.IsNaN(rv)) return;

            bool buy = ef > es && epf <= eps && tf > ts && av >= MinimumAdx && dp > dm && rv >= BuyRsiMinimum;
            bool sell = ef < es && epf >= eps && tf < ts && av >= MinimumAdx && dm > dp && rv <= SellRsiMaximum;

            if (buy) Enter(TradeType.Buy, atrValue);
            else if (sell) Enter(TradeType.Sell, atrValue);
        }

        private void Enter(TradeType side, double atrPrice)
        {
            double slPips = atrPrice * AtrStopMultiplier / Symbol.PipSize;
            double tpPips = slPips * RewardToRisk;
            double riskMoney = Account.Balance * RiskPercent / 100.0;
            if (slPips <= 0 || tpPips <= 0 || riskMoney <= 0) return;

            double volume = Symbol.VolumeForFixedRisk(riskMoney, slPips, RoundingMode.Down);
            volume = Symbol.NormalizeVolumeInUnits(volume, RoundingMode.Down);
            if (volume < Symbol.VolumeInUnitsMin)
            {
                Print("Trade skipped: risk-sized volume below broker minimum; risk limit preserved.");
                return;
            }
            if (volume > Symbol.VolumeInUnitsMax)
                volume = Symbol.NormalizeVolumeInUnits(Symbol.VolumeInUnitsMax, RoundingMode.Down);

            TradeResult result = ExecuteMarketOrder(side, SymbolName, volume, BotLabel, slPips, tpPips);
            if (!result.IsSuccessful) Print("Order failed: ", result.Error);
            else Print(side, " opened. Units=", volume, ", SL=", slPips, " pips, TP=", tpPips, " pips.");
        }
    }
}