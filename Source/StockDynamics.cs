using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using VanillaTradingExpanded;

namespace VTEHub
{
    // 行业板块：由轨道商类型粗略映射，只影响“商品价格指数”取哪一批货
    public enum StockSector
    {
        General,
        Materials,
        Food,
        Arms,
        Apparel,
        Medical,
        Luxury,
        Contraband
    }

    // 财报按公司和销售季度归档。仍在运输的订单可按原季度修订财报。
    public sealed class CompanyQuarterReport : IExposable
    {
        public int Quarter, InTransit, Unsold, Revision;
        public ThingDef Product;
        public double Revenue, Expense, WriteOff;
        public float Units;
        public double Profit { get { return Revenue - Expense; } }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Quarter, "quarter");
            Scribe_Defs.Look(ref Product, "product");
            Scribe_Values.Look(ref InTransit, "inTransit");
            Scribe_Values.Look(ref Unsold, "unsold");
            Scribe_Values.Look(ref Revision, "revision");
            Scribe_Values.Look(ref Revenue, "revenue");
            Scribe_Values.Look(ref Expense, "expense");
            Scribe_Values.Look(ref WriteOff, "writeOff");
            Scribe_Values.Look(ref Units, "units");
        }

        public string Line(string companyName)
        {
            string product = Product == null ? "VTEHub.NoQuarterProduct".Translate().ToString() : Product.LabelCap.ToString();
            string line = "VTEHub.FinancialReportLine".Translate(companyName, Quarter + 1, product, Units.ToString("F0"),
                Revenue.ToString("F2"), Expense.ToString("F2"), Profit.ToString("F2")).ToString();
            line += "\n" + "VTEHub.FinancialReportStock".Translate(Unsold, WriteOff.ToString("F2"), InTransit);
            if (Revision > 0) line += "\n" + "VTEHub.FinancialReportRevision".Translate(Revision);
            return line;
        }
    }

    // 每家公司一份的旁路状态。故意不改 VTE 的 Company 字段，避免动它的存档结构。
    public class StockState : IExposable
    {
        public int lastDay = -1;
        public int sector;
        public int limitState;          // 1=涨停 -1=跌停 0=正常

        public float anchor;            // 内在价值（每股）
        public float prevClose;         // 上一次记录时的收盘价
        public float variance;          // GARCH 方差
        public float lastReturn;        // 上一日对数收益

        public float shareCount;        // 虚拟股本，用来把“日利润”折算成每股
        public float initialCap;        // 初始市值，锚的基准
        public float capacity;          // 日产能（单位）
        public float inventory;         // 库存（单位）
        public float unitCost;          // 单位成本（白银）
        public float baseUnitPrice;     // VTE 行业商品基准价（白银/单位）
        public float fixedCost;         // 每日固定运营成本（工资/维护，白银）
        public float smoothedProfit;    // 平滑后的日利润（白银）

        // 季度财报：1 quadrum = 15 游戏日
        public int quarterId = -1;
        public float quarterRevenue;
        public float quarterCost;
        public float quarterProfit;
        public float quarterUnits;
        public int lastReportQuarter = -1;
        public float lastReportRevenue;
        public float lastReportCost;
        public float lastReportProfit;
        public float lastReportSurprise;
        // (current report profit - previous report profit) / abs(previous report profit);
        // NaN until a second report exists. This is the Stage-3/4 reported_profit_change feature.
        public float lastReportProfitChange = float.NaN;
        public bool mainProductAccounting;
        public List<CompanyQuarterReport> quarterlyReports = new List<CompanyQuarterReport>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref lastDay, "lastDay", -1);
            Scribe_Values.Look(ref sector, "sector", 0);
            Scribe_Values.Look(ref limitState, "limitState", 0);
            Scribe_Values.Look(ref anchor, "anchor", 1f);
            Scribe_Values.Look(ref prevClose, "prevClose", 1f);
            Scribe_Values.Look(ref variance, "variance", 0.0004f);
            Scribe_Values.Look(ref lastReturn, "lastReturn", 0f);
            Scribe_Values.Look(ref shareCount, "shareCount", 1000f);
            Scribe_Values.Look(ref initialCap, "initialCap", 1000f);
            Scribe_Values.Look(ref capacity, "capacity", 30f);
            Scribe_Values.Look(ref inventory, "inventory", 100f);
            Scribe_Values.Look(ref unitCost, "unitCost", 30f);
            Scribe_Values.Look(ref baseUnitPrice, "baseUnitPrice", 0f);
            Scribe_Values.Look(ref fixedCost, "fixedCost", 0f);
            Scribe_Values.Look(ref smoothedProfit, "smoothedProfit", 0f);
            Scribe_Values.Look(ref quarterId, "quarterId", -1);
            Scribe_Values.Look(ref quarterRevenue, "quarterRevenue", 0f);
            Scribe_Values.Look(ref quarterCost, "quarterCost", 0f);
            Scribe_Values.Look(ref quarterProfit, "quarterProfit", 0f);
            Scribe_Values.Look(ref quarterUnits, "quarterUnits", 0f);
            Scribe_Values.Look(ref lastReportQuarter, "lastReportQuarter", -1);
            Scribe_Values.Look(ref lastReportRevenue, "lastReportRevenue", 0f);
            Scribe_Values.Look(ref lastReportCost, "lastReportCost", 0f);
            Scribe_Values.Look(ref lastReportProfit, "lastReportProfit", 0f);
            Scribe_Values.Look(ref lastReportSurprise, "lastReportSurprise", 0f);
            Scribe_Values.Look(ref lastReportProfitChange, "lastReportProfitChange", float.NaN);
            Scribe_Values.Look(ref mainProductAccounting, "mainProductAccounting", false);
            Scribe_Collections.Look(ref quarterlyReports, "quarterlyReports", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (quarterlyReports == null) quarterlyReports = new List<CompanyQuarterReport>();
                // v1.1 老存档没有 baseUnitPrice，用成本反推一个可用值
                if (baseUnitPrice <= 0f) baseUnitPrice = unitCost > 0f ? unitCost / 0.65f : 50f;
                if (fixedCost <= 0f) fixedCost = Mathf.Max(0f, capacity * (baseUnitPrice - unitCost)) * 0.4f;
            }
        }
    }

    public class StockDynamicsComponent : GameComponent
    {
        public static StockDynamicsComponent Instance;

        private Dictionary<int, StockState> states = new Dictionary<int, StockState>();
        private List<int> stateKeys = new List<int>();
        private List<StockState> stateValues = new List<StockState>();

        public StockDynamicsComponent()
        {
            Instance = this;
        }

        // RimWorld 的 Game.FillComponents 对 mod 组件要求 (Game) 构造函数
        public StockDynamicsComponent(Game game)
        {
            Instance = this;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref states, "vteHubStockStates", LookMode.Value, LookMode.Deep, ref stateKeys, ref stateValues);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (states == null) states = new Dictionary<int, StockState>();
                Instance = this;
            }
        }

        public StockState GetState(Company company)
        {
            if (company == null) return null;
            StockState state;
            if (states.TryGetValue(company.loadID, out state) && state != null) return state;
            state = CreateState(company);
            states[company.loadID] = state;
            return state;
        }

        public void OnBeforeRecord(Company company)
        {
            // 只保证状态存在；真正的每日结算放在 TradingManagerTickPatch 里，
            // 这样能排在 VTE 当天的随机波动和新闻冲击之后，涨跌停和记录值才一致。
            if (company == null) return;
            GetState(company);
        }

        public void ApplyDaily(Company company, int day)
        {
            if (company == null) return;
            StockState state = GetState(company);
            if (state == null) return;
            Step(company, state, day);
            if (!VTEHubMod.StockModelEnabled) return;

            // VTE 在本 tick 早些时候已经记录过收盘价；用模型结算后的最终价覆盖当天记录
            if (company.recorder != null && company.recorder.records != null)
            {
                List<float> records = company.recorder.records;
                if (records.Count > 0) records[records.Count - 1] = company.currentValue;
                else records.Add(company.currentValue);
            }
        }

        // VTE 每天记录收盘价前调用：先算我们的模型，再让原方法把 currentValue 写进历史
        private void Step(Company company, StockState s, int day)
        {
            if (s.lastDay < 0)
            {
                s.lastDay = day;
                return;
            }
            if (day <= s.lastDay) return;
            WorldResourceLedger ledger = WorldResourceLedger.Instance;
            IndustrialPlant plant = ledger == null ? null : ledger.PlantFor(company.loadID);
            if (plant == null) return;
            // 日结只消费一次已结算的经营账。季度边界由账本先归档旧货，再切换商品。
            s.lastDay = day;
            s.inventory = plant.Suspended ? 0 : plant.Available;
            if (!s.mainProductAccounting || s.quarterId != plant.Quarter) ResetQuarter(s, plant.Quarter);
            float revenue = (float)plant.DailyRevenue;
            float cost = (float)plant.DailyExpense;
            s.quarterRevenue += revenue;
            s.quarterCost += cost;
            s.quarterProfit = s.quarterRevenue - s.quarterCost;
            s.quarterUnits += plant.DailySales;
            if (!VTEHubMod.StockModelEnabled) return;
            s.smoothedProfit = Mathf.Lerp(s.smoothedProfit, revenue - cost, 0.1f);

            // 利润相对“初始市值/30”的倍数，限制在 0.5~1.5，避免锚被短期利润拉爆
            float baselineProfit = Mathf.Max(1f, s.initialCap / 30f);
            float profitFactor = Mathf.Clamp(s.smoothedProfit / baselineProfit, 0.5f, 1.5f);
            float capacity = plant.SupplyCapacity;
            float inventoryFactor = Mathf.Clamp(1.05f - 0.1f * (s.inventory / Mathf.Max(1f, capacity * 5f)), 0.85f, 1.1f);
            float targetAnchor = s.initialCap * (0.7f + 0.3f * profitFactor) * inventoryFactor / Mathf.Max(1f, s.shareCount);
            targetAnchor = Mathf.Clamp(targetAnchor, 1f, 100000f);
            s.anchor = Mathf.Lerp(s.anchor, targetAnchor, 0.05f);

            // 价格层：向锚回复 + GARCH 波动 + 小概率跳跃
            float price = Mathf.Max(1f, company.currentValue);
            float deviation = Mathf.Log(s.anchor / price);
            float sigma = Mathf.Sqrt(Mathf.Max(0.000001f, s.variance)) * VTEHubMod.VolatilityScale;
            float logReturn = VTEHubMod.ReversionStrength * deviation + sigma * Rand.Gaussian(0f, 1f);
            if (Rand.Chance(0.01f))
            {
                logReturn += Rand.Range(0.05f, 0.10f) * (Rand.Bool ? 1f : -1f);
            }
            logReturn = Mathf.Clamp(logReturn, -0.5f, 0.5f);

            float limit = Mathf.Clamp(VTEHubMod.PriceLimit, 0.01f, 0.5f);
            float lower = Mathf.Max(1f, s.prevClose * (1f - limit));
            float upper = s.prevClose * (1f + limit);
            float newPrice = Mathf.Clamp(price * Mathf.Exp(logReturn), lower, upper);

            s.limitState = 0;
            if (newPrice >= upper - 0.0001f) s.limitState = 1;
            else if (newPrice <= lower + 0.0001f) s.limitState = -1;

            newPrice = Mathf.Clamp(newPrice, 1f, 10000000f);
            company.currentValue = newPrice;

            float dayReturn = Mathf.Log(newPrice / Mathf.Max(0.01f, s.prevClose));
            // GARCH(1,1)：alpha=0.08 beta=0.90，长期日波动约 1.8%
            float omega = 0.018f * 0.018f * (1f - 0.08f - 0.90f);
            s.variance = Mathf.Clamp(omega + 0.08f * dayReturn * dayReturn + 0.90f * s.variance, 0.000001f, 0.09f);
            s.lastReturn = dayReturn;
            s.prevClose = newPrice;
        }

        private static void ResetQuarter(StockState state, int quarter)
        {
            state.quarterId = quarter;
            state.quarterRevenue = state.quarterCost = state.quarterProfit = state.quarterUnits = 0f;
            state.mainProductAccounting = true;
        }

        internal CompanyQuarterReport CloseProductQuarter(Company company, IndustrialPlant plant, int unsold, double writeOff, int nextQuarter)
        {
            StockState state = GetState(company);
            if (!state.mainProductAccounting || state.quarterId != plant.Quarter) ResetQuarter(state, plant.Quarter);
            var report = new CompanyQuarterReport
            {
                Quarter = plant.Quarter,
                Product = plant.Product,
                InTransit = plant.InTransit,
                Unsold = unsold,
                WriteOff = writeOff,
                Revenue = state.quarterRevenue + plant.DailyRevenue,
                Expense = state.quarterCost + plant.DailyExpense,
                Units = state.quarterUnits + plant.DailySales
            };
            state.quarterlyReports.Add(report);
            float previousReport = state.lastReportQuarter >= 0 ? state.lastReportProfit : float.NaN;
            state.lastReportProfitChange = state.lastReportQuarter >= 0 && Mathf.Abs(previousReport) > 1e-8f
                ? (float)((report.Profit - previousReport) / Math.Abs(previousReport)) : float.NaN;
            UpdateLastReport(state, report);
            if (VTEHubMod.StockModelEnabled)
            {
                float factor = Mathf.Clamp(1f + 0.25f * state.lastReportSurprise, 0.85f, 1.15f);
                state.anchor = Mathf.Clamp(state.anchor * factor, 1f, 100000f);
            }
            ResetQuarter(state, nextQuarter);
            return report;
        }

        private static void UpdateLastReport(StockState state, CompanyQuarterReport report)
        {
            state.lastReportQuarter = report.Quarter;
            state.lastReportRevenue = (float)report.Revenue;
            state.lastReportCost = (float)report.Expense;
            state.lastReportProfit = (float)report.Profit;
            state.lastReportSurprise = state.lastReportProfit / Mathf.Max(1f, state.initialCap / 2f) - 1f;
        }

        internal CompanyQuarterReport ReportFor(int companyId, int quarter)
        {
            StockState state;
            return states.TryGetValue(companyId, out state) && state != null
                ? state.quarterlyReports.Find(report => report.Quarter == quarter) : null;
        }

        internal CompanyQuarterReport ReviseQuarter(MarketOrder order)
        {
            StockState state = states[order.PilotCompanyId];
            CompanyQuarterReport report = ReportFor(order.PilotCompanyId, order.ProductQuarter);
            report.InTransit -= order.PilotQuantity;
            report.Expense += order.PilotCost;
            if (!order.willBeLost)
            {
                report.Revenue += order.goodsSubtotal;
                report.Units += order.PilotQuantity;
            }
            report.Revision++;
            if (state.lastReportQuarter == report.Quarter) UpdateLastReport(state, report);
            return report;
        }

        private StockState CreateState(Company company)
        {
            StockState s = new StockState();
            s.sector = (int)SectorFor(company.traderKind);
            s.shareCount = 1000f;
            s.capacity = Rand.Range(15f, 60f);
            s.inventory = s.capacity * Rand.Range(2f, 8f);
            float basket = BasketPrice((StockSector)s.sector);
            s.baseUnitPrice = basket;
            s.unitCost = basket * Rand.Range(0.58f, 0.72f);
            float price = Mathf.Max(1f, company.currentValue);
            float grossMargin = s.capacity * Mathf.Max(0.01f, basket - s.unitCost);
            // 固定成本占毛利 30%~55%，需求低迷或商品价格下跌时就可能亏损
            s.fixedCost = grossMargin * Rand.Range(0.30f, 0.55f);
            float expectedProfit = Mathf.Max(1f, grossMargin - s.fixedCost);
            // 让“初始市值 ≈ 30 天预期利润”，这样锚一开始就贴近现价，不会所有公司一起暴跌
            s.shareCount = Mathf.Clamp(expectedProfit * 30f / price, 10f, 100000f);
            s.anchor = price;
            s.prevClose = price;
            s.initialCap = price * s.shareCount;
            s.smoothedProfit = expectedProfit;
            s.variance = 0.0004f;
            s.lastReturn = 0f;
            s.limitState = 0;
            int day = Find.TickManager != null ? Find.TickManager.TicksGame / GenDate.TicksPerDay : -1;
            s.lastDay = day;
            s.quarterId = day >= 0 ? day / 15 : -1;
            s.lastReportQuarter = -1;
            return s;
        }

        private static StockSector SectorFor(TraderKindDef kind)
        {
            string name = kind == null ? "" : kind.defName.ToLowerInvariant();
            if (name.Contains("sparrow") || name.Contains("exotic") || name.Contains("graf") || name.Contains("luxury") || name.Contains("empire"))
                return StockSector.Luxury;
            if (name.Contains("arms") || name.Contains("combat") || name.Contains("weapon") || name.Contains("military"))
                return StockSector.Arms;
            if (name.Contains("bark") || name.Contains("material") || name.Contains("bulk") || name.Contains("industrial") || name.Contains("general"))
                return StockSector.Materials;
            if (name.Contains("teasnow") || name.Contains("food") || name.Contains("meat"))
                return StockSector.Food;
            if (name.Contains("dwarf") || name.Contains("apparel") || name.Contains("clothing") || name.Contains("textile"))
                return StockSector.Apparel;
            if (name.Contains("starlight") || name.Contains("medical") || name.Contains("drug") || name.Contains("bodypart"))
                return StockSector.Medical;
            if (name.Contains("pirate") || name.Contains("black"))
                return StockSector.Contraband;
            return StockSector.General;
        }

        private static string[] SectorTags(StockSector sector)
        {
            switch (sector)
            {
                case StockSector.Materials: return new string[] { "Metals", "StoneBlocks", "BuildingMats", "Manufactured", "Components" };
                case StockSector.Food: return new string[] { "Foods", "MeatRaw", "AnimalProductRaw", "Plants" };
                case StockSector.Arms: return new string[] { "WeaponRanged", "WeaponMelee", "Armor", "MortarShell", "CE_Ammo" };
                case StockSector.Apparel: return new string[] { "Clothing", "Leathers", "Wools", "Textiles" };
                case StockSector.Medical: return new string[] { "Medicine", "Drugs", "BodyParts", "TechHediff", "Bionic" };
                case StockSector.Luxury: return new string[] { "Art", "MusicalInstrument", "ExoticMisc", "Artifact" };
                case StockSector.Contraband: return new string[] { "Drugs", "ExoticMisc", "Artifact" };
                default: return new string[0];
            }
        }

        private static void CollectSectorThings(StockSector sector, List<ThingDef> result)
        {
            result.Clear();
            string[] tags = SectorTags(sector);
            for (int i = 0; i < tags.Length; i++)
            {
                List<ThingDef> list;
                if (!Utils.itemsByTradeTags.TryGetValue(tags[i], out list) || list == null) continue;
                for (int j = 0; j < list.Count; j++)
                {
                    if (list[j] != null && !result.Contains(list[j])) result.Add(list[j]);
                    if (result.Count >= 60) return;
                }
            }
            if (result.Count == 0 && Utils.cachedTradeableItems != null)
            {
                for (int i = 0; i < Utils.cachedTradeableItems.Count && result.Count < 60; i += Mathf.Max(1, Utils.cachedTradeableItems.Count / 60))
                {
                    result.Add(Utils.cachedTradeableItems[i]);
                }
            }
        }

        private static float BasketPrice(StockSector sector)
        {
            List<ThingDef> things = new List<ThingDef>();
            CollectSectorThings(sector, things);
            float sum = 0f;
            int count = 0;
            for (int i = 0; i < things.Count; i++)
            {
                ThingDef def = things[i];
                if (def == null) continue;
                try
                {
                    float value = def.GetStatValueAbstract(StatDefOf.MarketValue);
                    if (value <= 0.01f) continue;
                    sum += value;
                    count++;
                }
                catch (Exception)
                {
                }
            }
            if (count == 0) return 50f;
            return Mathf.Clamp(sum / count, 5f, 500f);
        }
    }

    // 用 Prefix 保证每家公司都有状态；真实结算在 Tick 的 Postfix
    [HarmonyPatch(typeof(PriceHistoryAutoRecorderCompany), "RecordCurrentPrice")]
    public static class CompanyRecorderPatch
    {
        [HarmonyPrefix]
        public static void Prefix(PriceHistoryAutoRecorderCompany __instance)
        {
            if (__instance == null || __instance.company == null) return;
            if (StockDynamicsComponent.Instance == null) return;
            StockDynamicsComponent.Instance.OnBeforeRecord(__instance.company);
        }
    }

    // VTE 的 GameComponentTick 里先记录收盘价，之后才做当日随机波动和新闻冲击。
    // Postfix 排在整个 tick 之后，模型结算、限价和覆盖当天收盘记录都能拿到最终值。
    [HarmonyPatch(typeof(TradingManager), "GameComponentTick")]
    public static class TradingManagerTickPatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            if (Find.TickManager == null) return;
            int ticks = Find.TickManager.TicksGame;
            if (ticks % 250 != 0) return;
            TradingManager manager = TradingManager.Instance;
            if (manager == null || manager.companies == null) return;

            int day = ticks / GenDate.TicksPerDay;
            bool dayBoundary = ticks % GenDate.TicksPerDay == 0;
            WorldResourceLedger ledger = WorldResourceLedger.Instance;
            if (ledger != null && (dayBoundary || !ledger.HasSyncedCompanies))
                ledger.EnsureInitialized(manager.companies, MarketplaceComponent.Instance, day);

            // 先从统一库存结算经营账，再将当日营收和成本计入股票模型。
            StockDynamicsComponent dynamics = StockDynamicsComponent.Instance;
            if (dayBoundary && ledger != null && dynamics != null)
                ledger.SettleDay(manager.companies, dynamics, day);
            StockMarketSession market = StockMarketSession.CurrentMarket;
            if (market != null) market.UpdateSession(manager.companies);
        }
    }
}
