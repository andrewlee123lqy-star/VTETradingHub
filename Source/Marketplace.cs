using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using VanillaTradingExpanded;

namespace VTEHub
{
    public class MarketListing : IExposable
    {
        public int companyId;
        public string companyName;
        public Thing thing;
        public float unitPrice;
        public ThingDef PilotProduct;
        public int PilotStock;
        public int ProductQuarter;
        public int Stock { get { return PilotProduct == null ? thing.stackCount : PilotStock; } }
        public string Label { get { return PilotProduct == null ? thing.LabelCap.ToString() : PilotProduct.LabelCap.ToString(); } }

        public void ExposeData()
        {
            Scribe_Values.Look(ref companyId, "companyId", 0);
            Scribe_Values.Look(ref companyName, "companyName");
            Scribe_Deep.Look(ref thing, "thing");
            Scribe_Values.Look(ref unitPrice, "unitPrice", 0f);
        }
    }

    public class MarketOrder : IExposable
    {
        public string companyName;
        public Thing thing;
        public int deliverDay;
        public int deliverDayMin;
        public int deliverDayMax;
        public int mapId;
        public int paid;
        public int goodsSubtotal;
        public int shipping;
        public int bankFactionId = -1;
        public bool willBeLost;
        public int PilotCompanyId = -1;
        public int ProductQuarter = -1;
        public ThingDef PilotProduct;
        public int PilotQuantity;
        public double PilotCost;
        public bool IsPilot { get { return PilotCompanyId >= 0; } }

        public void ExposeData()
        {
            Scribe_Values.Look(ref companyName, "companyName");
            Scribe_Deep.Look(ref thing, "thing");
            Scribe_Values.Look(ref deliverDay, "deliverDay", 0);
            Scribe_Values.Look(ref deliverDayMin, "deliverDayMin", 0);
            Scribe_Values.Look(ref deliverDayMax, "deliverDayMax", 0);
            Scribe_Values.Look(ref mapId, "mapId", -1);
            Scribe_Values.Look(ref paid, "paid", 0);
            Scribe_Values.Look(ref goodsSubtotal, "goodsSubtotal", 0);
            Scribe_Values.Look(ref shipping, "shipping", 0);
            Scribe_Values.Look(ref bankFactionId, "bankFactionId", -1);
            Scribe_Values.Look(ref willBeLost, "willBeLost", false);
            Scribe_Values.Look(ref PilotCompanyId, "pilotCompanyId", -1);
            Scribe_Values.Look(ref ProductQuarter, "productQuarter", -1);
            Scribe_Defs.Look(ref PilotProduct, "pilotProduct");
            Scribe_Values.Look(ref PilotQuantity, "pilotQuantity");
            Scribe_Values.Look(ref PilotCost, "pilotCost");
        }
    }

    public class MarketplaceComponent : GameComponent
    {
        public static MarketplaceComponent Instance;

        public int lastRefreshDay = -1;
        public float logisticsIndex = 1f;
        public int logisticsDay = -1;
        public long orderCounter;
        public List<MarketListing> listings = new List<MarketListing>();
        public List<MarketOrder> orders = new List<MarketOrder>();

        public MarketplaceComponent()
        {
            Instance = this;
        }

        public MarketplaceComponent(Game game)
        {
            Instance = this;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref lastRefreshDay, "vteHubMarketRefreshDay", -1);
            Scribe_Values.Look(ref logisticsIndex, "vteHubMarketLogisticsIndex", 1f);
            Scribe_Values.Look(ref logisticsDay, "vteHubMarketLogisticsDay", -1);
            Scribe_Values.Look(ref orderCounter, "vteHubMarketOrderCounter", 0L);
            Scribe_Collections.Look(ref listings, "vteHubMarketListings", LookMode.Deep);
            Scribe_Collections.Look(ref orders, "vteHubMarketOrders", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (listings == null) listings = new List<MarketListing>();
                if (orders == null) orders = new List<MarketOrder>();
                listings.RemoveAll(x => x == null || x.thing == null);
                orders.RemoveAll(x => x == null || (!x.IsPilot && x.thing == null));
                for (int i = 0; i < orders.Count; i++)
                {
                    MarketOrder order = orders[i];
                    if (order.deliverDayMin <= 0) order.deliverDayMin = order.deliverDay;
                    if (order.deliverDayMax <= 0) order.deliverDayMax = order.deliverDay;
                }
                Instance = this;
            }
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();
            if (Find.TickManager == null) return;
            int ticks = Find.TickManager.TicksGame;
            int day = ticks / GenDate.TicksPerDay;
            UpdateLogistics(day);

