using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using VanillaTradingExpanded;
using Verse;

namespace VTEHub
{
    // 一家公司一个销售季度的一种商品。库存、补货和销售样本随商品一起换季。
    public sealed class IndustrialPlant : IExposable
    {
        public int CompanyId;
        public int Quarter = -1;
        public ThingDef Product;
        public int Available, InTransit, UsedToday, DailySales;
        public double InventoryCost, PendingRevenue, PendingExpense, DailyRevenue, DailyExpense;
        public long Opening, Produced, IndustrialSales, SimulatedSales, Delivered, Lost;
        public int SupplyCapacity, SupplyStartDay;
        public float ReferencePrice;
        public bool Suspended;
        private int salesToday, pendingSales;
        private List<int> salesHistory = new List<int>();

        public double DaysOfStock
        {
            get
            {
                long units = salesHistory.Sum(x => (long)x);
                return salesHistory.Count >= 3 && units > 0 ? Available * (double)salesHistory.Count / units : double.NaN;
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref CompanyId, "companyId");
            Scribe_Values.Look(ref Quarter, "quarter", -1);
            Scribe_Defs.Look(ref Product, "product");
            Scribe_Values.Look(ref Available, "available");
            Scribe_Values.Look(ref InTransit, "inTransit");
            Scribe_Values.Look(ref UsedToday, "usedToday");
            Scribe_Values.Look(ref DailySales, "dailySales");
            Scribe_Values.Look(ref InventoryCost, "inventoryCost");
            Scribe_Values.Look(ref PendingRevenue, "pendingRevenue");
            Scribe_Values.Look(ref PendingExpense, "pendingExpense");
            Scribe_Values.Look(ref DailyRevenue, "dailyRevenue");
            Scribe_Values.Look(ref DailyExpense, "dailyExpense");
            Scribe_Values.Look(ref Opening, "opening");
            Scribe_Values.Look(ref Produced, "produced");
            Scribe_Values.Look(ref IndustrialSales, "industrialSales"); // 只保留旧档的历史去向。
            Scribe_Values.Look(ref SimulatedSales, "simulatedSales");
            Scribe_Values.Look(ref Delivered, "delivered");
            Scribe_Values.Look(ref Lost, "lost");
            Scribe_Values.Look(ref SupplyCapacity, "supplyCapacity");
            Scribe_Values.Look(ref SupplyStartDay, "supplyStartDay");
            Scribe_Values.Look(ref ReferencePrice, "referencePrice");
            Scribe_Values.Look(ref Suspended, "suspended", false);
            Scribe_Values.Look(ref salesToday, "salesToday");
            Scribe_Values.Look(ref pendingSales, "pendingSales");
            Scribe_Collections.Look(ref salesHistory, "salesHistory", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && salesHistory == null) salesHistory = new List<int>();
        }

        internal void StartDay(bool recordPreviousDay)
        {
            if (recordPreviousDay)
            {
                salesHistory.Add(salesToday);
                if (salesHistory.Count > 7) salesHistory.RemoveAt(0);
            }
            salesToday = 0;
            UsedToday = 0;
        }

        internal void Produce(int units, double cost)
        {
            Available += units;
            Produced += units;
            UsedToday += units;
            InventoryCost += cost;
        }

        internal double RemoveStock(int units)
        {
            double cost = units == Available ? InventoryCost : InventoryCost * units / Available;
            Available -= units;
            InventoryCost -= cost;
            return cost;
        }

        internal void Sell(int units, double price)
        {
            if (units <= 0) return;
            PendingExpense += RemoveStock(units);
            PendingRevenue += price * units;
            salesToday += units;
            pendingSales += units;
            SimulatedSales += units;
        }

        internal void CloseFinancials(double fixedCost)
        {
            DailyRevenue = PendingRevenue;
            DailyExpense = PendingExpense + fixedCost;
            DailySales = pendingSales;
            pendingSales = 0;
            PendingRevenue = PendingExpense = 0d;
        }

        internal void FinishShipment(MarketOrder order)
        {
            InTransit -= order.PilotQuantity;
            PendingExpense += order.PilotCost;
            if (order.willBeLost) Lost += order.PilotQuantity;
            else
            {
                Delivered += order.PilotQuantity;
                PendingRevenue += order.goodsSubtotal;
                salesToday += order.PilotQuantity;
                pendingSales += order.PilotQuantity;
            }
        }
    }

