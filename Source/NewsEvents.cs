using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using VanillaTradingExpanded;
using Verse;
using Verse.Grammar;

namespace VTEHub
{
    // ---------------------------------------------------------------------
    // Localised text helpers. English (and any language without our keys)
    // keeps the RulePackDef text set by TradingManager.CreateNews; Chinese
    // reads VTEHub.News.<short defName> from Languages/ChineseSimplified.
    // ---------------------------------------------------------------------
    internal static class NewsText
    {
        internal static string Localize(string defName, params object[] args)
        {
            if (string.IsNullOrEmpty(defName)) return null;
            string shortName = defName.StartsWith("VTEHub_", StringComparison.Ordinal)
                ? defName.Substring("VTEHub_".Length) : defName;
            string key = "VTEHub.News." + shortName;
            string template = key.Translate().Resolve();
            string text = args != null && args.Length > 0 ? string.Format(template, args) : template;
            if (string.IsNullOrEmpty(text) || text == key) return null;
            return text;
        }

        internal static string SectorLabel(int sector)
        {
            switch ((StockSector)sector)
            {
                case StockSector.Materials: return "VTEHub.Sector.Materials".Translate();
                case StockSector.Food: return "VTEHub.Sector.Food".Translate();
                case StockSector.Arms: return "VTEHub.Sector.Arms".Translate();
                case StockSector.Apparel: return "VTEHub.Sector.Apparel".Translate();
                case StockSector.Medical: return "VTEHub.Sector.Medical".Translate();
                case StockSector.Luxury: return "VTEHub.Sector.Luxury".Translate();
                case StockSector.Contraband: return "VTEHub.Sector.Contraband".Translate();
                default: return "VTEHub.Sector.General".Translate();
            }
        }
    }

    internal static class NewsImpact
    {
        internal static int SectorOf(Company company)
        {
            if (company == null) return 0;
            StockDynamicsComponent dynamics = StockDynamicsComponent.Instance;
            if (dynamics == null) return 0;
            StockState state = dynamics.GetState(company);
            return state == null ? 0 : state.sector;
        }

        internal static void ApplyCompanyImpact(Company company, float impact)
        {
            if (company == null) return;
            if (impact >= 0f) company.currentValue *= 1f + impact;
            else company.currentValue /= 1f + Mathf.Abs(impact);
            company.currentValue = Mathf.Clamp(company.currentValue, 1f, 10000000f);
        }

        internal static IEnumerable<Company> AllCompanies()
        {
            TradingManager manager = TradingManager.Instance;
            return manager == null || manager.companies == null
                ? Enumerable.Empty<Company>() : manager.companies;
        }
    }

    // Company-specific events with optional localised text.
    public class NewsWorker_LocalizedCompanyAction : NewsWorker_CompanyAction
    {
        public override void OnCreate(News news)
        {
            if (news != null && news.newsContext != null && news.newsContext.company != null)
            {
                string text = NewsText.Localize(news.def.defName, news.newsContext.company.name);
                if (text != null) news.text = text;
            }
            base.OnCreate(news);
        }
    }

    // Sector-wide stock event. The anchor company identifies the sector and is
    // persisted in the existing serialisable NewsContext; every company in the
    // same StockSector receives the price impact.
    public class NewsWorker_SectorStockAction : NewsWorker
    {
        public override bool CanOccur()
        {
            return NewsImpact.AllCompanies().Any();
        }

        public override NewsContext GenerateContext()
        {
            List<Company> companies = NewsImpact.AllCompanies().ToList();
            return new NewsContext
            {
                company = companies.Count > 0 ? GenCollection.RandomElement(companies) : null
            };
        }

        public override GrammarRequest GetGrammarRequest(NewsContext context)
        {
            GrammarRequest request = default(GrammarRequest);
            int sector = context == null || context.company == null ? 0 : NewsImpact.SectorOf(context.company);
            request.Rules.Add(new Rule_String("SECTOR", NewsText.SectorLabel(sector)));
            return request;
        }

        public override void AffectPrices(News news)
        {
            if (news == null || news.newsContext == null || news.newsContext.company == null) return;
            int sector = NewsImpact.SectorOf(news.newsContext.company);
            foreach (Company company in NewsImpact.AllCompanies())
            {
                if (NewsImpact.SectorOf(company) == sector)
                    NewsImpact.ApplyCompanyImpact(company, news.priceImpact);
            }
        }

        public override void OnCreate(News news)
        {
            if (news == null || news.newsContext == null || news.newsContext.company == null) return;
            int sector = NewsImpact.SectorOf(news.newsContext.company);
            string text = NewsText.Localize(news.def.defName, NewsText.SectorLabel(sector));
            if (text != null) news.text = text;
            foreach (Company company in NewsImpact.AllCompanies())
            {
                if (company.playerFollowsNews && NewsImpact.SectorOf(company) == sector)
                {
                    Messages.Message(news.text, MessageTypeDefOf.SilentInput);
                    break;
                }
            }
        }
    }

    // Whole-market macro event: applies the same price impact to every listed
    // company. NewsContext.company stays null, so native "bullish/bearish"
    // filters include the item correctly.
    public class NewsWorker_MacroMarketAction : NewsWorker
    {
        public override bool CanOccur()
        {
            return NewsImpact.AllCompanies().Any();
        }

        public override NewsContext GenerateContext()
        {
            return new NewsContext();
        }

        public override GrammarRequest GetGrammarRequest(NewsContext context)
        {
            return default(GrammarRequest);
        }

        public override void AffectPrices(News news)
        {
            if (news == null) return;
            foreach (Company company in NewsImpact.AllCompanies())
                NewsImpact.ApplyCompanyImpact(company, news.priceImpact);
        }

        public override void OnCreate(News news)
        {
            string text = NewsText.Localize(news.def.defName);
            if (text != null) news.text = text;
        }
    }

    // Global commodity event: changes VTE goods prices without naming a faction
    // or settlement. Uses the native TradeItemsImpact price path.
    public class NewsWorker_GlobalTradeAction : NewsWorker_TradeItemsImpact
    {
        public override bool CanOccur()
        {
            return TradingManager.Instance != null;
        }

        public override NewsContext GenerateContext()
        {
            return new NewsContext();
        }

        public override GrammarRequest GetGrammarRequest(NewsContext context)
        {
            return default(GrammarRequest);
        }

        public override void OnCreate(News news)
        {
            string text = NewsText.Localize(news.def.defName);
            if (text != null) news.text = text;
        }
    }
}
