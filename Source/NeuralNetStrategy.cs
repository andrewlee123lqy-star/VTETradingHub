using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace VTEHub
{
    // Assembles the 16-dim v3 feature vector in the exact order exported in
    // feature_config_v3.json / model_export.json.  Formulas and scales mirror
    // trading_env.FeaturePipeline; missing/non-finite inputs become 0.
    public static class InvestorFeatureBuilder
    {
        public const int FeatureCount = 16;

        private static double Finite(double value)
        {
            return double.IsNaN(value) || double.IsInfinity(value) ? 0d : value;
        }

        private static double Clip(double value, double low, double high)
        {
            value = Finite(value);
            return value < low ? low : (value > high ? high : value);
        }

        public static double[] Build(MarketObservation observation)
        {
            InvestorQuote quote = observation.Quote;
            double[] f = new double[FeatureCount];
            double price = quote.Price;
            double valuation = quote.Valuation;
            f[0] = price > 0d && valuation >= 1e-9 ? Clip(price / valuation - 1d, -1d, 2d) : 0d;
            f[1] = Clip(quote.DailyReturn, -1d, 2d);
            f[2] = Clip(quote.Return3d, -1d, 2d);
            f[3] = Clip(quote.Return7d, -1d, 2d);
            f[4] = quote.Volatility >= 0d ? Clip(quote.Volatility / 0.3d, 0d, 1d) : 0d;
            f[5] = Clip(quote.ReportedProfitChange, -3d, 3d);
            f[6] = quote.InventoryBaseline >= 1e-9
                ? Clip(quote.Inventory / quote.InventoryBaseline - 1d, -1d, 3d) : 0d;
            double equity = observation.Equity;
            f[7] = equity > 0d ? Clip(observation.Cash / equity, 0d, 1d) : 0d;
            f[8] = equity > 0d ? Clip(observation.PositionWeight, 0d, 1d) : 0d;
            f[9] = quote.InventoryDays >= 0d ? Clip(quote.InventoryDays / 15d, 0d, 1d) : 0d;
            f[10] = quote.CapacityUtilization >= 0d ? Clip(quote.CapacityUtilization, 0d, 1d) : 0d;
            f[11] = Clip(quote.CompanyNewsTone / 0.05d, -3d, 3d);
            f[12] = Clip(quote.SectorNewsTone / 0.05d, -3d, 3d);
            f[13] = Clip(quote.MacroNewsTone / 0.05d, -3d, 3d);
            f[14] = Clip(quote.GoodsNewsTone / 0.05d, -3d, 3d);
            f[15] = Clip(quote.GoodsPricePressure / 0.2d, -1d, 3d);
            return f;
        }
    }

    // Portfolio-level neural strategy:
    //   1. PrepareDay scores all quotes with the exported MLP and selects up to
    //      TopK names with score >= ScoreThreshold; each gets TargetWeight.
    //   2. Decide converts target weight vs current weight (with Deadzone) into
    //      Buy/Sell orders; TradeExecutor enforces 40% / 10% limits.
    //   3. Any model/feature/forward failure falls back to RuleBasedStrategy(15%)
    //      for that account/day, never throwing out of settlement.
    public sealed class NeuralNetStrategy : IInvestorStrategy
    {
        private const double FallbackRuleThreshold = 0.15d;
        private readonly NeuralModelInfo info;
        private readonly NeuralModel model;
        private readonly RuleBasedStrategy fallback;
        private readonly HashSet<string> selected = new HashSet<string>(StringComparer.Ordinal);
        private bool failed;

        public NeuralNetStrategy(NeuralModelInfo info)
        {
            this.info = info;
            model = info == null ? null : info.Model;
            fallback = new RuleBasedStrategy(FallbackRuleThreshold);
        }

        public string ModelId { get { return info == null ? null : info.ModelId; } }
        public bool IsFallback { get { return failed || model == null; } }
        public NeuralModelInfo Info { get { return info; } }

        public void PrepareDay(int day, List<MarketObservation> observations)
        {
            selected.Clear();
            failed = false;
            if (model == null || observations == null || observations.Count == 0)
            {
                failed = true;
                WarnOnce("missing/invalid model");
                return;
            }
            try
            {
                List<KeyValuePair<MarketObservation, double>> scored = new List<KeyValuePair<MarketObservation, double>>(observations.Count);
                foreach (MarketObservation observation in observations)
                {
                    double score = NeuralNetForwardEngine.Forward(model, InvestorFeatureBuilder.Build(observation));
                    if (double.IsNaN(score) || double.IsInfinity(score)) throw new ArithmeticException("non-finite model output");
                    scored.Add(new KeyValuePair<MarketObservation, double>(observation, score));
                }
                NeuralPortfolioSettings portfolio = model.Portfolio;
                List<KeyValuePair<MarketObservation, double>> ordered = scored
                    .OrderByDescending(pair => pair.Value)
                    .ThenBy(pair => pair.Key.Quote.StockId, StringComparer.Ordinal)
                    .Take(portfolio.TopK)
                    .ToList();
                foreach (KeyValuePair<MarketObservation, double> pair in ordered)
                {
                    if (pair.Value < portfolio.ScoreThreshold) continue;
                    selected.Add(pair.Key.Quote.StockId);
                }
            }
            catch (Exception ex)
            {
                failed = true;
                selected.Clear();
                WarnOnce(ex.Message);
            }
        }

        public TradeAction Decide(MarketObservation observation)
        {
            if (observation == null) return default(TradeAction);
            if (failed || model == null) return fallback.Decide(observation);
            try
            {
                InvestorQuote quote = observation.Quote;
                double targetWeight = selected.Contains(quote.StockId) ? model.Portfolio.TargetWeight : 0d;
                double currentWeight = observation.PositionWeight;
                double deadzone = model.Portfolio.Deadzone;
                if (Math.Abs(targetWeight - currentWeight) <= deadzone) return default(TradeAction);
                if (!(quote.Price > 0d) || !(observation.Equity > 0d)) return default(TradeAction);
                double targetValue = targetWeight * observation.Equity;
                long rawShares = (long)Math.Floor(targetValue / quote.Price);
                int targetShares = (int)Math.Min((long)int.MaxValue, Math.Max(0L, rawShares));
                if (targetWeight > currentWeight)
                {
                    int shares = targetShares - observation.Shares;
                    if (shares > 0) return new TradeAction(InvestorSide.Buy, shares);
                }
                else
                {
                    int shares = observation.Shares - targetShares;
                    if (shares > 0) return new TradeAction(InvestorSide.Sell, shares);
                }
                return default(TradeAction);
            }
            catch (Exception ex)
            {
                failed = true;
                WarnOnce(ex.Message);
                return fallback.Decide(observation);
            }
        }

        private void WarnOnce(string message)
        {
            string id = info == null ? "<null>" : (info.ModelId ?? info.Persona ?? "<unknown>");
            int hash = 190337700;
            unchecked
            {
                for (int i = 0; i < id.Length; i++) hash = hash * 31 + id[i];
            }
            Log.WarningOnce("[VTEHub] Neural strategy " + id + " fell back to RuleBasedStrategy: " + message, hash);
        }
    }
}
