using System;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class XAUUSDScalper : Robot
    {
        [Parameter("Fast EMA Period", DefaultValue = 9)]
        public int FastEmaPeriod { get; set; }

        [Parameter("Slow EMA Period", DefaultValue = 21)]
        public int SlowEmaPeriod { get; set; }

        [Parameter("RSI Period", DefaultValue = 14)]
        public int RsiPeriod { get; set; }

        [Parameter("RSI Overbought", DefaultValue = 70)]
        public int RsiOverbought { get; set; }

        [Parameter("RSI Oversold", DefaultValue = 30)]
        public int RsiOversold { get; set; }

        [Parameter("ATR Period", DefaultValue = 14)]
        public int AtrPeriod { get; set; }

        [Parameter("ATR SL Multiplier", DefaultValue = 1.5)]
        public double AtrSlMultiplier { get; set; }

        [Parameter("ATR TP Multiplier", DefaultValue = 1.0)]
        public double AtrTpMultiplier { get; set; }

        [Parameter("Risk % per Trade", DefaultValue = 0.5, MinValue = 0.1, MaxValue = 5)]
        public double RiskPercent { get; set; }

        [Parameter("Max Daily Trades", DefaultValue = 8)]
        public int MaxDailyTrades { get; set; }

        private ExponentialMovingAverage _fastEma;
        private ExponentialMovingAverage _slowEma;
        private RelativeStrengthIndex _rsi;
        private AverageTrueRange _atr;
        private int _dailyTradeCount;
        private DateTime _lastTradeDay;

        protected override void OnStart()
        {
            _fastEma = Indicators.ExponentialMovingAverage(Bars.ClosePrices, FastEmaPeriod);
            _slowEma = Indicators.ExponentialMovingAverage(Bars.ClosePrices, SlowEmaPeriod);
            _rsi = Indicators.RelativeStrengthIndex(Bars.ClosePrices, RsiPeriod);
            _atr = Indicators.AverageTrueRange(Bars, AtrPeriod, MovingAverageType.Simple);
        }

        protected override void OnBar()
        {
            // Reset daily trade counter
            if (Server.Time.Date != _lastTradeDay)
            {
                _dailyTradeCount = 0;
                _lastTradeDay = Server.Time.Date;
            }

            if (_dailyTradeCount >= MaxDailyTrades) return;

            // Only trade during London/NY overlap (roughly 08:00-16:00 UTC)
            if (Server.Time.Hour < 8 || Server.Time.Hour > 16) return;

            var fast = _fastEma.Result.LastValue;
            var slow = _slowEma.Result.LastValue;
            var rsi = _rsi.Result.LastValue;
            var atr = _atr.Result.LastValue;

            if (Positions.Count > 0) return; // One position at a time for scalping

            // Long
            if (fast > slow && rsi < RsiOverbought)
            {
                double volume = CalculateVolume(atr);
                ExecuteMarketOrder(TradeType.Buy, SymbolName, volume, "XAU Scalp", 
                    atr * AtrSlMultiplier, atr * AtrTpMultiplier);
                _dailyTradeCount++;
            }
            // Short
            else if (fast < slow && rsi > RsiOversold)
            {
                double volume = CalculateVolume(atr);
                ExecuteMarketOrder(TradeType.Sell, SymbolName, volume, "XAU Scalp", 
                    atr * AtrSlMultiplier, atr * AtrTpMultiplier);
                _dailyTradeCount++;
            }
        }

        private double CalculateVolume(double atr)
        {
            double riskAmount = Account.Balance * (RiskPercent / 100);
            double stopLossDistance = atr * AtrSlMultiplier;
            double volume = riskAmount / (stopLossDistance * Symbol.PipValue);
            return Symbol.NormalizeVolumeInUnits(volume);
        }
    }
}