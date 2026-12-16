using System;
using VanillaTradingExpanded;
using Verse;
using Verse.Grammar;

namespace VTEHub
{
    // Localised text helper. English (and any language without our keys) keeps
    // the RulePackDef text set by TradingManager.CreateNews; Chinese reads
    // VTEHub.News.<short defName> from Languages/ChineseSimplified.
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
    }

    // 无股票投资版只保留商品/贸易类新闻：全球商品事件沿用 VTE 原生的
    // TradeItemsImpact 价格路径，影响 VTE 商品价格与商城供货成本。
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
