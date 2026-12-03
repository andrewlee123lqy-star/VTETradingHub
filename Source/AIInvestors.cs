using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using VanillaTradingExpanded;
using Verse;

namespace VTEHub
{
    public enum InvestorSide { Hold, Buy, Sell }

    public struct TradeAction
    {
        public readonly InvestorSide Side;
        public readonly int Shares;

        public TradeAction(InvestorSide side, int shares)
        {
            Side = side;
            Shares = shares;
        }
    }

    // 策略只接收值和只读快照，不接触 VTE 的公司、持仓或银行对象。
    public sealed class InvestorQuote
    {
        public readonly string StockId;
        public readonly double Price;
        public readonly double Valuation;
        public readonly double DailyReturn;
        public readonly double Volatility;
        public readonly double Inventory;
        public readonly double QuarterProfit;

        public InvestorQuote(string stockId, double price, double valuation, double dailyReturn,
            double volatility, double inventory, double quarterProfit)
        {
            StockId = stockId;
            Price = price;
            Valuation = valuation;
            DailyReturn = dailyReturn;
            Volatility = volatility;
            Inventory = inventory;
            QuarterProfit = quarterProfit;
        }
    }

    public sealed class MarketObservation
    {
        public readonly InvestorQuote Quote;
        public readonly double Cash;
        public readonly double Equity;
        public readonly int Shares;
        public readonly double AverageCost;
        public double PositionWeight { get { return Equity > 0d ? Shares * Quote.Price / Equity : 0d; } }

        public MarketObservation(InvestorQuote quote, double cash, double equity, int shares, double averageCost)
        {
            Quote = quote;
            Cash = cash;
            Equity = equity;
            Shares = shares;
            AverageCost = averageCost;
        }
    }

    public interface IInvestorStrategy
    {
        TradeAction Decide(MarketObservation observation);
    }

    public sealed class RuleBasedStrategy : IInvestorStrategy
    {
        private readonly double threshold;

        public RuleBasedStrategy(double threshold)
        {
            this.threshold = threshold;
        }

        public TradeAction Decide(MarketObservation observation)
        {
            InvestorQuote quote = observation.Quote;
            if (quote.Price > quote.Valuation * (1d + threshold) && observation.Shares > 0)
                return new TradeAction(InvestorSide.Sell, observation.Shares);
            if (quote.Price < quote.Valuation * (1d - threshold))
            {
                // 请求补到目标仓位，实际现金由卖出完成后的执行器核算。
                int shares = TradeExecutor.BuyCapacity(observation.Equity, observation.Equity, quote.Price, observation.Shares);
                if (shares > 0) return new TradeAction(InvestorSide.Buy, shares);
            }
            return default(TradeAction);
        }
    }

    public sealed class InvestorPosition : IExposable
    {
        public string StockId;
        public int Shares;
        public double AverageCost;
        public double LastPrice;

        public void ExposeData()
        {
            Scribe_Values.Look(ref StockId, "stockId");
            Scribe_Values.Look(ref Shares, "shares");
            Scribe_Values.Look(ref AverageCost, "averageCost");
            Scribe_Values.Look(ref LastPrice, "lastPrice");
        }
    }

    public sealed class InvestorFill : IExposable
    {
        public int Day;
        public string StockId;
        public InvestorSide Side;
        public int Shares;
        public double Price;
        public double Amount;

        public void ExposeData()
        {
            Scribe_Values.Look(ref Day, "day");
            Scribe_Values.Look(ref StockId, "stockId");
            Scribe_Values.Look(ref Side, "side");
            Scribe_Values.Look(ref Shares, "shares");
            Scribe_Values.Look(ref Price, "price");
            Scribe_Values.Look(ref Amount, "amount");
        }
    }

    public sealed class AIInvestorAccount : IExposable
    {
        public const double StartingCash = 20000d;
        private const int FillHistoryLimit = 30;
        public string InvestorId;
        public string Name;
        public string StrategyId;
        public double Threshold;
        public double Cash = StartingCash;
        public double PeakEquity = StartingCash;
        public double MaxDrawdown;
        private List<InvestorPosition> positions = new List<InvestorPosition>();
        private List<InvestorFill> recentFills = new List<InvestorFill>();

        public double Equity
        {
            get
            {
                double equity = Cash;
                foreach (InvestorPosition position in positions) equity += position.LastPrice * position.Shares;
                return equity;
            }
        }

        public InvestorPosition FindPosition(string stockId)
        {
            return positions.Find(p => p.StockId == stockId);
        }

        internal void AddPosition(InvestorPosition position) { positions.Add(position); }
        internal void RemovePosition(InvestorPosition position) { positions.Remove(position); }

