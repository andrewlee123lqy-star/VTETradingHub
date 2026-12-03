using System;
using UnityEngine;
using Verse;

namespace VTEHub
{
    public class VTEHubSettings : ModSettings
    {
        public bool enableStockModel = true;
        public float volatilityScale = 1f;
        public float reversionStrength = 0.02f;
        public float priceLimit = 0.10f;
        public float operatingPressure = 1f;
        public bool enableBankInterest = true;
        public float bankBaseRate = 0.16f;
        public float bankRateVolatility = 1f;
        public bool enableMarketplace = true;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref enableStockModel, "enableStockModel", true);
            Scribe_Values.Look(ref volatilityScale, "volatilityScale", 1f);
            Scribe_Values.Look(ref reversionStrength, "reversionStrength", 0.02f);
            Scribe_Values.Look(ref priceLimit, "priceLimit", 0.10f);
            Scribe_Values.Look(ref operatingPressure, "operatingPressure", 1f);
            Scribe_Values.Look(ref enableBankInterest, "enableBankInterest", true);
            Scribe_Values.Look(ref bankBaseRate, "bankBaseRate", 0.16f);
            Scribe_Values.Look(ref bankRateVolatility, "bankRateVolatility", 1f);
            Scribe_Values.Look(ref enableMarketplace, "enableMarketplace", true);
        }
    }

    public class VTEHubMod : Mod
    {
        public static VTEHubSettings Settings;

        public VTEHubMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<VTEHubSettings>();
        }

        public static bool StockModelEnabled
        {
            get { return Settings == null || Settings.enableStockModel; }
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
            if (list.ButtonText("VTEHub.Settings.Reset".Translate()))
            {
                Settings.enableStockModel = true;
                Settings.volatilityScale = 1f;
                Settings.reversionStrength = 0.02f;
                Settings.priceLimit = 0.10f;
                Settings.operatingPressure = 1f;
                Settings.enableBankInterest = true;
                Settings.bankBaseRate = 0.16f;
                Settings.bankRateVolatility = 1f;
                Settings.enableMarketplace = true;
            }
            list.End();
        }
    }
}
