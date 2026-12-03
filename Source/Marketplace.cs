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
        public int mapId;
        public int paid;

        public void ExposeData()
        {
            Scribe_Values.Look(ref companyName, "companyName");
            Scribe_Deep.Look(ref thing, "thing");
            Scribe_Values.Look(ref deliverDay, "deliverDay", 0);
            Scribe_Values.Look(ref mapId, "mapId", -1);
            Scribe_Values.Look(ref paid, "paid", 0);
        }
    }

    public class MarketplaceComponent : GameComponent
    {
        public static MarketplaceComponent Instance;

        public int lastRefreshDay = -1;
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
            Scribe_Collections.Look(ref listings, "vteHubMarketListings", LookMode.Deep);
            Scribe_Collections.Look(ref orders, "vteHubMarketOrders", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (listings == null) listings = new List<MarketListing>();
                if (orders == null) orders = new List<MarketOrder>();
                listings.RemoveAll(x => x == null || x.thing == null);
                orders.RemoveAll(x => x == null || x.thing == null);
                Instance = this;
            }
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();
            if (Find.TickManager == null) return;
            int ticks = Find.TickManager.TicksGame;
            int day = ticks / GenDate.TicksPerDay;

            if (ticks % GenDate.TicksPerDay == 0 && day / 15 != lastRefreshDay)
            {
                EnsureListings(day);
            }

            if (ticks % 250 != 0) return;
            for (int i = orders.Count - 1; i >= 0; i--)
            {
                MarketOrder order = orders[i];
                if (order == null || order.thing == null || day < order.deliverDay) continue;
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

        public void EnsureListings(int day)
        {
            int period = day / 15;
            if (lastRefreshDay == period) return;
            Map map = Find.AnyPlayerHomeMap;
            TradingManager manager = TradingManager.Instance;
            if (map == null || manager == null || manager.companies == null) return;

            listings.Clear();
            for (int c = 0; c < manager.companies.Count; c++)
            {
                Company company = manager.companies[c];
                if (company == null || company.traderKind == null) continue;
                if (company.faction != null && Faction.OfPlayer != null && company.faction.HostileTo(Faction.OfPlayer)) continue;
                int added = 0;
                // 固定种子只影响挂单生成，不扰动全局 Rand
                Rand.PushState(unchecked((int)Fnv("market|" + period + "|" + company.loadID)));
                try
                {
                    for (int g = 0; g < company.traderKind.stockGenerators.Count && added < 12; g++)
                    {
                        StockGenerator generator = company.traderKind.stockGenerators[g];
                        if (generator == null) continue;
                        IEnumerable<Thing> generated = generator.GenerateThings(map.Tile, company.faction);
                        if (generated == null) continue;
                        foreach (Thing thing in generated)
                        {
                            if (added >= 12) break;
                            if (!IsSellable(company, thing)) continue;
                            float price = UnitPrice(thing);
                            if (price <= 0.01f) continue;
                            listings.Add(new MarketListing
                            {
                                companyId = company.loadID,
                                companyName = company.name,
                                thing = thing,
                                unitPrice = price
                            });
                            added++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("VTEHub marketplace stock generation failed for " + company.name + ": " + ex);
                }
                finally
                {
                    Rand.PopState();
                }
            }
            lastRefreshDay = period;
        }

        private static bool IsSellable(Company company, Thing thing)
        {
            if (thing == null || thing.def == null || thing.stackCount <= 0) return false;
            if (thing.def.category != ThingCategory.Item) return false;
            if (thing.def == ThingDefOf.Silver) return false;
            if (thing is Corpse) return false;
            if (thing.def.tradeability == Tradeability.None) return false;
            if (thing.def.BaseMarketValue <= 0.01f) return false;
            try
            {
                return company.traderKind.WillTrade(thing.def);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static float UnitPrice(Thing thing)
        {
            if (thing == null || thing.def == null) return 0f;
            float price = thing.MarketValue;
            float baseValue = thing.def.GetStatValueAbstract(StatDefOf.MarketValue);
            float current;
            if (baseValue > 0.01f && TradingManager.Instance != null
                && TradingManager.Instance.TryGetModifiedPriceFor(thing.def, out current) && current > 0.01f)
            {
                price *= current / baseValue;
            }
            return Mathf.Max(0.01f, price);
        }

        public List<MarketListing> ListingsFor(int companyId)
        {
            List<MarketListing> result = new List<MarketListing>();
            for (int i = 0; i < listings.Count; i++)
            {
                if (listings[i] != null && listings[i].companyId == companyId && listings[i].thing != null)
                {
                    result.Add(listings[i]);
                }
            }
            return result;
        }

        public bool TryBuy(Company company, MarketListing listing, int qty, Bank bank, int day, out string message)
        {
            message = null;
            if (company == null || listing == null || listing.thing == null || bank == null) return false;
            if (qty <= 0) qty = 1;
            if (qty > listing.thing.stackCount) qty = listing.thing.stackCount;
            if (qty <= 0) return false;

            int subtotal = Mathf.CeilToInt(listing.unitPrice * qty);
            int shipping = Mathf.Max(100, Mathf.CeilToInt(subtotal * 0.5f));
            int total = subtotal + shipping;
            if (bank.DepositAmount < total)
            {
                message = "VTEHub.Market.NotEnoughSilver".Translate();
                return false;
            }

            Thing purchased = listing.thing.SplitOff(qty);
            if (purchased == null)
            {
                message = "VTEHub.Market.Failed".Translate();
                return false;
            }

            bank.DepositAmount -= total;
            Map map = Find.AnyPlayerHomeMap;
            orders.Add(new MarketOrder
            {
                companyName = listing.companyName,
                thing = purchased,
                deliverDay = day + 2,
                mapId = map == null ? -1 : map.uniqueID,
                paid = total
            });
            if (listing.thing.stackCount <= 0) listings.Remove(listing);
            message = "VTEHub.Market.Ordered".Translate(purchased.LabelCap, qty, total.ToStringMoney(), (day + 2).ToString());
            return true;
        }

        public int DaysUntilRefresh(int day)
        {
            int next = (day / 15 + 1) * 15;
            return Mathf.Max(0, next - day);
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
