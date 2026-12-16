using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using VanillaTradingExpanded;
using Verse;

namespace VTEHub
{
    public sealed class StockCandle : IExposable
    {
        public float Open, High, Low, Close;

        public StockCandle() { }
        public StockCandle(float price) { Open = High = Low = Close = price; }

        public void Sample(float price)
        {
            High = Math.Max(High, price);
            Low = Math.Min(Low, price);
            Close = price;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Open, "open");
            Scribe_Values.Look(ref High, "high");
            Scribe_Values.Look(ref Low, "low");
            Scribe_Values.Look(ref Close, "close");
        }
    }

    public sealed class StockBook : IExposable
    {
        public const int Levels = 5;
        public int CompanyId;
        public int LegacyCount;
        public int Session = int.MinValue;
        public int QuoteSlot = -1;
        public int MidCents, SpreadCents, StepCents;
        public float LastPrice;
        public bool CompleteSession;
        public StockCandle Pending;
        public List<StockCandle> History = new List<StockCandle>();
        private List<int> bids = new List<int>();
        private List<int> asks = new List<int>();

        public int Quantity(bool buyOrder, int level)
        {
            List<int> side = buyOrder ? asks : bids;
            return level >= 0 && level < side.Count ? side[level] : 0;
        }

        public int PriceCents(bool buyOrder, int level)
        {
            int offset = SpreadCents + level * StepCents;
            return MidCents + (buyOrder ? offset : -offset);
        }

        public void Refresh(int session, int slot, int mid)
        {
            MidCents = mid;
            SpreadCents = Math.Max(1, (int)Math.Round(mid * 0.0025d));
            StepCents = Math.Max(1, (int)Math.Round(mid * 0.0015d));
            QuoteSlot = slot;
            bids.Clear(); asks.Clear();
            for (int i = 0; i < Levels; i++)
            {
                bids.Add(PriceCents(false, i) > 0 ? Rand.RangeSeeded(10, 25, Gen.HashCombineInt(CompanyId, session * 127 + slot * 13 + i)) + i * 6 : 0);
                asks.Add(Rand.RangeSeeded(10, 25, Gen.HashCombineInt(CompanyId, session * 127 + slot * 13 + i + 5)) + i * 6);
            }
        }

        public void Observe(float price)
        {
            LastPrice = price;
            if (Pending == null) Pending = new StockCandle(price);
            else Pending.Sample(price);
        }

        public bool Quote(bool buy, int quantity, out int silver, out double average)
        {
            silver = 0; average = 0d;
            if (quantity <= 0 || quantity > 999 || Pending == null) return false;
            int remaining = quantity;
            long cents = 0;
            for (int i = 0; i < Levels && remaining > 0; i++)
            {
                int filled = Math.Min(remaining, Quantity(buy, i));
                if (filled <= 0) continue;
                int price = PriceCents(buy, i);
                if (price <= 0) return false;
                cents += (long)filled * price;
                remaining -= filled;
            }
            if (remaining != 0) return false;
            long whole = buy ? (cents + 99) / 100 : cents / 100;
            if (whole > int.MaxValue) return false;
            silver = (int)whole;
            average = cents / (100d * quantity);
            return silver > 0;
        }

        public void Fill(bool buy, int quantity)
        {
            List<int> levels = buy ? asks : bids;
            for (int i = 0; i < levels.Count && quantity > 0; i++)
            {
                int filled = Math.Min(quantity, levels[i]);
                levels[i] -= filled;
                quantity -= filled;
                if (filled > 0) Observe(PriceCents(buy, i) / 100f);
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref CompanyId, "companyId");
            Scribe_Values.Look(ref LegacyCount, "legacyCount");
            Scribe_Values.Look(ref Session, "session", int.MinValue);
            Scribe_Values.Look(ref QuoteSlot, "quoteSlot", -1);
            Scribe_Values.Look(ref MidCents, "midCents");
            Scribe_Values.Look(ref SpreadCents, "spreadCents");
            Scribe_Values.Look(ref StepCents, "stepCents");
            Scribe_Values.Look(ref LastPrice, "lastPrice");
            Scribe_Values.Look(ref CompleteSession, "completeSession");
            Scribe_Deep.Look(ref Pending, "pending");
            Scribe_Collections.Look(ref History, "history", LookMode.Deep);
            Scribe_Collections.Look(ref bids, "bids", LookMode.Value);
            Scribe_Collections.Look(ref asks, "asks", LookMode.Value);
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            if (History == null) History = new List<StockCandle>();
            History.RemoveAll(c => c == null);
            if (bids == null) bids = new List<int>();
            if (asks == null) asks = new List<int>();
        }
    }

    public sealed class StockMarketSession : GameComponent
    {
        public const int OpenTick = 20000;
        public const int CloseTick = 47500;
        private const int QuoteInterval = 1250;
        private bool hasLongitude;
        private float longitude;
        private int lastClosedSession = int.MinValue;
        private List<StockBook> books = new List<StockBook>();
        private readonly Dictionary<int, StockBook> byCompany = new Dictionary<int, StockBook>();

        public StockMarketSession() { }
        public StockMarketSession(Game game) { }
        public static StockMarketSession CurrentMarket
        {
            get { return Current.Game == null ? null : Current.Game.GetComponent<StockMarketSession>(); }
        }
        public int LocalTick
        {
            get { return hasLongitude ? GenDate.DayTick(Find.TickManager.TicksAbs, longitude) : -1; }
        }
        public bool IsOpen { get { return IsTradingTime(LocalTick); } }
        public static bool IsTradingTime(int tick) { return tick >= OpenTick && tick < CloseTick; }

        // 相同主基地经度在同一存档内锁定，切换地图不会改变市场时段。
        private int SessionAt(int localTick)
        {
            return (int)Math.Floor((Find.TickManager.TicksGame - (double)localTick + CloseTick) / GenDate.TicksPerDay);
        }

        public StockBook BookFor(Company company)
        {
            StockBook book;
            return company != null && byCompany.TryGetValue(company.loadID, out book) ? book : null;
        }

        public static float DisplayPrice(Company company)
        {
            StockMarketSession market = CurrentMarket;
            StockBook book = market == null ? null : market.BookFor(company);
            return book != null && book.LastPrice > 0f ? book.LastPrice : company.currentValue;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref hasLongitude, "hasLongitude");
            Scribe_Values.Look(ref longitude, "longitude");
            Scribe_Values.Look(ref lastClosedSession, "lastClosedSession", int.MinValue);
            Scribe_Collections.Look(ref books, "books", LookMode.Deep);
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            if (books == null) books = new List<StockBook>();
            byCompany.Clear();
            foreach (StockBook book in books)
                if (book != null) byCompany[book.CompanyId] = book;
        }

        public void UpdateSession(List<Company> companies)
        {
            if (!hasLongitude)
            {
                Map home = Find.AnyPlayerHomeMap;
                if (home == null) return;
                longitude = Find.WorldGrid.LongLatOf(home.Tile).x;
                hasLongitude = true;
            }

            int local = LocalTick;
            int session = SessionAt(local);
            if (local >= CloseTick && session > lastClosedSession)
                CloseSession(companies, session);
            if (!IsTradingTime(local) || session <= lastClosedSession) return;

            int slot = (local - OpenTick) / QuoteInterval;
            foreach (Company company in companies)
            {
                if (company == null || !TradeExecutor.PositiveFinite(company.currentValue)) continue;
                StockBook book = BookFor(company);
                if (book == null)
                {
                    book = new StockBook { CompanyId = company.loadID, LegacyCount = company.recorder == null || company.recorder.records == null ? 0 : company.recorder.records.Count };
                    books.Add(book);
                    byCompany.Add(book.CompanyId, book);
                }
                if (book.Session != session)
                {
                    book.Session = session;
                    book.QuoteSlot = -1;
                    book.Pending = null;
                    // 只把从开盘时点开始采样的交易日写为完整日 K。
                    book.CompleteSession = local - OpenTick < 250;
                }
                if (book.QuoteSlot >= slot) continue;
                int seed = Gen.HashCombineInt(company.loadID, session * 127 + slot);
                double offset = slot == 0 ? 0d : (Rand.ValueSeeded(seed) * 2d - 1d) * 0.012d;
                int mid = (int)Math.Max(1d, Math.Min(1000000000d, Math.Round(company.currentValue * 100d * (1d + offset))));
                book.Refresh(session, slot, mid);
                book.Observe(mid / 100f);
            }
        }

        private void CloseSession(List<Company> companies, int session)
        {
            lastClosedSession = session;
            AIInvestorComponent investors = Current.Game.GetComponent<AIInvestorComponent>();
            StockDynamicsComponent dynamics = StockDynamicsComponent.Instance;
            bool settleInvestors = investors != null && dynamics != null && VTEHubMod.StockModelEnabled;
            WorldResourceLedger ledger = WorldResourceLedger.Instance;
            List<News> todayNews = settleInvestors ? InvestorNewsFeatures.TodayNews() : null;
            List<InvestorQuote> quotes = new List<InvestorQuote>();
            foreach (Company company in companies)
            {
                StockBook book = BookFor(company);
                if (book == null || book.Session != session || book.Pending == null) continue;
                StockCandle candle = book.Pending;
                float previous = book.History.Count == 0 ? candle.Open : book.History[book.History.Count - 1].Close;
                if (book.CompleteSession)
                {
                    book.History.Add(candle);
                    if (settleInvestors)
                    {
                        StockState state = dynamics.GetState(company);
                        if (state != null && TradeExecutor.PositiveFinite(state.anchor))
                        {
                            IndustrialPlant plant = ledger == null ? null : ledger.PlantFor(company.loadID);
                            double baseline = plant == null ? double.NaN : plant.SupplyCapacity * 5d;
                            InvestorNewsSnapshot news = InvestorNewsFeatures.Compute(company, state, plant, todayNews);
                            quotes.Add(new InvestorQuote(company.GetUniqueLoadID(), candle.Close, state.anchor,
                                candle.Close / (double)previous - 1d, Math.Sqrt(Math.Max(0f, state.variance)),
                                plant == null || plant.Suspended ? 0 : plant.Available, state.quarterProfit,
                                plant == null || plant.Suspended ? double.NaN : plant.DaysOfStock,
                                plant == null ? double.NaN : ledger.Utilization(plant),
                                ReturnOver(book.History, 3), ReturnOver(book.History, 7),
                                state.lastReportProfitChange, baseline,
                                news.CompanyTone, news.SectorTone, news.MacroTone,
                                news.GoodsTone, news.GoodsPricePressure));
                        }
                    }
                }
                book.Pending = null;
            }
            if (quotes.Count > 0)
                investors.SettleDay(session, quotes, VTEHubMod.InvestorCsvEnabled ? GenFilePaths.SaveDataFolderPath : null);
        }

        private static double ReturnOver(List<StockCandle> history, int days)
        {
            if (history == null || days <= 0 || history.Count <= days) return double.NaN;
            float past = history[history.Count - 1 - days].Close;
            float current = history[history.Count - 1].Close;
            return past > 0f ? current / (double)past - 1d : double.NaN;
        }

        public bool TryTrade(Company company, Bank bank, bool buy, int quantity, out int silver)
        {
            silver = 0;
            int local = LocalTick;
            if (!IsTradingTime(local) || bank == null) return false;
            StockBook book = BookFor(company);
            double average;
            if (book == null || book.Session != SessionAt(local) || !book.Quote(buy, quantity, out silver, out average)) return false;
            List<Share> shares = company.sharesHeldByPlayer;
            if (buy)
            {
                if (bank.DepositAmount < silver) return false;
                bank.DepositAmount -= silver;
                if (shares == null) company.sharesHeldByPlayer = shares = new List<Share>();
                for (int i = 0; i < quantity; i++) shares.Add(new Share { valueBought = (float)average });
            }
            else
            {
                if (shares == null || shares.Count < quantity || (long)bank.DepositAmount + silver > int.MaxValue) return false;
                company.sharesHeldByPlayer = shares.InRandomOrder().Skip(quantity).ToList();
                bank.DepositAmount += silver;
            }
            book.Fill(buy, quantity);
            return true;
        }
    }

    [HarmonyPatch(typeof(JobDriver_OpenStockMarket), "DoAction")]
    public static class NativeStockEntryPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(JobDriver_OpenStockMarket __instance, Pawn actor)
        {
            Window_TradingHub.OpenStocks(__instance.TradingTerminal, actor);
            return false;
        }
    }

    // 拦截仍持有旧交易窗口的调用，合约资金结算沿用原来的路径。
    [HarmonyPatch(typeof(TransactionProcess), "PerformTransaction")]
    public static class LegacyStockSettlementPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(TransactionProcess __instance)
        {
            if (__instance.companySharesToBuyOrSell == null || !__instance.companySharesToBuyOrSell.Any(p => p.Value != 0)) return true;
            Messages.Message("VTEHub.Book.UseStockPage".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }
    }
}