            if (ticks % 250 != 0) return;
            for (int i = orders.Count - 1; i >= 0; i--)
            {
                MarketOrder order = orders[i];
                if (order == null || day < order.deliverDay) continue;
                if (order.IsPilot)
                {
                    TryFinishPilotShipment(order, day / 15);
                    continue;
                }
                if (order.thing == null) continue;
                if (order.willBeLost)
                {
                    if (!Refund(order.goodsSubtotal, order.bankFactionId)) continue;
                    Messages.Message("VTEHub.Market.Lost".Translate(order.thing.LabelCap, order.thing.stackCount, order.goodsSubtotal.ToStringMoney()), MessageTypeDefOf.NegativeEvent);
                    orders.RemoveAt(i);
                    continue;
                }
                Map map = Find.Maps.FirstOrDefault(m => m.uniqueID == order.mapId) ?? Find.AnyPlayerHomeMap;
                if (map == null) continue;
                try
                {
                    IntVec3 cell = DropCellFinder.TradeDropSpot(map);
                    DropPodUtility.DropThingsNear(cell, map, new List<Thing> { order.thing }, 110, false, false, false, false, false, null);
                    Messages.Message("VTEHub.Market.Delivered".Translate(order.thing.LabelCap, order.thing.stackCount), MessageTypeDefOf.SilentInput);
                    orders.RemoveAt(i);
                }
                catch (Exception ex)
                {
                    Log.Error("VTEHub marketplace delivery failed: " + ex);
                }
            }
        }

        public void UpdateLogistics(int day)
        {
            if (logisticsDay < 0)
            {
                logisticsDay = day;
                return;
            }
            if (day <= logisticsDay) return;
            logisticsDay = day;
            float volatility = VTEHubMod.MarketLogisticsVolatility;
            System.Random rng = new System.Random(unchecked((int)Fnv(WorldSeed() + "|logistics|" + day)));
            float shock = volatility > 0f ? (float)NextGaussian(rng) * 0.07f * volatility : 0f;
            logisticsIndex = Mathf.Clamp(logisticsIndex + 0.05f * (1f - logisticsIndex) + shock, 0.7f, 1.4f);
        }

        public float ShippingRateFor(Company company)
        {
            float baseRate = VTEHubMod.MarketBaseShipping;
            float fuelFactor = 1f;
            ThingDef chemfuel = DefDatabase<ThingDef>.GetNamedSilentFail("Chemfuel");
            if (chemfuel != null && TradingManager.Instance != null)
            {
                float baseValue = chemfuel.GetStatValueAbstract(StatDefOf.MarketValue);
                float current;
                if (baseValue > 0.01f && TradingManager.Instance.TryGetModifiedPriceFor(chemfuel, out current) && current > 0.01f)
                {
                    fuelFactor = Mathf.Clamp(0.85f + 0.15f * (current / baseValue), 0.8f, 1.2f);
                }
            }
            float goodwillFactor = 1f;
            if (company != null && company.faction != null && Faction.OfPlayer != null && company.faction.HasGoodwill)
            {
                float goodwill = Mathf.InverseLerp(-100f, 100f, company.faction.PlayerGoodwill);
                goodwillFactor = Mathf.Lerp(1.1f, 0.9f, goodwill);
            }
            return Mathf.Clamp(baseRate * logisticsIndex * fuelFactor * goodwillFactor, 0.2f, 1f);
        }

        public int ShippingCost(Company company, int subtotal)
        {
            return Mathf.Max(100, Mathf.CeilToInt(subtotal * ShippingRateFor(company)));
        }

        private int DeliveryCenter()
        {
            return Mathf.Clamp(Mathf.RoundToInt(3f + (logisticsIndex - 1f) * 3f), 1, 5);
        }

