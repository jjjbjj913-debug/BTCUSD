using System;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    /// <summary>
    /// Opening Range Breakout (ORB) for US indices (US30 / US500 / NAS100 / etc). Attach to ONE chart, M5.
    /// 1. Marks the high/low of the first N minutes after the US cash open (9:30 New York time, DST handled automatically).
    /// 2. After the range is formed, a 5-minute candle closing beyond the range triggers a trade in that direction.
    /// 3. Stop loss = opposite side of the range. Take profit = reward:risk multiple. Everything closes before the US close.
    /// 4. One trade per day, optional daily-trend filter, range-size and spread filters, risk-% sizing, leverage cap, daily loss limit.
    /// Your broker's server time can be anything; the bot works in UTC and converts to New York time itself.
    /// </summary>
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class UsIndexOrbBot : Robot
    {
        [Parameter("Opening range length (minutes)", Group = "Strategy", DefaultValue = 30, MinValue = 5, Step = 5)]
        public int RangeMinutes { get; set; }

        [Parameter("Last entry time (New York, hour)", Group = "Strategy", DefaultValue = 11, MinValue = 10, MaxValue = 15)]
        public int LastEntryHourNy { get; set; }

        [Parameter("Reward : risk", Group = "Strategy", DefaultValue = 1.5, MinValue = 0.5, Step = 0.1)]
        public double RewardRisk { get; set; }

        [Parameter("Use daily trend filter", Group = "Strategy", DefaultValue = true)]
        public bool UseTrendFilter { get; set; }

        [Parameter("Daily trend EMA period", Group = "Strategy", DefaultValue = 50, MinValue = 5)]
        public int DailyEmaPeriod { get; set; }

        [Parameter("Close all at (New York, hour)", Group = "Strategy", DefaultValue = 15, MinValue = 11, MaxValue = 15)]
        public int CloseHourNy { get; set; }

        [Parameter("Close all at (New York, minute)", Group = "Strategy", DefaultValue = 45, MinValue = 0, MaxValue = 59)]
        public int CloseMinuteNy { get; set; }

        [Parameter("Min range (% of price)", Group = "Filters", DefaultValue = 0.10, MinValue = 0, Step = 0.05)]
        public double MinRangePct { get; set; }

        [Parameter("Max range (% of price)", Group = "Filters", DefaultValue = 1.5, MinValue = 0.1, Step = 0.1)]
        public double MaxRangePct { get; set; }

        [Parameter("Max spread (% of range)", Group = "Filters", DefaultValue = 5, MinValue = 0.5, Step = 0.5)]
        public double MaxSpreadPctRange { get; set; }

        [Parameter("Risk per trade (% equity)", Group = "Risk", DefaultValue = 0.5, MinValue = 0.01, MaxValue = 3, Step = 0.05)]
        public double RiskPercent { get; set; }

        [Parameter("Max leverage (position value / equity)", Group = "Risk", DefaultValue = 10, MinValue = 0.5, Step = 0.5)]
        public double MaxLeverage { get; set; }

        [Parameter("Max daily loss (% equity)", Group = "Risk", DefaultValue = 2, MinValue = 0.1)]
        public double MaxDailyLossPercent { get; set; }

        [Parameter("Fallback NY offset from UTC (hours)", Group = "General", DefaultValue = -5, MinValue = -6, MaxValue = -4)]
        public int FallbackNyOffset { get; set; }

        [Parameter("Bot label", Group = "General", DefaultValue = "UsIndexOrbBot")]
        public string BotLabel { get; set; }

        private TimeZoneInfo _ny;
        private Bars _daily;
        private ExponentialMovingAverage _dailyEma;

        private DateTime _sessionDate = DateTime.MinValue;
        private double _rangeHigh, _rangeLow;
        private bool _rangeSeen, _tradedToday;
        private double _dayStartEquity;
        private DateTime _equityDay;

        protected override void OnStart()
        {
            _ny = null;
            foreach (var id in new[] { "America/New_York", "Eastern Standard Time" })
            {
                try { _ny = TimeZoneInfo.FindSystemTimeZoneById(id); break; }
                catch { }
            }
            if (_ny == null) Print("Could not load New York time zone, using fixed offset {0}h (no automatic daylight saving).", FallbackNyOffset);

            _daily = MarketData.GetBars(TimeFrame.Daily, SymbolName);
            _dailyEma = Indicators.ExponentialMovingAverage(_daily.ClosePrices, DailyEmaPeriod);
            _equityDay = Server.Time.Date;
            _dayStartEquity = Account.Equity;
        }

        private DateTime ToNy(DateTime utc)
        {
            if (_ny != null) return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _ny);
            return utc.AddHours(FallbackNyOffset);
        }

        protected override void OnBar()
        {
            if (Server.Time.Date != _equityDay)
            {
                _equityDay = Server.Time.Date;
                _dayStartEquity = Account.Equity;
            }

            int last = Bars.Count - 2; // last closed bar
            if (last < 5) return;

            DateTime barNy = ToNy(Bars.OpenTimes[last]);
            DateTime nowNy = ToNy(Server.Time);

            // New New-York trading day: reset
            if (barNy.Date != _sessionDate)
            {
                _sessionDate = barNy.Date;
                _rangeHigh = double.MinValue;
                _rangeLow = double.MaxValue;
                _rangeSeen = false;
                _tradedToday = false;
            }

            // Flat before the US close
            var closeTime = nowNy.Date.AddHours(CloseHourNy).AddMinutes(CloseMinuteNy);
            if (nowNy >= closeTime)
            {
                foreach (var p in Positions.FindAll(BotLabel, SymbolName)) ClosePosition(p);
                return;
            }

            var open = barNy.Date.AddHours(9).AddMinutes(30);
            var rangeEnd = open.AddMinutes(RangeMinutes);
            var lastEntry = barNy.Date.AddHours(LastEntryHourNy);

            // Build the opening range from bars opening inside [open, rangeEnd)
            if (barNy >= open && barNy < rangeEnd)
            {
                _rangeHigh = Math.Max(_rangeHigh, Bars.HighPrices[last]);
                _rangeLow = Math.Min(_rangeLow, Bars.LowPrices[last]);
                _rangeSeen = true;
                return;
            }

            // Breakout window
            if (!_rangeSeen || _tradedToday) return;
            if (barNy < rangeEnd || barNy >= lastEntry) return;
            if (Positions.FindAll(BotLabel, SymbolName).Length > 0) return;
            if (Account.Equity <= _dayStartEquity * (1 - MaxDailyLossPercent / 100.0)) return;

            double close = Bars.ClosePrices[last];
            double range = _rangeHigh - _rangeLow;
            double rangePct = range / close * 100.0;
            if (rangePct < MinRangePct || rangePct > MaxRangePct) return;
            if (Symbol.Ask - Symbol.Bid > range * MaxSpreadPctRange / 100.0) return;

            bool longOk = true, shortOk = true;
            if (UseTrendFilter && _daily.Count > DailyEmaPeriod + 3)
            {
                int d = _daily.Count - 2;
                double e = _dailyEma.Result[d];
                if (!double.IsNaN(e))
                {
                    longOk = _daily.ClosePrices[d] > e;
                    shortOk = _daily.ClosePrices[d] < e;
                }
            }

            if (close > _rangeHigh && longOk) Open(TradeType.Buy, range);
            else if (close < _rangeLow && shortOk) Open(TradeType.Sell, range);
        }

        private void Open(TradeType side, double range)
        {
            double entry = side == TradeType.Buy ? Symbol.Ask : Symbol.Bid;
            double slPrice = side == TradeType.Buy ? _rangeLow : _rangeHigh;
            double slDist = Math.Abs(entry - slPrice);
            if (slDist <= Symbol.TickSize * 2) return;
            double tpDist = slDist * RewardRisk;

            double riskMoney = Account.Equity * RiskPercent / 100.0;
            double volume = riskMoney / ((slDist / Symbol.TickSize) * Symbol.TickValue);

            double maxVolume = Account.Equity * MaxLeverage / entry;
            if (volume > maxVolume) volume = maxVolume;

            volume = Symbol.NormalizeVolumeInUnits(volume, RoundingMode.Down);
            if (volume < Symbol.VolumeInUnitsMin)
            {
                Print("Risk/leverage budget too small for the minimum volume; skipped.");
                _tradedToday = true;
                return;
            }
            if (volume > Symbol.VolumeInUnitsMax) volume = Symbol.VolumeInUnitsMax;

            _tradedToday = true;
            var res = ExecuteMarketOrder(side, SymbolName, volume, BotLabel);
            if (!res.IsSuccessful) { Print("Order failed: {0}", res.Error); return; }

            double tp = side == TradeType.Buy ? entry + tpDist : entry - tpDist;
            var m1 = res.Position.ModifyStopLossPrice(slPrice);
            var m2 = res.Position.ModifyTakeProfitPrice(tp);
            if (!m1.IsSuccessful || !m2.IsSuccessful)
            {
                Print("Could not set SL/TP, closing position for safety.");
                ClosePosition(res.Position);
            }
        }
    }
}
