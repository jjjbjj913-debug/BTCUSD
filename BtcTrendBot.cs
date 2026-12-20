using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    /// <summary>
    /// BTCUSD trend-following bot. Attach to ONE chart: BTCUSD, H1 (H4 also reasonable).
    /// Entry : price breaks the highest high (buy) / lowest low (sell) of the last N bars
    ///         AND the last closed DAILY candle is on the same side of the daily EMA (higher-timeframe trend filter).
    /// Exit  : ATR initial stop, then a trailing stop that follows the best price since entry. No fixed take profit,
    ///         so winners can run (trend following wins a few big trades, loses many small ones).
    /// Risk  : % equity per trade, leverage cap, one position, daily loss limit, pause after losing streak,
    ///         spread filter and a volatility filter.
    /// </summary>
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class BtcTrendBot : Robot
    {
        [Parameter("Breakout lookback (bars)", Group = "Strategy", DefaultValue = 48, MinValue = 5)]
        public int BreakoutBars { get; set; }

        [Parameter("Daily trend EMA period", Group = "Strategy", DefaultValue = 50, MinValue = 5)]
        public int DailyEmaPeriod { get; set; }

        [Parameter("ATR period", Group = "Strategy", DefaultValue = 14, MinValue = 2)]
        public int AtrPeriod { get; set; }

        [Parameter("Initial stop (x ATR)", Group = "Strategy", DefaultValue = 2.5, MinValue = 0.5, Step = 0.1)]
        public double SlAtr { get; set; }

        [Parameter("Trailing stop (x ATR)", Group = "Strategy", DefaultValue = 3.0, MinValue = 0.5, Step = 0.1)]
        public double TrailAtr { get; set; }

        [Parameter("Allow shorts", Group = "Strategy", DefaultValue = true)]
        public bool AllowShorts { get; set; }

        [Parameter("Max spread (% of ATR)", Group = "Filters", DefaultValue = 10, MinValue = 1)]
        public double MaxSpreadPctAtr { get; set; }

        [Parameter("Min ATR (% of price)", Group = "Filters", DefaultValue = 0.15, MinValue = 0, Step = 0.05)]
        public double MinAtrPct { get; set; }

        [Parameter("Max ATR (% of price)", Group = "Filters", DefaultValue = 3.0, MinValue = 0.1, Step = 0.1)]
        public double MaxAtrPct { get; set; }

        [Parameter("Risk per trade (% equity)", Group = "Risk", DefaultValue = 0.5, MinValue = 0.01, MaxValue = 3, Step = 0.05)]
        public double RiskPercent { get; set; }

        [Parameter("Max leverage (position value / equity)", Group = "Risk", DefaultValue = 3, MinValue = 0.5, Step = 0.5)]
        public double MaxLeverage { get; set; }

        [Parameter("Max daily loss (% equity)", Group = "Risk", DefaultValue = 3, MinValue = 0.1)]
        public double MaxDailyLossPercent { get; set; }

        [Parameter("Pause after consecutive losses", Group = "Risk", DefaultValue = 4, MinValue = 1)]
        public int MaxConsecutiveLosses { get; set; }

        [Parameter("Pause length (bars)", Group = "Risk", DefaultValue = 24, MinValue = 1)]
        public int PauseBars { get; set; }

        [Parameter("Bot label", Group = "General", DefaultValue = "BtcTrendBot")]
        public string BotLabel { get; set; }

        private AverageTrueRange _atr;
        private Bars _daily;
        private ExponentialMovingAverage _dailyEma;
        private double _dayStartEquity;
        private DateTime _day;
        private int _consecLosses;
        private int _pauseLeft;

        protected override void OnStart()
        {
            _atr = Indicators.AverageTrueRange(Bars, AtrPeriod, MovingAverageType.Simple);
            _daily = MarketData.GetBars(TimeFrame.Daily, SymbolName);
            _dailyEma = Indicators.ExponentialMovingAverage(_daily.ClosePrices, DailyEmaPeriod);
            _day = Server.Time.Date;
            _dayStartEquity = Account.Equity;
            Positions.Closed += OnPositionClosed;
        }

        private void OnPositionClosed(PositionClosedEventArgs args)
        {
            var p = args.Position;
            if (p.Label != BotLabel || p.SymbolName != SymbolName) return;

            if (p.NetProfit < 0)
            {
                _consecLosses++;
                if (_consecLosses >= MaxConsecutiveLosses)
                {
                    _pauseLeft = PauseBars;
                    _consecLosses = 0;
                    Print("{0} losses in a row, pausing {1} bars.", MaxConsecutiveLosses, PauseBars);
                }
            }
            else
            {
                _consecLosses = 0;
            }
        }

        protected override void OnBar()
        {
            if (Server.Time.Date != _day)
            {
                _day = Server.Time.Date;
                _dayStartEquity = Account.Equity;
            }

            int last = Bars.Count - 2; // last closed bar
            if (last < Math.Max(BreakoutBars, AtrPeriod) + 2) return;
            if (_daily.Count < DailyEmaPeriod + 3) return;

            double atr = _atr.Result[last];
            if (double.IsNaN(atr) || atr <= 0) return;

            ManageTrailing(atr, last);

            if (_pauseLeft > 0) { _pauseLeft--; return; }
            if (Account.Equity <= _dayStartEquity * (1 - MaxDailyLossPercent / 100.0)) return;
            if (Positions.FindAll(BotLabel, SymbolName).Length > 0) return;

            double close = Bars.ClosePrices[last];

            // Volatility regime filter
            double atrPct = atr / close * 100.0;
            if (atrPct < MinAtrPct || atrPct > MaxAtrPct) return;

            // Spread filter
            if (Symbol.Ask - Symbol.Bid > atr * MaxSpreadPctAtr / 100.0) return;

            // Higher-timeframe trend: last closed daily candle vs daily EMA
            int d = _daily.Count - 2;
            double dailyClose = _daily.ClosePrices[d];
            double dailyEma = _dailyEma.Result[d];
            if (double.IsNaN(dailyEma)) return;

            double hh = double.MinValue, ll = double.MaxValue;
            for (int i = last - BreakoutBars; i < last; i++)
            {
                hh = Math.Max(hh, Bars.HighPrices[i]);
                ll = Math.Min(ll, Bars.LowPrices[i]);
            }

            if (close > hh && dailyClose > dailyEma)
                Open(TradeType.Buy, atr);
            else if (AllowShorts && close < ll && dailyClose < dailyEma)
                Open(TradeType.Sell, atr);
        }

        private void Open(TradeType side, double atr)
        {
            double entry = side == TradeType.Buy ? Symbol.Ask : Symbol.Bid;
            double slDist = atr * SlAtr;

            double riskMoney = Account.Equity * RiskPercent / 100.0;
            double volume = riskMoney / ((slDist / Symbol.TickSize) * Symbol.TickValue);

            // Leverage cap: position value (volume x price) must not exceed equity x MaxLeverage
            double maxVolume = Account.Equity * MaxLeverage / entry;
            if (volume > maxVolume) volume = maxVolume;

            volume = Symbol.NormalizeVolumeInUnits(volume, RoundingMode.Down);
            if (volume < Symbol.VolumeInUnitsMin)
            {
                Print("Risk/leverage budget too small for the minimum volume; skipped.");
                return;
            }
            if (volume > Symbol.VolumeInUnitsMax) volume = Symbol.VolumeInUnitsMax;

            var res = ExecuteMarketOrder(side, SymbolName, volume, BotLabel);
            if (!res.IsSuccessful) { Print("Order failed: {0}", res.Error); return; }

            double sl = side == TradeType.Buy ? entry - slDist : entry + slDist;
            var m = res.Position.ModifyStopLossPrice(sl);
            if (!m.IsSuccessful)
            {
                Print("Could not set stop loss, closing position for safety.");
                ClosePosition(res.Position);
            }
        }

        // Chandelier-style trailing stop: follows the best price since entry, never moves backwards
        private void ManageTrailing(double atr, int last)
        {
            foreach (var p in Positions.FindAll(BotLabel, SymbolName))
            {
                double best = p.TradeType == TradeType.Buy ? double.MinValue : double.MaxValue;
                for (int i = last; i >= 0 && Bars.OpenTimes[i] >= p.EntryTime.AddSeconds(-1); i--)
                {
                    if (p.TradeType == TradeType.Buy) best = Math.Max(best, Bars.HighPrices[i]);
                    else best = Math.Min(best, Bars.LowPrices[i]);
                }
                if (best == double.MinValue || best == double.MaxValue) continue;

                if (p.TradeType == TradeType.Buy)
                {
                    double newSl = best - atr * TrailAtr;
                    if (p.StopLoss == null || newSl > p.StopLoss.Value)
                        if (newSl < Symbol.Bid) p.ModifyStopLossPrice(newSl);
                }
                else
                {
                    double newSl = best + atr * TrailAtr;
                    if (p.StopLoss == null || newSl < p.StopLoss.Value)
                        if (newSl > Symbol.Ask) p.ModifyStopLossPrice(newSl);
                }
            }
        }
    }
}