    // 账本的玩家交易入口只有商城。原版轨道商有自己的库存和结算。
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
            // 读入旧版两条产线，之后和所有公司一起按季度经营。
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
            if (manager != null && manager.TryGetModifiedPriceFor(product, out price) && TradeExecutor.PositiveFinite(price)) return price;
            return product.GetStatValueAbstract(StatDefOf.MarketValue);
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
                double cost = TradeExecutor.PositiveFinite(listing.unitPrice) ? listing.unitPrice : plant.ReferencePrice * 0.65;
                plant.InventoryCost += units * cost;
            }
            OpenStock(plant);
        }

        private static void OpenStock(IndustrialPlant plant)
        {
            if (plant.Available == 0)
            {
                plant.Available = plant.SupplyCapacity * 2;
                plant.InventoryCost = plant.Available * plant.ReferencePrice * 0.65;
            }
            plant.Opening = plant.Available;
        }

        private static bool IsStandardProduct(ThingDef product)
        {
            return product.category == ThingCategory.Item && product != ThingDefOf.Silver && product.stackLimit > 1
                && !product.MadeFromStuff && !product.Minifiable && !product.HasComp(typeof(CompQuality))
                && !product.HasComp(typeof(CompHatcher)) && TradeabilityUtility.TraderCanSell(product.tradeability)
                && TradeExecutor.PositiveFinite(ReferencePriceFor(product));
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
            plant.SupplyCapacity = TradeExecutor.PositiveFinite(plant.ReferencePrice)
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
                    if (plant.Product != null && plant.SupplyCapacity <= 0)
                    {
                        // 旧钢材和零部件账本保留余额与在途成本，后续补货改用统一规则。
                        SetSupplyParameters(plant);
                        plant.UsedToday = 0;
                    }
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

        public void SettleDay(List<Company> companies, StockDynamicsComponent dynamics, int day)
        {
            if (day <= lastDay) return;
            var catalogs = new Dictionary<TraderKindDef, List<ThingDef>>();
            var reports = new List<string>();
            int quarter = day / 15;
            foreach (Company company in companies)
            {
                if (company == null) continue;
                IndustrialPlant plant = PlantFor(company.loadID);
                if (plant == null) continue;
                bool rotates = plant.Quarter < quarter;
                if (rotates)
                {
                    // 已预留货物的成本留在订单中，季末只冲销还在货架上的余额。
                    double writeOff = plant.InventoryCost;
                    int unsold = plant.Available;
                    plant.CloseFinancials(writeOff);
                    CompanyQuarterReport report = dynamics.CloseProductQuarter(company, plant, unsold, writeOff, quarter);
                    reports.Add(report.Line(company.name));
                    IndustrialPlant next = NewPlant(company.loadID, day, CatalogFor(company.traderKind, catalogs), plant.Product);
                    OpenStock(next);
                    suppliers[suppliers.IndexOf(plant)] = plant = next;
                }
                if ((rotates || plant.SupplyStartDay < day) && plant.Product != null && !plant.Suspended)
                    SettleSupplier(plant, day, PriceFor(plant.Product));
                else
                    plant.CloseFinancials(0d);
                dynamics.ApplyDaily(company, day);
            }
            lastDay = day;
            if (reports.Count > 0 && Find.LetterStack != null)
            {
                Find.LetterStack.ReceiveLetter("VTEHub.FinancialReportTitle".Translate(),
                    string.Join("\n\n", reports.ToArray()), LetterDefOf.NeutralEvent);
            }
        }

        internal static void SettleSupplier(IndustrialPlant plant, int day, double price)
        {
            plant.StartDay(plant.SupplyStartDay < day);
            float pressure = VTEHubMod.OperatingPressure;
            int capacity = plant.SupplyCapacity;
            int supply = Math.Min(capacity, Math.Max(0, capacity * 5 - plant.Available));
            plant.Produce(supply, supply * plant.ReferencePrice * 0.65);
            if (TradeExecutor.PositiveFinite(price))
            {
                int seed = Gen.HashCombineInt(plant.CompanyId, day);
                double roll = Rand.ValueSeeded(seed);
                double demandFactor = roll < 0.12 * pressure ? 0.35 : roll > 1 - 0.05 * pressure ? 1.4 : 0.8;
                int target = (int)Math.Round(capacity * demandFactor * (0.7 + 0.6 * Rand.ValueSeeded(seed ^ 0x75b241)));
                plant.Sell(Math.Min(Math.Max(0, plant.Available - capacity), target), price);
            }
            plant.CloseFinancials(capacity * plant.ReferencePrice * 0.14 * pressure);
        }

        public double Utilization(IndustrialPlant plant)
        {
            return plant.SupplyCapacity > 0 && !plant.Suspended
                ? Math.Min(1.0, plant.UsedToday / (double)plant.SupplyCapacity) : double.NaN;
        }

        internal bool Reserve(MarketOrder order)
        {
            IndustrialPlant plant = PlantFor(order.PilotCompanyId);
            int quantity = order.PilotQuantity;
            if (plant == null || plant.Suspended || order.PilotProduct != plant.Product || quantity <= 0 || quantity > plant.Available
                || (long)plant.InTransit + quantity > int.MaxValue) return false;
            order.ProductQuarter = plant.Quarter;
            order.PilotCost = plant.RemoveStock(quantity);
            plant.InTransit += quantity;
            return true;
        }

        private IndustrialPlant ShipmentPlant(MarketOrder order)
        {
            IndustrialPlant plant = PlantFor(order.PilotCompanyId);
            return plant != null && plant.Product == order.PilotProduct
                && (order.ProductQuarter < 0 || plant.Quarter == order.ProductQuarter) ? plant : null;
        }

        internal bool CanFinishShipment(MarketOrder order, int quarter)
        {
            if (order.PilotProduct == null || order.PilotQuantity <= 0) return false;
            IndustrialPlant plant = ShipmentPlant(order);
            if (plant != null) return plant.Quarter == quarter && plant.InTransit >= order.PilotQuantity;
            StockDynamicsComponent dynamics = StockDynamicsComponent.Instance;
            CompanyQuarterReport report = dynamics == null ? null : dynamics.ReportFor(order.PilotCompanyId, order.ProductQuarter);
            return report != null && report.Product == order.PilotProduct && report.InTransit >= order.PilotQuantity;
        }

        internal CompanyQuarterReport FinishShipment(MarketOrder order)
        {
            IndustrialPlant plant = ShipmentPlant(order);
            if (plant == null) return StockDynamicsComponent.Instance.ReviseQuarter(order);
            plant.FinishShipment(order);
            return null;
        }
    }
}
