using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using VanillaTradingExpanded;
using Verse;

namespace VTEHub
{
    // 一家轨道公司按季度供应一种商品，仅供在线商城使用。
    // 无股票投资版不再维护股价、估值、财报或投资者账本。
    public sealed class IndustrialPlant : IExposable
    {
        public int CompanyId;
        public int Quarter = -1;
        public ThingDef Product;
        public int Available, InTransit;
        public int SupplyCapacity, SupplyStartDay;
        public float ReferencePrice;
        public bool Suspended;

        public void ExposeData()
        {
            Scribe_Values.Look(ref CompanyId, "companyId");
            Scribe_Values.Look(ref Quarter, "quarter", -1);
            Scribe_Defs.Look(ref Product, "product");
            Scribe_Values.Look(ref Available, "available");
            Scribe_Values.Look(ref InTransit, "inTransit");
            Scribe_Values.Look(ref SupplyCapacity, "supplyCapacity");
            Scribe_Values.Look(ref SupplyStartDay, "supplyStartDay");
            Scribe_Values.Look(ref ReferencePrice, "referencePrice");
            Scribe_Values.Look(ref Suspended, "suspended", false);
        }
    }

    // 商城供应商库存与季度换品。玩家交易入口只有商城；原版轨道商独立运行。
    public sealed class WorldResourceLedger : GameComponent
    {
        private IndustrialPlant steel, components;
        private List<IndustrialPlant> suppliers = new List<IndustrialPlant>();
        private int lastDay = -1;
        internal bool HasSyncedCompanies { get; private set; }

        public WorldResourceLedger() { }
        public WorldResourceLedger(Game game) { }
        public static WorldResourceLedger Instance
        {
            get { return Current.Game == null ? null : Current.Game.GetComponent<WorldResourceLedger>(); }
        }

        public override void ExposeData()
        {
            // 读入旧版两条产线，之后和所有公司一起按季度供应。
            if (Scribe.mode != LoadSaveMode.Saving)
            {
                Scribe_Deep.Look(ref steel, "steelPlant");
                Scribe_Deep.Look(ref components, "componentPlant");
            }
            Scribe_Collections.Look(ref suppliers, "suppliers", LookMode.Deep);
            Scribe_Values.Look(ref lastDay, "lastDay", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (suppliers == null) suppliers = new List<IndustrialPlant>();
                suppliers.RemoveAll(plant => plant == null);
                if (steel != null) suppliers.Add(steel);
                if (components != null) suppliers.Add(components);
                steel = components = null;
                HasSyncedCompanies = false;
            }
        }

        public IndustrialPlant PlantFor(int companyId)
        {
            return suppliers.Find(plant => plant.CompanyId == companyId);
        }

        public static float PriceFor(ThingDef product)
        {
            float price;
            TradingManager manager = TradingManager.Instance;
            if (manager != null && manager.TryGetModifiedPriceFor(product, out price) && PositiveFinite(price)) return price;
            return product.GetStatValueAbstract(StatDefOf.MarketValue);
        }

        internal static bool PositiveFinite(double number)
        {
            return number > 0d && !double.IsInfinity(number);
        }

        private static void Import(IndustrialPlant plant, MarketplaceComponent market)
        {
            if (plant.Product == null) return;
            // 只接管和本季商品一致的旧挂单，已支付的旧订单仍走原交割路径。
            foreach (MarketListing listing in market.listings)
            {
                Thing thing = listing == null ? null : listing.thing;
                if (thing == null || thing.Destroyed || thing.stackCount <= 0
                    || listing.companyId != plant.CompanyId || thing.def != plant.Product) continue;
                int units = Math.Min(thing.stackCount, int.MaxValue - plant.Available);
                plant.Available += units;
            }
            OpenStock(plant);
        }

        private static void OpenStock(IndustrialPlant plant)
        {
            if (plant.Available == 0) plant.Available = plant.SupplyCapacity * 2;
        }