        internal void RecordFill(InvestorFill fill)
        {
            recentFills.Add(fill);
            if (recentFills.Count > FillHistoryLimit) recentFills.RemoveAt(0);
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref InvestorId, "investorId");
            Scribe_Values.Look(ref Name, "name");
            Scribe_Values.Look(ref StrategyId, "strategyId");
            Scribe_Values.Look(ref Threshold, "threshold");
            Scribe_Values.Look(ref Cash, "cash", StartingCash);
            Scribe_Values.Look(ref PeakEquity, "peakEquity", StartingCash);
            Scribe_Values.Look(ref MaxDrawdown, "maxDrawdown");
            Scribe_Collections.Look(ref positions, "positions", LookMode.Deep);
            Scribe_Collections.Look(ref recentFills, "recentFills", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (positions == null) positions = new List<InvestorPosition>();
                positions.RemoveAll(p => p == null || string.IsNullOrEmpty(p.StockId) || p.Shares <= 0);
                if (recentFills == null) recentFills = new List<InvestorFill>();
            }
        }
    }

    public static class TradeExecutor
    {
        private const double MaxStockWeight = 0.40d;
        private const double MinCashWeight = 0.10d;

        public static int BuyCapacity(double cash, double equity, double price, int held)
        {
            if (!PositiveFinite(price) || !PositiveFinite(equity)) return 0;
            double budget = Math.Min(cash - equity * MinCashWeight, equity * MaxStockWeight - held * price);
            if (!(budget >= price)) return 0;
            int shares = (int)Math.Min(int.MaxValue - held, Math.Floor(budget / price));
            // 在浮点边界用实际成交后的余额和仓位再次核对。
            if (shares > 0 && (cash - shares * price < equity * MinCashWeight
                || (held + shares) * price > equity * MaxStockWeight)) shares--;
            return shares;
        }

        internal static bool PositiveFinite(double number)
        {
            return number > 0d && !double.IsInfinity(number);
        }

        public static InvestorFill Execute(AIInvestorAccount account, InvestorQuote quote, TradeAction action, int day)
        {
            if (action.Shares <= 0 || !PositiveFinite(quote.Price)) return null;
            InvestorPosition position = account.FindPosition(quote.StockId);
            int held = position == null ? 0 : position.Shares;
            double equity = account.Equity + (position == null ? 0d : (quote.Price - position.LastPrice) * held);
            int shares;
            double amount;
            switch (action.Side)
            {
                case InvestorSide.Buy:
                    shares = Math.Min(action.Shares, BuyCapacity(account.Cash, equity, quote.Price, held));
                    if (shares <= 0) return null;
                    amount = shares * quote.Price;
                    if (position == null)
                    {
                        position = new InvestorPosition { StockId = quote.StockId };
                        account.AddPosition(position);
                    }
                    position.AverageCost = (position.AverageCost * held + amount) / (held + shares);
                    position.Shares += shares;
                    position.LastPrice = quote.Price;
                    account.Cash -= amount;
                    break;
                case InvestorSide.Sell:
                    if (action.Shares > held) return null;
                    shares = action.Shares;
                    amount = shares * quote.Price;
                    position.Shares -= shares;
                    if (position.Shares == 0) account.RemovePosition(position);
                    else position.LastPrice = quote.Price;
                    account.Cash += amount;
                    break;
                default:
                    return null;
            }
            InvestorFill fill = new InvestorFill
            {
                Day = day, StockId = quote.StockId, Side = action.Side, Shares = shares, Price = quote.Price, Amount = amount
            };
            account.RecordFill(fill);
            return fill;
        }
    }

    public sealed class AIInvestorComponent : GameComponent
    {
        private const string RuleStrategyId = "rule-value";
        private int lastSettledDay = -1;
        private List<AIInvestorAccount> accounts = new List<AIInvestorAccount>();
        private string csvPath;

        public AIInvestorComponent() { }
        public AIInvestorComponent(Game game) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref lastSettledDay, "lastSettledDay", -1);
            Scribe_Collections.Look(ref accounts, "accounts", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && accounts == null) accounts = new List<AIInvestorAccount>();
        }

        public void SettleAfterMarket(int day, List<Company> companies, StockDynamicsComponent dynamics)
        {
            if (day <= 0 || day <= lastSettledDay) return;
            List<InvestorQuote> quotes = new List<InvestorQuote>();
            foreach (Company company in companies)
            {
                if (company == null || !TradeExecutor.PositiveFinite(company.currentValue)) continue;
                StockState state = dynamics.GetState(company);
                if (state == null || state.lastDay != day || !TradeExecutor.PositiveFinite(state.anchor)) continue;
                quotes.Add(new InvestorQuote(company.GetUniqueLoadID(), company.currentValue, state.anchor,
                    Math.Exp(state.lastReturn) - 1d, Math.Sqrt(Math.Max(0f, state.variance)), state.inventory, state.quarterProfit));
            }
            SettleDay(day, quotes, VTEHubMod.InvestorCsvEnabled ? GenFilePaths.SaveDataFolderPath : null);
        }

        public void SettleDay(int day, List<InvestorQuote> quotes, string saveDataFolder)
        {
            if (day <= lastSettledDay || quotes.Count == 0) return;
            if (accounts.Count == 0)
            {
                accounts.Add(CreateAccount("value-10", 0.10d));
                accounts.Add(CreateAccount("value-15", 0.15d));
                accounts.Add(CreateAccount("value-20", 0.20d));
            }

            StringBuilder csv = string.IsNullOrEmpty(saveDataFolder) ? null : new StringBuilder();
            List<InvestorQuote> ordered = quotes.OrderBy(q => q.Price / q.Valuation)
                .ThenBy(q => q.StockId, StringComparer.Ordinal).ToList();
            foreach (AIInvestorAccount account in accounts)
            {
                if (account == null || account.StrategyId != RuleStrategyId) continue;
                SettleAccount(day, account, ordered, new RuleBasedStrategy(account.Threshold), csv);
            }
            lastSettledDay = day;
            // 报表失败不影响账本，也不触发交易重试。
            if (csv != null && csv.Length > 0) WriteCsv(csv, saveDataFolder);
        }

        private static AIInvestorAccount CreateAccount(string investorId, double threshold)
        {
            return new AIInvestorAccount { InvestorId = investorId, Name = investorId, StrategyId = RuleStrategyId, Threshold = threshold };
        }

        private sealed class Decision
        {
            public MarketObservation Before;
            public TradeAction Action;
            public InvestorFill Fill;
        }

        private static void SettleAccount(int day, AIInvestorAccount account, List<InvestorQuote> quotes,
            IInvestorStrategy strategy, StringBuilder csv)
        {
            foreach (InvestorQuote quote in quotes)
            {
                InvestorPosition position = account.FindPosition(quote.StockId);
                if (position != null) position.LastPrice = quote.Price;
            }

            double openingEquity = account.Equity;
            List<Decision> decisions = new List<Decision>(quotes.Count);
            foreach (InvestorQuote quote in quotes)
            {
                InvestorPosition position = account.FindPosition(quote.StockId);
                MarketObservation observation = new MarketObservation(quote, account.Cash, openingEquity,
                    position == null ? 0 : position.Shares, position == null ? 0d : position.AverageCost);
                decisions.Add(new Decision { Before = observation, Action = strategy.Decide(observation) });
            }

            // 卖出后再按折价顺序买入，执行器按每笔成交后的最新账户重验风控。
            foreach (Decision decision in decisions)
            {
                if (decision.Action.Side == InvestorSide.Sell)
                    decision.Fill = TradeExecutor.Execute(account, decision.Before.Quote, decision.Action, day);
            }
            foreach (Decision decision in decisions)
            {
                if (decision.Action.Side == InvestorSide.Buy)
                    decision.Fill = TradeExecutor.Execute(account, decision.Before.Quote, decision.Action, day);
            }

            double equity = account.Equity;
            account.PeakEquity = Math.Max(account.PeakEquity, equity);
            account.MaxDrawdown = Math.Max(account.MaxDrawdown, 1d - equity / account.PeakEquity);
            if (csv == null) return;
            foreach (Decision decision in decisions)
            {
                MarketObservation before = decision.Before;
                InvestorQuote quote = before.Quote;
                InvestorPosition position = account.FindPosition(quote.StockId);
                InvestorFill fill = decision.Fill;
                csv.AppendFormat(CultureInfo.InvariantCulture,
                    "{0},{1},{2},{3},{4:R},{5:R},{6:R},{7:R},{8:R},{9:R},{10:R},{11:R},{12},{13:R},{14},{15},{16},{17:R},{18:R},{19},{20:R},{21:R},{22:R},{23:R},{24:R}\n",
                    day, account.InvestorId, account.StrategyId, quote.StockId, quote.Price, quote.Valuation,
                    quote.DailyReturn, quote.Volatility, quote.Inventory, quote.QuarterProfit,
                    before.Cash, before.Equity, before.Shares, before.PositionWeight, decision.Action.Side,
                    decision.Action.Shares, fill == null ? 0 : fill.Shares, fill == null ? 0d : fill.Amount,
                    account.Cash, position == null ? 0 : position.Shares, position == null ? 0d : position.AverageCost,
                    equity, equity / AIInvestorAccount.StartingCash - 1d, account.MaxDrawdown, account.Threshold);
            }
        }

        private void WriteCsv(StringBuilder csv, string saveDataFolder)
        {
            try
            {
                if (csvPath == null)
                {
                    string dir = Path.Combine(saveDataFolder, "VTETradingHub", "InvestorLogs");
                    Directory.CreateDirectory(dir);
                    // 每次载入产生独立日志，避免回档后两条时间线混在同一个文件。
                    string path = Path.Combine(dir, "investors-" + Guid.NewGuid().ToString("N") + ".csv");
                    File.WriteAllText(path, "day,investor_id,strategy_id,stock_id,price,valuation,daily_return,volatility,inventory,quarter_profit,cash_before,equity_before,shares_before,weight_before,action,requested_shares,filled_shares,filled_value,cash,shares,average_cost,equity,return,max_drawdown,threshold\n", Encoding.UTF8);
                    csvPath = path;
                }
                File.AppendAllText(csvPath, csv.ToString(), Encoding.UTF8);
            }
            catch (IOException ex)
            {
                Log.WarningOnce("VTEHub investor CSV write failed: " + ex.Message, 137092443);
            }
            catch (UnauthorizedAccessException ex)
            {
                Log.WarningOnce("VTEHub investor CSV write failed: " + ex.Message, 137092443);
            }
        }
    }
}
