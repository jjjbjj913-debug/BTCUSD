using System;
using System.Collections.Generic;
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

        [Parameter("Break-even trigger (pips)", DefaultValue = 250, MinValue = 1)]
        public double BreakEvenTriggerPips { get; set; }

        [Parameter("Break-even extra (pips)", DefaultValue = 2, MinValue = 0)]
        public double BreakEvenExtraPips { get; set; }

        [Parameter("Swing confirmation bars", DefaultValue = 3, MinValue = 2, MaxValue = 8)]
        public int SwingBars { get; set; }

        [Parameter("Structure lookback bars", DefaultValue = 120, MinValue = 40, MaxValue = 500)]
        public int StructureLookback { get; set; }

        [Parameter("Fib zone start", DefaultValue = 0.50, MinValue = 0.382, MaxValue = 0.618, Step = 0.001)]
        public double FibStart { get; set; }

        [Parameter("Fib zone end", DefaultValue = 0.618, MinValue = 0.50, MaxValue = 0.786, Step = 0.001)]
        public double FibEnd { get; set; }

        private const string BotLabel = "GOLDFINCH_CRYPTO";
        private readonly string[] _symbols = { "BTCUSD", "ETHUSD" };
        private readonly Dictionary<string, DateTime> _lastProcessedBar = new Dictionary<string, DateTime>();

        private struct SwingPoint
        {
            public int Index;
            public double Price;

            public SwingPoint(int index, double price)
            {
                Index = index;
                Price = price;
            }
        }

        protected override void OnStart()
        {
            if (Account.IsLive)
            {
                Print("SAFETY STOP: Goldfinch is demo-only. This account is live; no trades will be placed.");
                Stop();
                return;
            }

            if (FibStart >= FibEnd)
            {
                Print("Invalid Fibonacci zone: Fib zone start must be below Fib zone end.");
                Stop();
                return;
            }

            Timer.Start(5);
            Print("Goldfinch Sniper started in DEMO. Scanning BTCUSD and ETHUSD on M5.");
            Print("Entry rules: confirmed HH/HL or LH/LL, then Fibonacci retracement and candle confirmation.");
        }

        protected override void OnTimer()
        {
            if (Account.IsLive)
            {
                Print("SAFETY STOP: account is no longer demo.");
                Stop();
                return;
            }

            // Manage open trades before scanning for another entry.
            ManageBreakEven();

            // Keep one Goldfinch position open at a time across both markets.
            if (Positions.FindAll(BotLabel).Length > 0)
                return;

            string bestSymbol = null;
            TradeType bestDirection = TradeType.Buy;
            double bestScore = 0;
            double bestStopLoss = StopLossPips;
            double bestTakeProfit = TakeProfitPips;

            foreach (var symbolName in _symbols)
            {
                var symbol = Symbols.GetSymbol(symbolName);
                if (symbol == null)
                {
                    Print("Symbol unavailable on this account: {0}", symbolName);
                    continue;
                }

                var bars = MarketData.GetBars(TimeFrame.Minute5, symbolName);
                if (bars == null || bars.Count < StructureLookback / 2)
                    continue;

                int closed = bars.Count - 2;
                DateTime closedBarTime = bars.OpenTimes[closed];
                DateTime previousProcessed;
                if (_lastProcessedBar.TryGetValue(symbolName, out previousProcessed) &&
                    previousProcessed == closedBarTime)
                    continue;

                // Mark this candle as processed before evaluating it. A rejected order will
                // not be resubmitted every five seconds on the same candle.
                _lastProcessedBar[symbolName] = closedBarTime;

                TradeType direction;
                double score;
                string setup;
                if (!TryGetSniperSignal(bars, closed, out direction, out score, out setup))
                {
                    Print("{0} WAIT — no confirmed structure + Fibonacci entry.", symbolName);
                    continue;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestSymbol = symbolName;
                    bestDirection = direction;
                }

                Print("{0} {1} sniper setup confirmed | {2} | score={3:F1}",
                    symbolName, direction, setup, score);
            }

            if (bestSymbol == null)
                return;

            var selected = Symbols.GetSymbol(bestSymbol);
            double rawVolume = selected.QuantityToVolumeInUnits(StakeLots);
            double volume = selected.NormalizeVolumeInUnits(rawVolume, RoundingMode.Down);

            if (volume < selected.VolumeInUnitsMin)
            {
                Print("ORDER SKIPPED: {0} requested volume {1} is below broker minimum {2}.",
                    bestSymbol, volume, selected.VolumeInUnitsMin);
                return;
            }

            if (volume > selected.VolumeInUnitsMax)
                volume = selected.VolumeInUnitsMax;

            double actualLots = selected.VolumeInUnitsToQuantity(volume);
            Print("SNIPER ENTRY: {0} {1}; requested={2:F2} lots; normalized={3} units ({4:F4} lots); min={5} max={6}; SL={7} pips; TP={8} pips.",
                bestDirection, bestSymbol, StakeLots, volume, actualLots,
                selected.VolumeInUnitsMin, selected.VolumeInUnitsMax, StopLossPips, TakeProfitPips);

            // First submit the market order without attached protection. Some broker
            // symbol configurations reject an otherwise valid market order when SL/TP
            // are attached to the initial request. Protection is applied immediately
            // after fill; if that fails, close the position rather than leave it naked.
            var result = ExecuteMarketOrder(bestDirection, bestSymbol, volume, BotLabel);

            if (result.IsSuccessful && result.Position != null)
            {
                var position = result.Position;
                double slPrice = bestDirection == TradeType.Buy
                    ? position.EntryPrice - StopLossPips * selected.PipSize
                    : position.EntryPrice + StopLossPips * selected.PipSize;
                double tpPrice = bestDirection == TradeType.Buy
                    ? position.EntryPrice + TakeProfitPips * selected.PipSize
                    : position.EntryPrice - TakeProfitPips * selected.PipSize;

                var protection = ModifyPosition(position, slPrice, tpPrice, ProtectionType.Absolute);
                if (protection.IsSuccessful)
                {
                    Print("ORDER ACCEPTED + PROTECTED: {0} {1}; position ID={2}; volume={3} units ({4:F4} lots); SL={5}; TP={6}.",
                        bestDirection, bestSymbol, position.Id, position.VolumeInUnits, actualLots,
                        slPrice, tpPrice);
                }
                else
                {
                    Print("PROTECTION FAILED: {0} {1}; error={2}. Closing position immediately to avoid an unprotected trade.",
                        bestDirection, bestSymbol, protection.Error);
                    var closeResult = ClosePosition(position);
                    if (closeResult.IsSuccessful)
                        Print("SAFETY CLOSE SUCCESS: position {0} closed.", position.Id);
                    else
                        Print("CRITICAL: SAFETY CLOSE FAILED for position {0}; broker error={1}. MANUAL ACTION REQUIRED.",
                            position.Id, closeResult.Error);
                }
            }
            else
            {
                Print("MARKET ORDER REJECTED: {0} {1}; units={2}; broker error={3}. No same-candle retry.",
                    bestDirection, bestSymbol, volume, result.Error);
            }
        }


        private void ManageBreakEven()
        {
            foreach (var position in Positions.FindAll(BotLabel))
            {
                var symbol = Symbols.GetSymbol(position.SymbolName);
                if (symbol == null)
                    continue;

                if (position.Pips < BreakEvenTriggerPips)
                    continue;

                double offset = BreakEvenExtraPips * symbol.PipSize;
                double breakEvenStop = position.TradeType == TradeType.Buy
                    ? position.EntryPrice + offset
                    : position.EntryPrice - offset;

                // Never loosen an existing stop. Move it only in the profitable direction.
                bool improvesStop = !position.StopLoss.HasValue ||
                    (position.TradeType == TradeType.Buy
                        ? breakEvenStop > position.StopLoss.Value
                        : breakEvenStop < position.StopLoss.Value);

                if (!improvesStop)
                    continue;

                var modify = ModifyPosition(position, breakEvenStop,
                    position.TakeProfit, ProtectionType.Absolute);

                if (modify.IsSuccessful)
                    Print("BREAK-EVEN PROTECTION SET: {0} {1}; profit={2:F1} pips; SL moved to {3}; TP retained at {4}.",
                        position.TradeType, position.SymbolName, position.Pips,
                        breakEvenStop, position.TakeProfit.HasValue ? position.TakeProfit.Value.ToString() : "none");
                else
                    Print("BREAK-EVEN UPDATE FAILED: {0} {1}; error={2}. Existing SL/TP left unchanged.",
                        position.TradeType, position.SymbolName, modify.Error);
            }
        }

        private bool TryGetSniperSignal(Bars bars, int closed, out TradeType direction,
            out double score, out string setup)
        {
            direction = TradeType.Buy;
            score = 0;
            setup = string.Empty;

            var highs = FindLastTwoPivots(bars, closed, true);
            var lows = FindLastTwoPivots(bars, closed, false);
            if (highs.Count < 2 || lows.Count < 2)
                return false;

            SwingPoint latestHigh = highs[0];
            SwingPoint previousHigh = highs[1];
            SwingPoint latestLow = lows[0];
            SwingPoint previousLow = lows[1];

            double candleOpen = bars.OpenPrices[closed];
            double candleHigh = bars.HighPrices[closed];
            double candleLow = bars.LowPrices[closed];
            double candleClose = bars.ClosePrices[closed];
            double previousClose = bars.ClosePrices[closed - 1];

            // Bullish structure: two rising swing highs (HH) and two rising swing lows (HL).
            // The latest HL must precede the latest HH, defining the impulse leg.
            bool bullishStructure =
                latestHigh.Price > previousHigh.Price &&
                latestLow.Price > previousLow.Price &&
                latestLow.Index < latestHigh.Index;

            if (bullishStructure)
            {
                double impulse = latestHigh.Price - latestLow.Price;
                if (impulse > 0)
                {
                    double fibShallow = latestHigh.Price - impulse * FibStart;
                    double fibDeep = latestHigh.Price - impulse * FibEnd;
                    double zoneLow = Math.Min(fibShallow, fibDeep);
                    double zoneHigh = Math.Max(fibShallow, fibDeep);

                    bool touchedZone = candleLow <= zoneHigh && candleHigh >= zoneLow;
                    bool heldAboveInvalidation = candleClose >= zoneLow;
                    bool bullishConfirmation = candleClose > candleOpen && candleClose > previousClose;

                    if (touchedZone && heldAboveInvalidation && bullishConfirmation)
                    {
                        direction = TradeType.Buy;
                        score = FibScore(candleClose, zoneLow, zoneHigh);
                        setup = string.Format("HH/HL bullish structure; Fib {0:F3}-{1:F3}",
                            FibStart, FibEnd);
                        return true;
                    }
                }
            }

            // Bearish mirror: two falling swing highs (LH) and two falling swing lows (LL).
            // The latest LH must precede the latest LL, defining the downward impulse leg.
            bool bearishStructure =
                latestHigh.Price < previousHigh.Price &&
                latestLow.Price < previousLow.Price &&
                latestHigh.Index < latestLow.Index;

            if (bearishStructure)
            {
                double impulse = latestHigh.Price - latestLow.Price;
                if (impulse > 0)
                {
                    double fibShallow = latestLow.Price + impulse * FibStart;
                    double fibDeep = latestLow.Price + impulse * FibEnd;
                    double zoneLow = Math.Min(fibShallow, fibDeep);
                    double zoneHigh = Math.Max(fibShallow, fibDeep);

                    bool touchedZone = candleHigh >= zoneLow && candleLow <= zoneHigh;
                    bool heldBelowInvalidation = candleClose <= zoneHigh;
                    bool bearishConfirmation = candleClose < candleOpen && candleClose < previousClose;

                    if (touchedZone && heldBelowInvalidation && bearishConfirmation)
                    {
                        direction = TradeType.Sell;
                        score = FibScore(candleClose, zoneLow, zoneHigh);
                        setup = string.Format("LH/LL bearish structure; Fib {0:F3}-{1:F3}",
                            FibStart, FibEnd);
                        return true;
                    }
                }
            }

            return false;
        }

        // Returns [latest, previous] confirmed pivot points.
        private List<SwingPoint> FindLastTwoPivots(Bars bars, int closed, bool isHigh)
        {
            var result = new List<SwingPoint>(2);
            int right = SwingBars;
            int left = SwingBars;
            int earliest = Math.Max(left, closed - StructureLookback);
            int latestCandidate = closed - right;

            for (int i = latestCandidate; i >= earliest; i--)
            {
                double candidate = isHigh ? bars.HighPrices[i] : bars.LowPrices[i];
                bool pivot = true;

                for (int j = i - left; j <= i + right; j++)
                {
                    if (j == i)
                        continue;

                    double other = isHigh ? bars.HighPrices[j] : bars.LowPrices[j];
                    if (isHigh ? candidate <= other : candidate >= other)
                    {
                        pivot = false;
                        break;
                    }
                }

                if (pivot)
                {
                    result.Add(new SwingPoint(i, candidate));
                    if (result.Count == 2)
                        break;
                }
            }

            return result;
        }

        private double FibScore(double close, double zoneLow, double zoneHigh)
        {
            double midpoint = (zoneLow + zoneHigh) / 2.0;
            double halfWidth = Math.Max((zoneHigh - zoneLow) / 2.0, 0.00000001);
            double distance = Math.Abs(close - midpoint) / halfWidth;
            return 85.0 + Math.Max(0, 10.0 * (1.0 - Math.Min(1.0, distance)));
        }

        protected override void OnStop()
        {
            Timer.Stop();
            Print("Goldfinch Sniper stopped. Existing positions are not force-closed.");
        }
    }
}