        internal static bool IsStandardProduct(ThingDef product)
        {
            return product.category == ThingCategory.Item && product != ThingDefOf.Silver && product.stackLimit > 1
                && !product.MadeFromStuff && !product.Minifiable && !product.HasComp(typeof(CompQuality))
                && !product.HasComp(typeof(CompHatcher)) && TradeabilityUtility.TraderCanSell(product.tradeability)
                && PositiveFinite(ReferencePriceFor(product));
        }

        private static float ReferencePriceFor(ThingDef product)
        {
            StatModifier value = product.statBases == null ? null : product.statBases.Find(stat => stat.stat == StatDefOf.MarketValue);
            return value == null ? 0f : value.value;
        }

        private static List<ThingDef> CatalogFor(TraderKindDef kind, Dictionary<TraderKindDef, List<ThingDef>> catalogs)
        {
            if (kind == null || kind.stockGenerators == null) return new List<ThingDef>();
            List<ThingDef> products;
            if (!catalogs.TryGetValue(kind, out products))
            {
                products = DefDatabase<ThingDef>.AllDefsListForReading.Where(product => IsStandardProduct(product)
                    && kind.stockGenerators.Any(generator => generator != null
                        && TradeabilityUtility.TraderCanSell(generator.TradeabilityFor(product))))
                    .OrderBy(product => product.defName, StringComparer.Ordinal).ToList();
                catalogs.Add(kind, products);
            }
            return products;
        }

        private static IndustrialPlant NewPlant(int companyId, int day, List<ThingDef> products, ThingDef previous)
        {
            var plant = new IndustrialPlant { CompanyId = companyId, Quarter = day / 15, SupplyStartDay = day };
            if (products.Count == 0) return plant;
            // 按公司和季度确定位置；多于一种时跳过上季商品。读档或重开窗口不会重新抽签。
            uint seed = unchecked((uint)Gen.HashCombineInt(113, companyId) + (uint)plant.Quarter);
            int index = (int)(seed % (uint)products.Count);
            if (products.Count > 1 && products[index] == previous) index = (index + 1) % products.Count;
            plant.Product = products[index];
            SetSupplyParameters(plant);
            return plant;
        }

        private static void SetSupplyParameters(IndustrialPlant plant)
        {
            plant.ReferencePrice = plant.Product == null ? 0f : ReferencePriceFor(plant.Product);
            plant.SupplyCapacity = PositiveFinite(plant.ReferencePrice)
                ? (int)Math.Round(Math.Max(1d, Math.Min(200d, 1200d / plant.ReferencePrice))) : 0;
        }

        public void EnsureInitialized(List<Company> companies, MarketplaceComponent market, int day)
        {
            if (companies == null || companies.Count == 0 || market == null) return;
            if (lastDay < 0) lastDay = day;
            var catalogs = new Dictionary<TraderKindDef, List<ThingDef>>();
            foreach (Company company in companies)
            {
                if (company == null) continue;
                IndustrialPlant plant = PlantFor(company.loadID);
                if (plant == null)
                {
                    plant = NewPlant(company.loadID, day, CatalogFor(company.traderKind, catalogs), null);
                    Import(plant, market);
                    suppliers.Add(plant);
                }
                else if (!HasSyncedCompanies)
                {
                    if (plant.Quarter < 0) plant.Quarter = lastDay / 15;
                    plant.Suspended = plant.Product != null && !CatalogFor(company.traderKind, catalogs).Contains(plant.Product);
                    if (plant.Product != null && plant.SupplyCapacity <= 0) SetSupplyParameters(plant);
                }
            }
            if (!HasSyncedCompanies)
            {
                foreach (MarketOrder order in market.orders)
                {
                    if (order == null || !order.IsPilot || order.ProductQuarter >= 0) continue;
                    IndustrialPlant plant = PlantFor(order.PilotCompanyId);
                    if (plant != null && order.PilotProduct == plant.Product)
                    {
                        if (plant.Quarter < 0) plant.Quarter = lastDay / 15;
                        order.ProductQuarter = plant.Quarter;
                    }
                }
            }
            market.listings.Clear();
            HasSyncedCompanies = true;
        }