        public void DeliveryRange(out int min, out int max)
        {
            int center = DeliveryCenter();
            min = Mathf.Max(1, center - 2);
            max = Mathf.Min(5, center + 2);
        }

        private System.Random NewOrderRandom(Company company)
        {
            orderCounter++;
            return new System.Random(unchecked((int)Fnv(WorldSeed() + "|order|" + orderCounter + "|" + (company == null ? 0 : company.loadID))));
        }

        private bool Refund(int amount, int bankFactionId)
        {
            if (amount <= 0) return true;
            if (TradingManager.Instance == null || TradingManager.Instance.banksByFaction == null) return false;
            Bank bank = null;
            if (bankFactionId >= 0)
            {
                bank = TradingManager.Instance.banksByFaction
                    .Where(x => x.Key != null && x.Key.loadID == bankFactionId)
                    .Select(x => x.Value)
                    .FirstOrDefault();
            }
            if (bank == null) bank = TradingManager.Instance.Banks.FirstOrDefault();
            if (bank == null || (long)bank.DepositAmount + amount > int.MaxValue) return false;
            bank.DepositAmount += amount;
            return true;
        }

        private void TryFinishPilotShipment(MarketOrder order, int quarter)
        {
            WorldResourceLedger ledger = WorldResourceLedger.Instance;
            // 日界可能先轮到商城组件。旧货等原季度财报归档后再交割或赔付。
            if (ledger == null || !ledger.HasSyncedCompanies || !ledger.CanFinishShipment(order, quarter)) return;
            if (order.willBeLost)
            {
                if (!Refund(order.goodsSubtotal, order.bankFactionId)) return;
            }
            else
            {
                Map target = Find.Maps.FirstOrDefault(m => m.uniqueID == order.mapId) ?? Find.AnyPlayerHomeMap;
                if (!TrySendPilotCargo(order, target)) return;
            }
            CompanyQuarterReport revision = ledger.FinishShipment(order);
            orders.Remove(order);
            if (revision != null && Find.LetterStack != null)
                Find.LetterStack.ReceiveLetter("VTEHub.FinancialReportRevisionTitle".Translate(),
                    revision.Line(order.companyName), LetterDefOf.NeutralEvent);
            if (order.willBeLost)
                Messages.Message("VTEHub.Market.Lost".Translate(order.PilotProduct.LabelCap, order.PilotQuantity,
                    order.goodsSubtotal.ToStringMoney()), MessageTypeDefOf.NegativeEvent);
            else
                Messages.Message("VTEHub.Market.Delivered".Translate(order.PilotProduct.LabelCap, order.PilotQuantity), MessageTypeDefOf.SilentInput);
        }

        private static bool TrySendPilotCargo(MarketOrder order, Map map)
        {
            if (map == null) return false;
            Skyfaller incoming = null;
            try
            {
                IntVec3 cell;
                if (!DropCellFinder.TryFindDropSpotNear(DropCellFinder.TradeDropSpot(map), map, out cell, false, false, false)) return false;
                var pod = (ActiveTransporter)ThingMaker.MakeThing(ThingDefOf.ActiveDropPod);
                var info = new ActiveTransporterInfo { openDelay = 110, leaveSlag = false };
                pod.Contents = info;
                int remaining = order.PilotQuantity;
                while (remaining > 0)
                {
                    Thing stack = ThingMaker.MakeThing(order.PilotProduct);
                    stack.stackCount = Math.Min(remaining, Math.Max(1, order.PilotProduct.stackLimit));
                    remaining -= stack.stackCount;
                    if (!info.innerContainer.TryAdd(stack, false)) return false;
                }
                incoming = SkyfallerMaker.MakeSkyfaller(ThingDefOf.DropPodIncoming, pod);
                GenSpawn.Spawn(incoming, cell, map);
                return incoming.Spawned;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("VTEHub industrial shipment failed: " + ex, 754491206);
                return incoming != null && incoming.Spawned;
            }
        }

        private static float NextGaussian(System.Random rng)
        {
            double u1 = 1.0 - rng.NextDouble();
            double u2 = rng.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }

        private static string WorldSeed()
        {
            return Find.World != null && Find.World.info != null && Find.World.info.seedString != null
                ? Find.World.info.seedString
                : "rimworld";
        }

