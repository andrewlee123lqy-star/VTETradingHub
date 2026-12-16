using System;
using System.Collections.Generic;
using RimWorld;
using VanillaTradingExpanded;
using Verse;

namespace VTEHub
{
    public struct InvestorNewsSnapshot
    {
        public double CompanyTone;
        public double SectorTone;
        public double MacroTone;
        public double GoodsTone;
        public double GoodsPricePressure;
    }

    // Converts the day's VTE/VTEHub news stream into the five news features used
    // by Stage-4 neural models.  The event stream and price impacts are the same
    // ones already created by TradingManagerDailyNewsPatch (5-10 events/day).
    public static class InvestorNewsFeatures
    {
        public static List<News> TodayNews()
        {
            List<News> result = new List<News>();
            TradingManager manager = TradingManager.Instance;
            TickManager ticks = Find.TickManager;
            if (manager == null || ticks == null) return result;
            int currentAbs = ticks.TicksAbs;
            int currentGame = ticks.TicksGame;
            int today = currentGame / 60000;
            List<News> all = manager.AllNews;
            if (all == null) return result;
            for (int i = 0; i < all.Count; i++)
            {
                News news = all[i];
                if (news == null || news.def == null) continue;
                long gameTick = (long)news.creationTick - currentAbs + currentGame;
                if (gameTick >= 0 && gameTick / 60000L == today) result.Add(news);
            }
            return result;
        }

        public static InvestorNewsSnapshot Compute(Company company, StockState state, IndustrialPlant plant, List<News> todayNews)
        {
            InvestorNewsSnapshot snapshot = new InvestorNewsSnapshot();
            snapshot.GoodsPricePressure = GoodsPricePressure(plant);
            if (company == null || state == null || todayNews == null || todayNews.Count == 0) return snapshot;
            for (int i = 0; i < todayNews.Count; i++)
            {
                News news = todayNews[i];
                if (news == null || news.def == null || news.def.Worker == null) continue;
                double impact = news.priceImpact;
                if (double.IsNaN(impact) || double.IsInfinity(impact)) continue;
                NewsWorker worker = news.def.Worker;
                if (worker is NewsWorker_SectorStockAction)
                {
                    Company anchor = news.newsContext == null ? null : news.newsContext.company;
                    if (anchor != null && NewsImpact.SectorOf(anchor) == state.sector) snapshot.SectorTone += impact;
                }
                else if (worker is NewsWorker_MacroMarketAction)
                {
                    snapshot.MacroTone += impact;
                }
                else if (worker is NewsWorker_CompanyAction)
                {
                    if (news.newsContext != null && news.newsContext.company == company) snapshot.CompanyTone += impact;
                }
                else if (worker is NewsWorker_TradeItemsImpact)
                {
                    if (plant == null || plant.Product == null) continue;
                    HashSet<ThingDef> affected = news.AffectedThingDefs();
                    if (affected != null && affected.Contains(plant.Product)) snapshot.GoodsTone += impact;
                }
            }
            return snapshot;
        }

        private static double GoodsPricePressure(IndustrialPlant plant)
        {
            if (plant == null || plant.Product == null || !(plant.ReferencePrice > 0f)) return 0d;
            float price = WorldResourceLedger.PriceFor(plant.Product);
            if (float.IsNaN(price) || float.IsInfinity(price) || price <= 0f) return 0d;
            return price / (double)plant.ReferencePrice - 1d;
        }
    }
}