        public void SettleDay(List<Company> companies, int day)
        {
            if (day <= lastDay) return;
            var catalogs = new Dictionary<TraderKindDef, List<ThingDef>>();
            int quarter = day / 15;
            foreach (Company company in companies)
            {
                if (company == null) continue;
                IndustrialPlant plant = PlantFor(company.loadID);
                if (plant == null) continue;
                bool rotates = plant.Quarter < quarter;
                if (rotates)
                {
                    // 季末未售库存直接作废，新季度换品重新开仓。
                    IndustrialPlant next = NewPlant(company.loadID, day, CatalogFor(company.traderKind, catalogs), plant.Product);
                    OpenStock(next);
                    suppliers[suppliers.IndexOf(plant)] = plant = next;
                }
                if ((rotates || plant.SupplyStartDay < day) && plant.Product != null && !plant.Suspended)
                    SettleSupplier(plant, day, PriceFor(plant.Product));
            }
            lastDay = day;
        }

        internal static void SettleSupplier(IndustrialPlant plant, int day, double price)
        {
            float pressure = VTEHubMod.OperatingPressure;
            int capacity = plant.SupplyCapacity;
            int supply = Math.Min(capacity, Math.Max(0, capacity * 5 - plant.Available));
            plant.Available += Math.Max(0, supply);
            if (PositiveFinite(price))
            {
                int seed = Gen.HashCombineInt(plant.CompanyId, day);
                double roll = Rand.ValueSeeded(seed);
                double demandFactor = roll < 0.12 * pressure ? 0.35 : roll > 1 - 0.05 * pressure ? 1.4 : 0.8;
                int target = (int)Math.Round(capacity * demandFactor * (0.7 + 0.6 * Rand.ValueSeeded(seed ^ 0x75b241)));
                int sell = Math.Min(Math.Max(0, plant.Available - capacity), Math.Max(0, target));
                plant.Available -= sell;
            }
        }

        internal bool Reserve(MarketOrder order)
        {
            IndustrialPlant plant = PlantFor(order.PilotCompanyId);
            int quantity = order.PilotQuantity;
            if (plant == null || plant.Suspended || order.PilotProduct != plant.Product || quantity <= 0 || quantity > plant.Available
                || (long)plant.InTransit + quantity > int.MaxValue) return false;
            order.ProductQuarter = plant.Quarter;
            order.PilotCost = 0d;
            plant.Available -= quantity;
            plant.InTransit += quantity;
            return true;
        }

        // 无股票投资版不再维护季度财报；只要订单在下单时已从供应商库存预留，
        // 即使跨季也应正常送达或按丢件赔付，因此直接放行。
        internal bool CanFinishShipment(MarketOrder order)
        {
            return order != null && order.IsPilot && order.PilotProduct != null && order.PilotQuantity > 0;
        }

        internal void FinishShipment(MarketOrder order)
        {
            if (order == null) return;
            IndustrialPlant plant = PlantFor(order.PilotCompanyId);
            if (plant != null && plant.Quarter == order.ProductQuarter && plant.InTransit >= order.PilotQuantity)
                plant.InTransit -= order.PilotQuantity;
        }
    }

    // 商城供应商的每日补货/销量与季度换品必须独立于股票模型继续运行。
    // 无股票投资版不再推进股价或财报，只结算供应商库存。
    [HarmonyPatch(typeof(TradingManager), "GameComponentTick")]
    public static class DailySupplierSettlementPatch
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
            if (ledger == null) return;
            if (dayBoundary || !ledger.HasSyncedCompanies)
                ledger.EnsureInitialized(manager.companies, MarketplaceComponent.Instance, day);
            if (dayBoundary)
                ledger.SettleDay(manager.companies, day);
        }
    }
}