        public void EnsureListings(int day)
        {
            TradingManager manager = TradingManager.Instance;
            WorldResourceLedger ledger = WorldResourceLedger.Instance;
            if (manager != null && ledger != null) ledger.EnsureInitialized(manager.companies, this, day);
        }

        public List<MarketListing> ListingsFor(int companyId)
        {
            List<MarketListing> result = new List<MarketListing>();
            WorldResourceLedger ledger = WorldResourceLedger.Instance;
            IndustrialPlant plant = ledger == null ? null : ledger.PlantFor(companyId);
            if (plant != null && plant.Product != null && !plant.Suspended)
            {
                Company supplier = TradingManager.Instance.companies.Find(c => c != null && c.loadID == companyId);
                if (supplier != null && (supplier.faction == null || Faction.OfPlayer == null || !supplier.faction.HostileTo(Faction.OfPlayer)))
                    result.Add(new MarketListing { companyId = companyId, companyName = supplier.name, PilotProduct = plant.Product,
                        PilotStock = plant.Available, ProductQuarter = plant.Quarter, unitPrice = WorldResourceLedger.PriceFor(plant.Product) });
            }
            return result;
        }

        public bool TryBuy(Company company, MarketListing listing, int qty, Bank bank, int day, out string message)
        {
            message = "VTEHub.Market.Failed".Translate();
            if (company == null || listing == null || listing.companyId != company.loadID || bank == null || qty <= 0) return false;
            WorldResourceLedger ledger = WorldResourceLedger.Instance;
            if (ledger == null || listing.PilotProduct == null
                || (company.faction != null && Faction.OfPlayer != null && company.faction.HostileTo(Faction.OfPlayer))) return false;
            IndustrialPlant supplier = ledger.PlantFor(company.loadID);
            if (supplier == null || supplier.Suspended || supplier.Quarter != listing.ProductQuarter
                || supplier.Product != listing.PilotProduct || qty > supplier.Available) return false;
            float unitPrice = WorldResourceLedger.PriceFor(supplier.Product);
            double goods = Math.Ceiling(unitPrice * (double)qty);
            if (!TradeExecutor.PositiveFinite(goods) || goods > int.MaxValue / 2) return false;
            int subtotal = (int)goods;
            int shipping = ShippingCost(company, subtotal);
            int total = subtotal + shipping;
            if (bank.DepositAmount < total)
            {
                message = "VTEHub.Market.NotEnoughSilver".Translate();
                return false;
            }

            System.Random rng = NewOrderRandom(company);
            int minDays, maxDays;
            DeliveryRange(out minDays, out maxDays);
            int center = DeliveryCenter();
            int actualDays = Mathf.Clamp(center + rng.Next(-2, 3), 1, 5);
            float valueFactor = 1f + Mathf.Min(0.5f, subtotal / 20000f * 0.5f);
            float lossChance = Mathf.Clamp(VTEHubMod.MarketLossChance * logisticsIndex * valueFactor, 0f, 0.2f);
            bool willBeLost = rng.NextDouble() < lossChance;

            Map map = Find.AnyPlayerHomeMap;
            var order = new MarketOrder
            {
                companyName = listing.companyName,
                deliverDay = day + actualDays,
                deliverDayMin = day + minDays,
                deliverDayMax = day + maxDays,
                mapId = map == null ? -1 : map.uniqueID,
                paid = total,
                goodsSubtotal = subtotal,
                shipping = shipping,
                bankFactionId = bank.parentFaction == null ? -1 : bank.parentFaction.loadID,
                willBeLost = willBeLost,
                PilotCompanyId = company.loadID,
                PilotProduct = supplier.Product,
                PilotQuantity = qty
            };
            string label = listing.Label;
            if (!ledger.Reserve(order)) return false;
            bank.DepositAmount -= total;
            orders.Add(order);
            message = "VTEHub.Market.Ordered".Translate(label, qty, total.ToStringMoney(), minDays.ToString(), maxDays.ToString());
            return true;
        }

        private static uint Fnv(string text)
        {
            uint hash = 2166136261u;
            for (int i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 16777619u;
            }
            return hash;
        }
    }
}
