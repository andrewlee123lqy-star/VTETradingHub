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
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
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

        private static int cachedIndexDay = -1;
        private static float[] cachedIndices = new float[8];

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
            if (!VTEHubMod.StockModelEnabled) return;
            StockState state = GetState(company);
            if (state == null) return;
            Step(company, state, day);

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
            // 读档跨了很多天时只补一步，避免一次性跑几十天
            s.lastDay = day;

            // 1 quadrum = 15 游戏日，日界时先结算上一季度
            int quarter = day / 15;
            if (s.quarterId < 0)
            {
                s.quarterId = quarter;
            }
            else if (quarter != s.quarterId)
            {
                CloseQuarter(company, s);
                s.quarterId = quarter;
                s.quarterRevenue = 0f;
                s.quarterCost = 0f;
                s.quarterProfit = 0f;
                s.quarterUnits = 0f;
            }

            float index = SectorIndex((StockSector)s.sector, day);
            float goodwill = 0.5f;
            if (company.faction != null && Faction.OfPlayer != null && company.faction.HasGoodwill)
            {
                goodwill = Mathf.InverseLerp(-100f, 100f, company.faction.PlayerGoodwill);
            }

            // 最小经营模型：产能 -> 库存 -> 销量 -> 利润
            float pressure = VTEHubMod.OperatingPressure;
            float production = s.capacity * Rand.Range(0.85f, 1.15f);
            float demandShock;
            float roll = Rand.Value;
            float slumpChance = 0.12f * pressure;
            float boomChance = 0.05f * pressure;
            if (roll < slumpChance) demandShock = Rand.Range(0.2f, 0.6f);
            else if (roll < slumpChance + boomChance) demandShock = Rand.Range(1.3f, 1.8f);
            else demandShock = Rand.Range(0.85f, 1.15f);
            float demand = s.capacity * Rand.Range(0.8f, 1.2f) * Mathf.Lerp(0.8f, 1.2f, goodwill) * demandShock;
            s.inventory += production;
            float sales = Mathf.Min(s.inventory, demand);
            s.inventory -= sales;
            // 超过 8 天库存的部分按 10%/日损耗，避免库存无限累积
            float spoilage = Mathf.Max(0f, s.inventory - s.capacity * 8f) * 0.1f;
            s.inventory -= spoilage;

            // 营收 = 实际销量 × VTE 行业动态商品价；成本 = 产出/损耗成本 + 固定运营成本
            float dynamicUnitPrice = Mathf.Max(0.01f, s.baseUnitPrice * index);
            float revenue = sales * dynamicUnitPrice;
            float dailyUnitCost = s.unitCost;
            if (Rand.Chance(0.04f * pressure)) dailyUnitCost *= Rand.Range(1.15f, 1.5f);
            float cost = (production + spoilage) * dailyUnitCost + s.fixedCost * pressure;
            float profit = revenue - cost;
            s.quarterRevenue += revenue;
            s.quarterCost += cost;
            s.quarterProfit += profit;
            s.quarterUnits += sales;
            s.smoothedProfit = Mathf.Lerp(s.smoothedProfit, profit, 0.1f);

            // 利润相对“初始市值/30”的倍数，限制在 0.5~1.5，避免锚被短期利润拉爆
            float baselineProfit = Mathf.Max(1f, s.initialCap / 30f);
            float profitFactor = Mathf.Clamp(s.smoothedProfit / baselineProfit, 0.5f, 1.5f);
            float inventoryFactor = Mathf.Clamp(1.05f - 0.1f * (s.inventory / Mathf.Max(1f, s.capacity * 5f)), 0.85f, 1.1f);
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

        private void CloseQuarter(Company company, StockState s)
        {
            float baseline = Mathf.Max(1f, s.initialCap / 2f); // 30 天市值对应 15 天基准利润
            s.lastReportQuarter = s.quarterId;
            s.lastReportRevenue = s.quarterRevenue;
            s.lastReportCost = s.quarterCost;
            s.lastReportProfit = s.quarterProfit;
            s.lastReportSurprise = s.quarterProfit / baseline - 1f;

            // 财报超预期/不及预期，给内在价值一次有限的修正
            float factor = Mathf.Clamp(1f + 0.25f * s.lastReportSurprise, 0.85f, 1.15f);
            s.anchor = Mathf.Clamp(s.anchor * factor, 1f, 100000f);

            // 只给持股或关注新闻的公司发提示，避免 30 家公司刷屏
            bool notify = company != null && (company.playerFollowsNews
                || (company.sharesHeldByPlayer != null && company.sharesHeldByPlayer.Count > 0));
            if (notify)
            {
                Messages.Message("VTEHub.QuarterReport".Translate(
                    company.name,
                    (s.quarterId + 1).ToString(),
                    Mathf.RoundToInt(s.quarterRevenue).ToStringMoney(),
                    Mathf.RoundToInt(s.quarterProfit).ToStringMoney()),
                    MessageTypeDefOf.SilentInput);
            }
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

        private static float SectorIndex(StockSector sector, int day)
        {
            int idx = (int)sector;
            if (day != cachedIndexDay)
            {
                cachedIndexDay = day;
                for (int i = 0; i < cachedIndices.Length; i++) cachedIndices[i] = 0f;
            }
            if (cachedIndices[idx] > 0f) return cachedIndices[idx];
            if (TradingManager.Instance == null)
            {
                cachedIndices[idx] = 1f;
                return 1f;
            }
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
                    float baseValue = def.GetStatValueAbstract(StatDefOf.MarketValue);
                    if (baseValue <= 0.01f) continue;
                    float current;
                    if (!TradingManager.Instance.TryGetModifiedPriceFor(def, out current) || current <= 0f) current = baseValue;
                    sum += Mathf.Clamp(current / baseValue, 0.25f, 4f);
                    count++;
                }
                catch (Exception)
                {
                }
            }
            cachedIndices[idx] = count > 0 ? Mathf.Clamp(sum / count, 0.5f, 2f) : 1f;
            return cachedIndices[idx];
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
            if (!VTEHubMod.StockModelEnabled) return;
            if (StockDynamicsComponent.Instance == null) return;
            if (Find.TickManager == null) return;
            if (Find.TickManager.TicksGame % GenDate.TicksPerDay != 0) return;
            TradingManager manager = TradingManager.Instance;
            if (manager == null || manager.companies == null) return;
            int day = Find.TickManager.TicksGame / GenDate.TicksPerDay;
            for (int i = 0; i < manager.companies.Count; i++)
            {
                Company company = manager.companies[i];
                if (company == null) continue;
                StockDynamicsComponent.Instance.ApplyDaily(company, day);
            }

            // 全部公司收盘价和估值更新完成后，才使用同一批报价结算代理交易。
            Game game = Current.Game;
            AIInvestorComponent investors = game == null ? null : game.GetComponent<AIInvestorComponent>();
            if (investors != null) investors.SettleAfterMarket(day, manager.companies, StockDynamicsComponent.Instance);
        }
    }
}
