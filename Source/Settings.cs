using System;
using UnityEngine;
using Verse;

namespace VTEHub
{
    public class VTEHubSettings : ModSettings
    {
        public bool enableStockModel = true;
        public bool enableNeuralInvestors = true;
        public bool exportInvestorCsv = true;
        public float volatilityScale = 1f;
        public float reversionStrength = 0.02f;
        public float priceLimit = 0.10f;
        public float operatingPressure = 1f;
        public bool enableBankInterest = true;
        public float bankBaseRate = 0.16f;
        public float bankRateVolatility = 1f;
        public bool enableMarketplace = true;
        public float marketBaseShipping = 0.5f;
        public float marketLogisticsVolatility = 1f;
        public float marketLossChance = 0.05f;
        public bool enableDailyNews = true;
        public float dailyNewsImpactScale = 0.35f;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref enableStockModel, "enableStockModel", true);
            Scribe_Values.Look(ref enableNeuralInvestors, "enableNeuralInvestors", true);
            Scribe_Values.Look(ref exportInvestorCsv, "exportInvestorCsv", true);
            Scribe_Values.Look(ref volatilityScale, "volatilityScale", 1f);
            Scribe_Values.Look(ref reversionStrength, "reversionStrength", 0.02f);
            Scribe_Values.Look(ref priceLimit, "priceLimit", 0.10f);
            Scribe_Values.Look(ref operatingPressure, "operatingPressure", 1f);
            Scribe_Values.Look(ref enableBankInterest, "enableBankInterest", true);
            Scribe_Values.Look(ref bankBaseRate, "bankBaseRate", 0.16f);
            Scribe_Values.Look(ref bankRateVolatility, "bankRateVolatility", 1f);
            Scribe_Values.Look(ref enableMarketplace, "enableMarketplace", true);
            Scribe_Values.Look(ref marketBaseShipping, "marketBaseShipping", 0.5f);
            Scribe_Values.Look(ref marketLogisticsVolatility, "marketLogisticsVolatility", 1f);
            Scribe_Values.Look(ref marketLossChance, "marketLossChance", 0.05f);
            Scribe_Values.Look(ref enableDailyNews, "enableDailyNews", true);
            Scribe_Values.Look(ref dailyNewsImpactScale, "dailyNewsImpactScale", 0.35f);
        }
    }

    public class VTEHubMod : Mod
    {
        public static VTEHubSettings Settings;

        public VTEHubMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<VTEHubSettings>();
            NeuralNetModelLoader.SetRoot(content.RootDir);
        }

        public static bool StockModelEnabled
        {
            get { return Settings == null || Settings.enableStockModel; }
        }

        public static bool InvestorCsvEnabled
        {
            get { return Settings == null || Settings.exportInvestorCsv; }
        }

        public static bool NeuralInvestorsEnabled
        {
            get { return Settings == null || Settings.enableNeuralInvestors; }
        }

        public static float VolatilityScale
        {
            get { return Settings == null ? 1f : Mathf.Clamp(Settings.volatilityScale, 0.25f, 3f); }
        }

        public static float ReversionStrength
        {
            get { return Settings == null ? 0.02f : Mathf.Clamp(Settings.reversionStrength, 0f, 0.2f); }
        }

        public static float PriceLimit
        {
            get { return Settings == null ? 0.10f : Mathf.Clamp(Settings.priceLimit, 0.01f, 0.5f); }
        }

        public static float OperatingPressure
        {
            get { return Settings == null ? 1f : Mathf.Clamp(Settings.operatingPressure, 0f, 2f); }
        }

        public static bool BankInterestEnabled
        {
            get { return Settings == null || Settings.enableBankInterest; }
        }

        public static float BankBaseRate
        {
            get { return Settings == null ? 0.16f : Mathf.Clamp(Settings.bankBaseRate, 0.06f, 0.28f); }
        }

        public static float BankRateVolatility
        {
            get { return Settings == null ? 1f : Mathf.Clamp(Settings.bankRateVolatility, 0f, 2f); }
        }

        public static bool MarketEnabled
        {
            get { return Settings == null || Settings.enableMarketplace; }
        }

        public static float MarketBaseShipping
        {
            get { return Settings == null ? 0.5f : Mathf.Clamp(Settings.marketBaseShipping, 0.25f, 0.8f); }
        }

        public static float MarketLogisticsVolatility
        {
            get { return Settings == null ? 1f : Mathf.Clamp(Settings.marketLogisticsVolatility, 0f, 2f); }
        }

        public static float MarketLossChance
        {
            get { return Settings == null ? 0.05f : Mathf.Clamp(Settings.marketLossChance, 0f, 0.2f); }
        }

        public static bool DailyNewsEnabled
        {
            get { return Settings == null || Settings.enableDailyNews; }
        }

        public static float DailyNewsImpactScale
        {
            get { return Settings == null ? 0.35f : Mathf.Clamp(Settings.dailyNewsImpactScale, 0.1f, 1f); }
        }

        public override string SettingsCategory()
        {
            return "VTE 贸易中心";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard list = new Listing_Standard();
            list.Begin(inRect);
            list.CheckboxLabeled("VTEHub.Settings.EnableModel".Translate(), ref Settings.enableStockModel);
            if (Settings.enableStockModel)
            {
                list.Label("VTEHub.Settings.Volatility".Translate() + " " + Settings.volatilityScale.ToStringPercent());
                Settings.volatilityScale = list.Slider(Settings.volatilityScale, 0.25f, 3f);
                list.Label("VTEHub.Settings.Reversion".Translate() + " " + Settings.reversionStrength.ToString("0.000"));
                Settings.reversionStrength = list.Slider(Settings.reversionStrength, 0f, 0.2f);
                list.CheckboxLabeled("VTEHub.Settings.InvestorCsv".Translate(), ref Settings.exportInvestorCsv);
                list.CheckboxLabeled("VTEHub.Settings.EnableNeuralInvestors".Translate(), ref Settings.enableNeuralInvestors);
                list.Label("VTEHub.Settings.NeuralInvestorsHint".Translate());
                list.Label("VTEHub.Settings.PriceLimit".Translate() + " " + Settings.priceLimit.ToStringPercent());
                Settings.priceLimit = list.Slider(Settings.priceLimit, 0.01f, 0.5f);
                list.Label("VTEHub.Settings.OperatingPressure".Translate() + " " + Settings.operatingPressure.ToStringPercent());
                Settings.operatingPressure = list.Slider(Settings.operatingPressure, 0f, 2f);
            }
            list.GapLine();
            list.CheckboxLabeled("VTEHub.Settings.EnableBankInterest".Translate(), ref Settings.enableBankInterest);
            if (Settings.enableBankInterest)
            {
                list.Label("VTEHub.Settings.BankBaseRate".Translate() + " " + Settings.bankBaseRate.ToStringPercent());
                Settings.bankBaseRate = list.Slider(Settings.bankBaseRate, 0.06f, 0.28f);
                list.Label("VTEHub.Settings.BankRateVolatility".Translate() + " " + Settings.bankRateVolatility.ToStringPercent());
                Settings.bankRateVolatility = list.Slider(Settings.bankRateVolatility, 0f, 2f);
            }
            list.GapLine();
            list.CheckboxLabeled("VTEHub.Settings.EnableMarketplace".Translate(), ref Settings.enableMarketplace);
            if (Settings.enableMarketplace)
            {
                list.Label("VTEHub.Settings.MarketBaseShipping".Translate() + " " + Settings.marketBaseShipping.ToStringPercent());
                Settings.marketBaseShipping = list.Slider(Settings.marketBaseShipping, 0.25f, 0.8f);
                list.Label("VTEHub.Settings.MarketLogisticsVolatility".Translate() + " " + Settings.marketLogisticsVolatility.ToStringPercent());
                Settings.marketLogisticsVolatility = list.Slider(Settings.marketLogisticsVolatility, 0f, 2f);
                list.Label("VTEHub.Settings.MarketLossChance".Translate() + " " + Settings.marketLossChance.ToStringPercent());
                Settings.marketLossChance = list.Slider(Settings.marketLossChance, 0f, 0.2f);
            }
            list.GapLine();
            list.CheckboxLabeled("VTEHub.Settings.EnableDailyNews".Translate(), ref Settings.enableDailyNews);
            if (Settings.enableDailyNews)
            {
                list.Label("VTEHub.Settings.DailyNewsImpactScale".Translate() + " " + Settings.dailyNewsImpactScale.ToStringPercent());
                Settings.dailyNewsImpactScale = list.Slider(Settings.dailyNewsImpactScale, 0.1f, 1f);
            }
            if (list.ButtonText("VTEHub.Settings.Reset".Translate()))
            {
                Settings.enableStockModel = true;
                Settings.enableNeuralInvestors = true;
                Settings.exportInvestorCsv = true;
                Settings.volatilityScale = 1f;
                Settings.reversionStrength = 0.02f;
                Settings.priceLimit = 0.10f;
                Settings.operatingPressure = 1f;
                Settings.enableBankInterest = true;
                Settings.bankBaseRate = 0.16f;
                Settings.bankRateVolatility = 1f;
                Settings.enableMarketplace = true;
                Settings.marketBaseShipping = 0.5f;
                Settings.marketLogisticsVolatility = 1f;
                Settings.marketLossChance = 0.05f;
                Settings.enableDailyNews = true;
                Settings.dailyNewsImpactScale = 0.35f;
            }
            list.End();
        }
    }
}
