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

    // 玩家挂单：挂单时商品已从殖民地地图移出并进入托管；成交/取消/剩余返还都只动这份记录。
    public sealed class PlayerListing : IExposable
    {
        public int Id;
        public ThingDef Product;
        public int Quantity;
        public int PendingQuantity;
        public int ListedQuantity;
        public float UnitPrice;
        public int CreatedDay;
        public int PayoutBankFactionId = -1;
        public string PayoutBankName;
        public int TotalSold;
        public int TotalRevenue;

        public void ExposeData()
        {
            Scribe_Values.Look(ref Id, "id", 0);
            Scribe_Defs.Look(ref Product, "product");
            Scribe_Values.Look(ref Quantity, "quantity", 0);
            Scribe_Values.Look(ref PendingQuantity, "pendingQuantity", 0);
            Scribe_Values.Look(ref ListedQuantity, "listedQuantity", 0);
            Scribe_Values.Look(ref UnitPrice, "unitPrice", 0f);
            Scribe_Values.Look(ref CreatedDay, "createdDay", 0);
            Scribe_Values.Look(ref PayoutBankFactionId, "payoutBankFactionId", -1);
            Scribe_Values.Look(ref PayoutBankName, "payoutBankName");
            Scribe_Values.Look(ref TotalSold, "totalSold", 0);
            Scribe_Values.Look(ref TotalRevenue, "totalRevenue", 0);
        }
    }

    // 买家已下单、货运运输船正在取货/装船途中的一笔挂单成交。
    // 商品在装船前仍留在殖民地库存里；装船并发射后才扣库存、记账、入银行。
    public sealed class PlayerFreight : IExposable
    {
        public int Id;
        public int ListingId;
        public ThingDef Product;
        public int Quantity;
        public float UnitPrice;
        public float MarketPrice;
        public float PriceRatio;
        public int PayoutBankFactionId = -1;
        public string PayoutBankName;
        public int CreatedDay;
        public int DispatchedTick;
        public int ShipLoadId = -1;
        public TransportShip Ship;

        public void ExposeData()
        {
            Scribe_Values.Look(ref Id, "id", 0);
            Scribe_Values.Look(ref ListingId, "listingId", 0);
            Scribe_Defs.Look(ref Product, "product");
            Scribe_Values.Look(ref Quantity, "quantity", 0);
            Scribe_Values.Look(ref UnitPrice, "unitPrice", 0f);
            Scribe_Values.Look(ref MarketPrice, "marketPrice", 0f);
            Scribe_Values.Look(ref PriceRatio, "priceRatio", 0f);
            Scribe_Values.Look(ref PayoutBankFactionId, "payoutBankFactionId", -1);
            Scribe_Values.Look(ref PayoutBankName, "payoutBankName");
            Scribe_Values.Look(ref CreatedDay, "createdDay", 0);
            Scribe_Values.Look(ref DispatchedTick, "dispatchedTick", 0);
            Scribe_Values.Look(ref ShipLoadId, "shipLoadId", -1);
            Scribe_References.Look(ref Ship, "ship");
        }
    }

    public sealed class PlayerSale : IExposable
    {
        public int Day;
        public ThingDef Product;
        public int Quantity;
        public float UnitPrice;
        public int Total;
        public float MarketPrice;
        public float PriceRatio;
        public string BankName;

        public void ExposeData()
        {
            Scribe_Values.Look(ref Day, "day", 0);
            Scribe_Defs.Look(ref Product, "product");
            Scribe_Values.Look(ref Quantity, "quantity", 0);
            Scribe_Values.Look(ref UnitPrice, "unitPrice", 0f);
            Scribe_Values.Look(ref Total, "total", 0);
            Scribe_Values.Look(ref MarketPrice, "marketPrice", 0f);
            Scribe_Values.Look(ref PriceRatio, "priceRatio", 0f);
            Scribe_Values.Look(ref BankName, "bankName");
        }
    }

    public sealed class PlayerSellable
    {
        public ThingDef Product;
        public int Count;
        public int Listed;
        public int Listable;
        public float MarketPrice;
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
        public List<PlayerListing> playerListings = new List<PlayerListing>();
        public List<PlayerFreight> playerFreights = new List<PlayerFreight>();
        public List<PlayerSale> playerSales = new List<PlayerSale>();
        public int lastPlayerBuyerDay = -1;
        public int nextPlayerListingId = 1;
        public int nextPlayerFreightId = 1;
        public int freightSystemVersion = 2;
        private bool needLegacyEscrowMigration;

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
            Scribe_Collections.Look(ref playerListings, "vteHubPlayerListings", LookMode.Deep);
            Scribe_Collections.Look(ref playerFreights, "vteHubPlayerFreights", LookMode.Deep);
            Scribe_Collections.Look(ref playerSales, "vteHubPlayerSales", LookMode.Deep);
            Scribe_Values.Look(ref lastPlayerBuyerDay, "vteHubLastPlayerBuyerDay", -1);
            Scribe_Values.Look(ref nextPlayerListingId, "vteHubNextPlayerListingId", 1);
            Scribe_Values.Look(ref nextPlayerFreightId, "vteHubNextPlayerFreightId", 1);
            Scribe_Values.Look(ref freightSystemVersion, "vteHubFreightSystemVersion", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (listings == null) listings = new List<MarketListing>();
                if (orders == null) orders = new List<MarketOrder>();
                if (playerListings == null) playerListings = new List<PlayerListing>();
                if (playerFreights == null) playerFreights = new List<PlayerFreight>();
                if (playerSales == null) playerSales = new List<PlayerSale>();
                listings.RemoveAll(x => x == null || x.thing == null);
                orders.RemoveAll(x => x == null || (!x.IsPilot && x.thing == null));
                playerListings.RemoveAll(x => x == null || x.Product == null || x.Quantity <= 0);
                playerFreights.RemoveAll(x => x == null || x.Product == null || x.Quantity <= 0);
                playerSales.RemoveAll(x => x == null || x.Product == null);
                if (playerSales.Count > 50) playerSales.RemoveRange(0, playerSales.Count - 50);
                if (nextPlayerListingId < 1) nextPlayerListingId = 1;
                if (nextPlayerFreightId < 1) nextPlayerFreightId = 1;
                foreach (PlayerListing listing in playerListings)
                {
                    if (listing.Id >= nextPlayerListingId) nextPlayerListingId = listing.Id + 1;
                    listing.PendingQuantity = Mathf.Clamp(listing.PendingQuantity, 0, listing.Quantity);
                }
                foreach (PlayerFreight freight in playerFreights)
                    if (freight.Id >= nextPlayerFreightId) nextPlayerFreightId = freight.Id + 1;
                // 2.1.x 的旧挂单已把商品移入托管；升级到运输船机制时把托管商品放回地图。
                if (freightSystemVersion < 2) needLegacyEscrowMigration = true;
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
            if (needLegacyEscrowMigration) MigrateLegacyEscrowOnce();

            if (ticks % 250 != 0) return;
            if (day > lastPlayerBuyerDay)
            {
                lastPlayerBuyerDay = day;
                try { EvaluatePlayerBuyers(day); }
                catch (Exception ex) { Log.WarningOnce("[VTEHub] Player listing buyer evaluation failed: " + ex, 190337510); }
            }
            try { ProcessPlayerFreights(day); }
            catch (Exception ex) { Log.WarningOnce("[VTEHub] Player freight processing failed: " + ex, 190337511); }
            for (int i = orders.Count - 1; i >= 0; i--)
            {
                MarketOrder order = orders[i];
                if (order == null || day < order.deliverDay) continue;
                if (order.IsPilot)
                {
                    TryFinishPilotShipment(order);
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

        private void TryFinishPilotShipment(MarketOrder order)
        {
            WorldResourceLedger ledger = WorldResourceLedger.Instance;
            if (ledger == null || !ledger.HasSyncedCompanies || !ledger.CanFinishShipment(order)) return;
            if (order.willBeLost)
            {
                if (!Refund(order.goodsSubtotal, order.bankFactionId)) return;
            }
            else
            {
                Map target = Find.Maps.FirstOrDefault(m => m.uniqueID == order.mapId) ?? Find.AnyPlayerHomeMap;
                if (!TrySendPilotCargo(order, target)) return;
            }
            ledger.FinishShipment(order);
            orders.Remove(order);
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
            if (!WorldResourceLedger.PositiveFinite(goods) || goods > int.MaxValue / 2) return false;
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

        // -----------------------------------------------------------------
        // Player listings: daily buyer demand based on price vs. market.
        // Each listing is evaluated once per game day; the code below is the
        // single source of truth for both the simulation and the UI hints.
        // -----------------------------------------------------------------

        // Price ratio = listing price / current VTE market price.
        // At market price the daily buyer appearance chance is 50%; every 1%
        // below market adds ~1.1 percentage points, above market subtracts.
        public static float BuyerAppearanceChance(float priceRatio)
        {
            return Mathf.Clamp(0.50f + (1f - priceRatio) * 1.1f, 0.02f, 0.95f);
        }

        // Daily base demand for one buyer: cheaper goods support larger units.
        public static int PlayerBuyerMaxDemand(float marketPrice)
        {
            return Mathf.Clamp(Mathf.RoundToInt(1800f / Mathf.Max(1f, marketPrice)), 1, 30);
        }

        // A buyer who appears buys more when the listing is below market.
        public static float PlayerBuyerQuantityFactor(float priceRatio)
        {
            return Mathf.Clamp(1.45f - 0.55f * priceRatio, 0.20f, 1.50f);
        }

        // Match VTE's market price display precision (GenText.ToStringDecimalIfSmall):
        //   < 1 silver  -> 2 decimals
        //   1..10       -> 1 decimal
        //   >= 10       -> integer
        // Player listing prices are normalized to the same precision so "set to
        // market price" yields exactly 0.0% and matches what the Market Prices tab shows.
        public static float NormalizePlayerPrice(float price)
        {
            if (float.IsNaN(price) || float.IsInfinity(price) || price <= 0f) return 0f;
            if (price < 1f) return Mathf.Round(price * 100f) / 100f;
            if (price < 10f) return Mathf.Round(price * 10f) / 10f;
            return Mathf.Round(price);
        }

        public static string FormatPlayerPrice(float price)
        {
            float normalized = NormalizePlayerPrice(price);
            return normalized <= 0f ? "0" : normalized.ToStringDecimalIfSmall();
        }

        private static bool IsSellableThing(Thing thing)
        {
            return thing != null && !thing.Destroyed && thing.Spawned && thing.def != null && thing.stackCount > 0
                && thing.def.category == ThingCategory.Item && WorldResourceLedger.IsStandardProduct(thing.def);
        }

        public List<PlayerSellable> SellableInventory()
        {
            Dictionary<ThingDef, int> counts = new Dictionary<ThingDef, int>();
            Dictionary<ThingDef, int> listed = new Dictionary<ThingDef, int>();
            foreach (PlayerListing listing in playerListings)
            {
                if (listing == null || listing.Product == null || listing.Quantity <= 0) continue;
                int sum;
                listed.TryGetValue(listing.Product, out sum);
                listed[listing.Product] = sum + listing.Quantity;
            }
            foreach (Map map in Find.Maps)
            {
                if (map == null || !map.IsPlayerHome) continue;
                foreach (Thing thing in map.listerThings.AllThings)
                {
                    if (!IsSellableThing(thing)) continue;
                    int count;
                    counts.TryGetValue(thing.def, out count);
                    counts[thing.def] = count + thing.stackCount;
                }
            }
            List<PlayerSellable> result = new List<PlayerSellable>();
            foreach (KeyValuePair<ThingDef, int> pair in counts)
            {
                float price = WorldResourceLedger.PriceFor(pair.Key);
                if (!WorldResourceLedger.PositiveFinite(price)) continue;
                int sum;
                listed.TryGetValue(pair.Key, out sum);
                result.Add(new PlayerSellable
                {
                    Product = pair.Key, Count = pair.Value, Listed = sum,
                    Listable = Mathf.Max(0, pair.Value - sum), MarketPrice = price
                });
            }
            return result.OrderBy(x => x.Product.LabelCap.ToString(), StringComparer.Ordinal).ToList();
        }

        public int ListedQuantity(ThingDef product)
        {
            if (product == null) return 0;
            int total = 0;
            foreach (PlayerListing listing in playerListings)
            {
                if (listing != null && listing.Product == product && listing.Quantity > 0) total += listing.Quantity;
            }
            return total;
        }

        // 可挂数量 = 当前库存 - 已挂出但尚未成交/未释放的数量。
        // 挂单本身不扣库存，所以这里只是防止同一批货被重复挂出。
        public int ListableQuantity(ThingDef product)
        {
            if (product == null) return 0;
            return Mathf.Max(0, CountPlayerItems(product) - ListedQuantity(product));
        }

        public int CountPlayerItems(ThingDef product)
        {
            if (product == null) return 0;
            int total = 0;
            foreach (Map map in Find.Maps)
            {
                if (map == null || !map.IsPlayerHome) continue;
                foreach (Thing thing in map.listerThings.AllThings)
                {
                    if (IsSellableThing(thing) && thing.def == product) total += thing.stackCount;
                }
            }
            return total;
        }

        // 装船：把地图库存里的商品实际移入运输船货舱。只有装船成功才计入 loaded。
        private int LoadPlayerItemsToCargo(ThingDef product, int quantity, ThingOwner cargo)
        {
            if (product == null || cargo == null || quantity <= 0) return 0;
            int need = quantity;
            int loaded = 0;
            foreach (Map map in Find.Maps)
            {
                if (map == null || !map.IsPlayerHome || need <= 0) continue;
                foreach (Thing thing in map.listerThings.AllThings.ToList())
                {
                    if (need <= 0) break;
                    if (!IsSellableThing(thing) || thing.def != product) continue;
                    int take = Math.Min(need, thing.stackCount);
                    Thing part = thing.SplitOff(take);
                    if (part == null) continue;
                    bool added = false;
                    try { added = cargo.TryAdd(part, true); }
                    catch (Exception ex) { Log.Warning("[VTEHub] Could not load freight cargo: " + ex); }
                    if (added)
                    {
                        need -= take;
                        loaded += take;
                    }
                    else
                    {
                        Map home = Find.AnyPlayerHomeMap ?? map;
                        if (home != null) GenPlace.TryPlaceThing(part, DropCellFinder.TradeDropSpot(home), home, ThingPlaceMode.Near);
                    }
                }
            }
            return loaded;
        }

        private static void ReturnCargoToMap(TransportShip ship)
        {
            if (ship == null || ship.Disposed || ship.TransporterComp == null || ship.TransporterComp.innerContainer == null) return;
            Map map = Find.AnyPlayerHomeMap;
            if (map == null) return;
            ThingOwner cargo = ship.TransporterComp.innerContainer;
            foreach (Thing thing in cargo.ToList())
            {
                if (thing == null) continue;
                cargo.Remove(thing);
                GenPlace.TryPlaceThing(thing, DropCellFinder.TradeDropSpot(map), map, ThingPlaceMode.Near);
            }
        }

        private static int PlaceGoodsOnMap(ThingDef product, int quantity, Map map)
        {
            if (product == null || quantity <= 0 || map == null) return 0;
            int left = quantity;
            int placed = 0;
            int stackLimit = Mathf.Max(1, product.stackLimit);
            IntVec3 cell = DropCellFinder.TradeDropSpot(map);
            while (left > 0)
            {
                Thing thing = ThingMaker.MakeThing(product, null);
                int stack = Mathf.Min(left, stackLimit);
                thing.stackCount = stack;
                if (GenPlace.TryPlaceThing(thing, cell, map, ThingPlaceMode.Near))
                {
                    left -= stack;
                    placed += stack;
                }
                else
                {
                    Log.Warning("[VTEHub] Could not place returned goods on map: " + product.defName + " x" + left);
                    break;
                }
            }
            return placed;
        }

        public bool CreatePlayerListing(ThingDef product, int quantity, float unitPrice, Bank payoutBank, int day, out string message)
        {
            message = "VTEHub.Market.SellInvalid".Translate();
            unitPrice = NormalizePlayerPrice(unitPrice);
            if (product == null || quantity <= 0 || quantity > 9999 || unitPrice < 0.01f || unitPrice > 999999f
                || payoutBank == null || !WorldResourceLedger.IsStandardProduct(product)) return false;
            int listable = ListableQuantity(product);
            if (listable < quantity)
            {
                message = "VTEHub.Market.SellInsufficient".Translate(listable.ToString());
                return false;
            }
            PlayerListing listing = new PlayerListing
            {
                Id = nextPlayerListingId++,
                Product = product,
                Quantity = quantity,
                PendingQuantity = 0,
                ListedQuantity = quantity,
                UnitPrice = unitPrice,
                CreatedDay = day,
                PayoutBankFactionId = payoutBank.parentFaction == null ? -1 : payoutBank.parentFaction.loadID,
                PayoutBankName = payoutBank.Name
            };
            playerListings.Add(listing);
            float market = NormalizePlayerPrice(WorldResourceLedger.PriceFor(product));
            int chance = Mathf.RoundToInt(BuyerAppearanceChance(market > 0f ? unitPrice / market : 1f) * 100f);
            message = "VTEHub.Market.SellConfirm".Translate(product.LabelCap.ToString(), quantity.ToString(),
                FormatPlayerPrice(unitPrice) + " " + "VTEHub.Market.SilverUnit".Translate(), chance.ToString());
            return true;
        }

        public bool CancelPlayerListing(PlayerListing listing, out string message)
        {
            message = "VTEHub.Market.SellInvalid".Translate();
            if (listing == null || !playerListings.Contains(listing)) return false;
            if (listing.PendingQuantity > 0)
            {
                message = "VTEHub.Market.SellCancelPending".Translate(listing.PendingQuantity.ToString());
                return false;
            }
            playerListings.Remove(listing);
            message = "VTEHub.Market.SellCanceled".Translate(listing.Quantity.ToString());
            return true;
        }

        private static Bank FindBank(int bankFactionId)
        {
            if (TradingManager.Instance == null || TradingManager.Instance.banksByFaction == null) return null;
            Bank bank = null;
            if (bankFactionId >= 0)
            {
                bank = TradingManager.Instance.banksByFaction
                    .Where(x => x.Key != null && x.Key.loadID == bankFactionId)
                    .Select(x => x.Value)
                    .FirstOrDefault();
            }
            if (bank == null) bank = TradingManager.Instance.Banks.FirstOrDefault();
            return bank;
        }

        private void EvaluatePlayerBuyers(int day)
        {
            if (playerListings == null || playerListings.Count == 0) return;
            Map map = Find.AnyPlayerHomeMap;
            if (map == null) return;
            for (int i = playerListings.Count - 1; i >= 0; i--)
            {
                PlayerListing listing = playerListings[i];
                if (listing == null || listing.Product == null || listing.Quantity <= 0)
                {
                    playerListings.RemoveAt(i);
                    continue;
                }
                // A listing created today is first evaluated on the next day.
                if (listing.CreatedDay >= day) continue;
                // 已成交、正在等运输船取货的挂单不再参与当天判定。
                if (listing.PendingQuantity > 0) continue;
                int available = CountPlayerItems(listing.Product);
                if (available <= 0) continue;
                float market = NormalizePlayerPrice(WorldResourceLedger.PriceFor(listing.Product));
                if (!WorldResourceLedger.PositiveFinite(market)) continue;
                float priceRatio = listing.UnitPrice / market;
                System.Random rng = new System.Random(unchecked((int)Fnv(WorldSeed() + "|player-buyer|" + listing.Id + "|" + day)));
                if (rng.NextDouble() >= BuyerAppearanceChance(priceRatio)) continue;
                int demand = rng.Next(1, PlayerBuyerMaxDemand(market) + 1);
                int maxQty = Mathf.Min(listing.Quantity, available);
                int qty = Mathf.Clamp(Mathf.RoundToInt(demand * PlayerBuyerQuantityFactor(priceRatio)), 1, Mathf.Max(1, maxQty));
                if (qty <= 0 || qty > maxQty) continue;
                string dispatchMessage;
                if (DispatchPlayerFreight(listing, qty, market, priceRatio, map, day, out dispatchMessage))
                {
                    listing.PendingQuantity += qty;
                    Messages.Message(dispatchMessage, MessageTypeDefOf.PositiveEvent);
                    Log.Message("[VTEHub] Player buyer found: listing=" + listing.Id + " " + listing.Product.defName + " x" + qty
                                + " @ " + FormatPlayerPrice(listing.UnitPrice) + "; freight transport ship dispatched.");
                }
                else
                {
                    Messages.Message(dispatchMessage, MessageTypeDefOf.NegativeEvent);
                    Log.Warning("[VTEHub] Player buyer could not dispatch freight: " + dispatchMessage);
                }
            }
        }

        private static Faction FindCarrierFaction()
        {
            try
            {
                Faction player = Faction.OfPlayer;
                return Find.FactionManager.AllFactions
                    .Where(f => f != null && !f.IsPlayer && !f.HostileTo(player) && f.def != null
                                && f.def.humanlikeFaction && f.def.techLevel >= TechLevel.Industrial)
                    .OrderByDescending(f => f.def.techLevel)
                    .FirstOrDefault();
            }
            catch { return null; }
        }

        // 买家出现 → 派一艘原版运输船（Ship_Shuttle / TransportShip）来殖民地取货。
        // 此时商品仍在库存里；装船发射后才扣库存、记账。
        private bool DispatchPlayerFreight(PlayerListing listing, int quantity, float market, float priceRatio, Map map, int day, out string message)
        {
            message = "VTEHub.Market.FreightUnavailable".Translate(listing.Product.LabelCap.ToString(), quantity.ToString());
            TransportShipDef shipDef = DefDatabase<TransportShipDef>.GetNamedSilentFail("Ship_Shuttle");
            ThingDef shuttleThingDef = DefDatabase<ThingDef>.GetNamedSilentFail("Shuttle");
            if (shipDef == null || shuttleThingDef == null || map == null) return false;
            TransportShip ship = null;
            try
            {
                Thing shipThing = ThingMaker.MakeThing(shuttleThingDef, null);
                Faction carrier = FindCarrierFaction();
                if (carrier != null) shipThing.SetFaction(carrier);
                CompShuttle shuttleComp = shipThing.TryGetComp<CompShuttle>();
                if (shuttleComp != null)
                {
                    shuttleComp.permitShuttle = false;
                    shuttleComp.acceptColonists = false;
                    shuttleComp.acceptChildren = false;
                    shuttleComp.onlyAcceptColonists = false;
                    shuttleComp.onlyAcceptHealthy = false;
                    shuttleComp.requireAllColonistsOnMap = false;
                    shuttleComp.requiredColonistCount = 0;
                    shuttleComp.requiredPawns.Clear();
                    shuttleComp.requiredItems.Clear();
                }
                ship = TransportShipMaker.MakeTransportShip(shipDef, null, shipThing);
                ship.ArriveAt(IntVec3.Invalid, map.Parent);
            }
            catch (Exception ex)
            {
                Log.Warning("[VTEHub] Could not dispatch freight transport ship: " + ex);
                if (ship != null && !ship.Disposed)
                {
                    try { ship.Dispose(); } catch { }
                }
                return false;
            }
            PlayerFreight freight = new PlayerFreight
            {
                Id = nextPlayerFreightId++,
                ListingId = listing.Id,
                Product = listing.Product,
                Quantity = quantity,
                UnitPrice = listing.UnitPrice,
                MarketPrice = market,
                PriceRatio = priceRatio,
                PayoutBankFactionId = listing.PayoutBankFactionId,
                PayoutBankName = listing.PayoutBankName,
                CreatedDay = day,
                DispatchedTick = Find.TickManager.TicksGame,
                ShipLoadId = ship.loadID,
                Ship = ship
            };
            playerFreights.Add(freight);
            message = "VTEHub.Market.FreightDispatched".Translate(listing.Product.LabelCap.ToString(), quantity.ToString(),
                FormatPlayerPrice(listing.UnitPrice) + " " + "VTEHub.Market.SilverUnit".Translate());
            return true;
        }

        private static TransportShip ResolveFreightShip(PlayerFreight freight)
        {
            if (freight == null) return null;
            if (freight.Ship != null && !freight.Ship.Disposed) return freight.Ship;
            if (freight.ShipLoadId < 0 || Find.TransportShipManager == null) return null;
            TransportShip found = Find.TransportShipManager.AllTransportShips
                .FirstOrDefault(s => s != null && s.loadID == freight.ShipLoadId);
            if (found != null) freight.Ship = found;
            return found;
        }

        private void ReleaseFreightPending(PlayerFreight freight)
        {
            if (freight == null) return;
            PlayerListing listing = playerListings.FirstOrDefault(l => l != null && l.Id == freight.ListingId);
            if (listing != null) listing.PendingQuantity = Mathf.Max(0, listing.PendingQuantity - freight.Quantity);
        }

        private static bool LaunchFreightShip(TransportShip ship)
        {
            if (ship == null || ship.Disposed) return false;
            try
            {
                ship.ForceJob(ShipJobDefOf.FlyAway);
                // FlyAway 成功启动后会把 shipThing 从地图上消失并生成离场 Skyfaller；
                // 若船仍停留在地图上，说明起飞没有真正发生。
                return !ship.ShipExistsAndIsSpawned;
            }
            catch (Exception ex)
            {
                Log.Warning("[VTEHub] Could not launch freight transport ship: " + ex);
                return false;
            }
        }

        private void ProcessPlayerFreights(int day)
        {
            if (playerFreights == null || playerFreights.Count == 0) return;
            for (int i = playerFreights.Count - 1; i >= 0; i--)
            {
                PlayerFreight freight = playerFreights[i];
                if (freight == null || freight.Product == null || freight.Quantity <= 0)
                {
                    ReleaseFreightPending(freight);
                    playerFreights.RemoveAt(i);
                    continue;
                }
                TransportShip ship = ResolveFreightShip(freight);
                if (ship == null || ship.Disposed)
                {
                    ReleaseFreightPending(freight);
                    playerFreights.RemoveAt(i);
                    Messages.Message("VTEHub.Market.FreightLost".Translate(freight.Product.LabelCap.ToString(), freight.Quantity.ToString()),
                        MessageTypeDefOf.NegativeEvent);
                    Log.Warning("[VTEHub] Freight transport ship missing/disposed: listing=" + freight.ListingId + " "
                                + freight.Product.defName + " x" + freight.Quantity);
                    continue;
                }
                // 运输船降落后、装船前会停在地图等待（curJob 为空或 Wait 型任务）。
                if (!ship.ShipExistsAndIsSpawned || !ship.Waiting) continue;
                Log.Message("[VTEHub] Freight transport landed: listing=" + freight.ListingId + " shipLoadId=" + freight.ShipLoadId
                            + " " + freight.Product.defName + " x" + freight.Quantity + "; loading cargo...");
                try
                {
                    CompleteFreightPickup(freight, ship, day);
                }
                catch (Exception ex)
                {
                    Log.Warning("[VTEHub] Freight pickup failed: " + ex);
                    ReturnCargoToMap(ship);
                    ReleaseFreightPending(freight);
                    try { LaunchFreightShip(ship); } catch { }
                }
                playerFreights.RemoveAt(i);
            }
        }

        private void CompleteFreightPickup(PlayerFreight freight, TransportShip ship, int day)
        {
            PlayerListing listing = playerListings.FirstOrDefault(l => l != null && l.Id == freight.ListingId);
            int available = CountPlayerItems(freight.Product);
            int want = Mathf.Min(freight.Quantity, available);
            Bank bank = FindBank(freight.PayoutBankFactionId);
            string productName = freight.Product.LabelCap.ToString();
            if (bank == null || want <= 0 || (long)Math.Ceiling((double)freight.UnitPrice * want) <= 0
                || bank.DepositAmount > int.MaxValue - (long)Math.Ceiling((double)freight.UnitPrice * want))
            {
                ReleaseFreightPending(freight);
                LaunchFreightShip(ship);
                if (bank == null || want > 0)
                    Messages.Message("VTEHub.Market.FreightNoBank".Translate(productName, freight.Quantity.ToString()), MessageTypeDefOf.NegativeEvent);
                else
                    Messages.Message("VTEHub.Market.FreightShortage".Translate(productName, freight.Quantity.ToString()), MessageTypeDefOf.NegativeEvent);
                Log.Message("[VTEHub] Freight pickup aborted: listing=" + freight.ListingId + " " + freight.Product.defName
                            + " want=" + want + "/" + freight.Quantity + " bank=" + (bank == null ? "<null>" : bank.Name));
                return;
            }
            int loaded = LoadPlayerItemsToCargo(freight.Product, want, ship.TransporterComp.innerContainer);
            if (loaded <= 0)
            {
                ReleaseFreightPending(freight);
                LaunchFreightShip(ship);
                Messages.Message("VTEHub.Market.FreightShortage".Translate(productName, freight.Quantity.ToString()), MessageTypeDefOf.NegativeEvent);
                Log.Message("[VTEHub] Freight shortage at pickup: listing=" + freight.ListingId + " " + freight.Product.defName
                            + " loaded=0/" + freight.Quantity);
                return;
            }
            Log.Message("[VTEHub] Freight loaded: listing=" + freight.ListingId + " " + freight.Product.defName + " loaded=" + loaded
                        + "/" + freight.Quantity + " cargoStacks=" + ship.TransporterComp.innerContainer.Count + "; launching...");
            if (!LaunchFreightShip(ship))
            {
                ReturnCargoToMap(ship);
                ReleaseFreightPending(freight);
                Messages.Message("VTEHub.Market.FreightLaunchFailed".Translate(productName, freight.Quantity.ToString()), MessageTypeDefOf.NegativeEvent);
                Log.Warning("[VTEHub] Freight launch failed; cargo returned: " + freight.Product.defName + " x" + loaded);
                return;
            }
            int total = (int)Math.Ceiling((double)freight.UnitPrice * loaded);
            if (listing != null)
            {
                listing.PendingQuantity = Mathf.Max(0, listing.PendingQuantity - freight.Quantity);
                listing.Quantity = Mathf.Max(0, listing.Quantity - loaded);
                if (listing.Quantity <= 0) playerListings.Remove(listing);
            }
            bank.DepositAmount += total;
            if (listing != null)
            {
                listing.TotalSold += loaded;
                listing.TotalRevenue += total;
            }
            playerSales.Add(new PlayerSale
            {
                Day = day, Product = freight.Product, Quantity = loaded, UnitPrice = freight.UnitPrice,
                Total = total, MarketPrice = freight.MarketPrice, PriceRatio = freight.PriceRatio, BankName = bank.Name
            });
            if (playerSales.Count > 50) playerSales.RemoveRange(0, playerSales.Count - 50);
            if (loaded == freight.Quantity)
            {
                Messages.Message("VTEHub.Market.FreightCompleted".Translate(productName, loaded.ToString(), total.ToStringMoney(), bank.Name),
                    MessageTypeDefOf.PositiveEvent);
                Log.Message("[VTEHub] Freight completed: listing=" + freight.ListingId + " " + productName + " x" + loaded + " total=" + total + " bank=" + bank.Name);
            }
            else
            {
                Messages.Message("VTEHub.Market.FreightPartial".Translate(productName, loaded.ToString(), freight.Quantity.ToString(),
                    total.ToStringMoney(), bank.Name), MessageTypeDefOf.PositiveEvent);
                Log.Message("[VTEHub] Freight partial: listing=" + freight.ListingId + " " + productName + " loaded=" + loaded + "/" + freight.Quantity + " total=" + total + " bank=" + bank.Name);
            }
        }

        // 旧 2.1.x 存档的挂单商品在创建时已被移入托管；升级后第一次进入地图时放回库存，
        // 之后按新规则（挂单只记数量、装船才扣库存）运行。
        private void MigrateLegacyEscrowOnce()
        {
            if (playerListings == null)
            {
                freightSystemVersion = 2;
                needLegacyEscrowMigration = false;
                return;
            }
            Map map = Find.AnyPlayerHomeMap;
            if (map == null) return;
            int restored = 0;
            int migrated = 0;
            foreach (PlayerListing listing in playerListings)
            {
                if (listing == null || listing.Product == null || listing.Quantity <= 0) continue;
                restored += PlaceGoodsOnMap(listing.Product, listing.Quantity, map);
                migrated++;
            }
            freightSystemVersion = 2;
            needLegacyEscrowMigration = false;
            if (migrated > 0)
                Log.Message("[VTEHub] Migrated legacy player listings: restored " + restored + " escrowed unit(s) to map for " + migrated + " listing(s).");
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
