using System;
using cAlgo.API;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class GoldfinchCrypto : Robot
    {
        [Parameter("Stake (lots)", DefaultValue = 0.01, MinValue = 0.01, Step = 0.01)]
        public double StakeLots { get; set; }

        [Parameter("Stop loss (pips)", DefaultValue = 250, MinValue = 1)]
        public double StopLossPips { get; set; }

        [Parameter("Take profit (pips)", DefaultValue = 400, MinValue = 1)]
        public double TakeProfitPips { get; set; }

        private const string BotLabel = "GOLDFINCH_CRYPTO";
        private readonly string[] _symbols = { "BTCUSD", "ETHUSD" };
        private double _startingEquity;

        protected override void OnStart()
        {
            if (Account.IsLive)
            {
                Print("SAFETY STOP: Goldfinch is demo-only. This account is live; no trades will be placed.");
                Stop();
                return;
            }

            _startingEquity = Account.Equity;
            Timer.Start(5);
            Print("Goldfinch Crypto started in demo mode. Scanning BTCUSD and ETHUSD every 5 seconds.");
        }

        protected override void OnTimer()
        {
            if (Account.IsLive)
            {
                Print("SAFETY STOP: account is no longer demo.");
                Stop();
                return;
            }

            // One open Goldfinch position at a time, across both markets.
            if (Positions.FindAll(BotLabel).Length > 0)
                return;

            string bestSymbol = null;
            TradeType bestDirection = TradeType.Buy;
            double bestScore = 0;

            foreach (var symbolName in _symbols)
            {
                var symbol = Symbols.GetSymbol(symbolName);
                if (symbol == null)
                {
                    Print("Symbol unavailable on this account: {0}", symbolName);
                    continue;
                }

                var bars = MarketData.GetBars(TimeFrame.Minute5, symbolName);
                if (bars == null || bars.Count < 60)
                    continue;

                var fast = Ema(bars, 20);
                var slow = Ema(bars, 50);
                var rsi = Rsi(bars, 14);
                if (double.IsNaN(fast) || double.IsNaN(slow) || double.IsNaN(rsi))
                    continue;

                // Require trend alignment and momentum confirmation.
                double score = 0;
                TradeType direction;

                if (fast > slow && rsi >= 52 && rsi <= 68)
                {
                    direction = TradeType.Buy;
                    score = Math.Min(100, 60 + (rsi - 52) * 2.5 + Math.Min(15, (fast / slow - 1) * 10000));
                }
                else if (fast < slow && rsi >= 32 && rsi <= 48)
                {
                    direction = TradeType.Sell;
                    score = Math.Min(100, 60 + (48 - rsi) * 2.5 + Math.Min(15, (slow / fast - 1) * 10000));
                }
                else
                {
                    continue;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestSymbol = symbolName;
                    bestDirection = direction;
                }
            }

            // Weak setups are deliberately ignored.
            if (bestSymbol == null || bestScore < 70)
            {
                Print("WAIT — no sufficiently strong BTCUSD/ETHUSD setup.");
                return;
            }

            var selected = Symbols.GetSymbol(bestSymbol);
            var volume = selected.NormalizeVolumeInUnits(selected.QuantityToVolumeInUnits(StakeLots), RoundingMode.Down);

            if (volume < selected.VolumeInUnitsMin)
            {
                Print("WAIT — stake is below the minimum volume for {0}.", bestSymbol);
                return;
            }

            var result = ExecuteMarketOrder(bestDirection, bestSymbol, volume, BotLabel, StopLossPips, TakeProfitPips);

            if (result.IsSuccessful)
                Print("Goldfinch demo {0} {1}; score={2:F1}; volume={3}.", bestDirection, bestSymbol, bestScore, volume);
            else
                Print("Order rejected for {0}: {1}", bestSymbol, result.Error);
        }

        private double Ema(Bars bars, int period)
        {
            if (bars.Count < period + 2)
                return double.NaN;

            double alpha = 2.0 / (period + 1);
            double value = bars.ClosePrices[bars.Count - period - 1];

            for (int i = bars.Count - period; i < bars.Count; i++)
                value = bars.ClosePrices[i] * alpha + value * (1 - alpha);

            return value;
        }

        private double Rsi(Bars bars, int period)
        {
            if (bars.Count < period + 2)
                return double.NaN;

            double gains = 0;
            double losses = 0;

            for (int i = bars.Count - period; i < bars.Count; i++)
            {
                double change = bars.ClosePrices[i] - bars.ClosePrices[i - 1];
                if (change > 0) gains += change;
                else losses -= change;
            }

            if (losses == 0)
                return 100;

            double rs = (gains / period) / (losses / period);
            return 100 - 100 / (1 + rs);
        }

        protected override void OnStop()
        {
            Timer.Stop();
            Print("Goldfinch Crypto stopped. Existing positions are not force-closed.");
        }
    }
}