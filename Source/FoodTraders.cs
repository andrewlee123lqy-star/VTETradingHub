using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using VanillaTradingExpanded;

namespace VTEHub
{
    // 确保老存档里也能出现金穗粮油/丰收篮这两家粮油轨道公司。
    // 新开档由 VTE 自己随机生成，这里只补齐缺失项，不重复添加。
    [HarmonyPatch(typeof(TradingManager), "FinalizeInit")]
    public static class FoodTraderBootstrap
    {
        private static readonly string[] foodTraderDefs = new string[]
        {
            "OrbitalCompany_GoldenGrain",
            "OrbitalCompany_HarvestBasket"
        };

        [HarmonyPostfix]
        public static void Postfix()
        {
            TradingManager manager = TradingManager.Instance;
            if (manager == null || manager.companies == null) return;
            if (Faction.OfPlayer == null) return;

            Faction faction = Find.FactionManager.AllFactions
                .Where(f => f != null && !f.IsPlayer && !f.Hidden && !f.HostileTo(Faction.OfPlayer))
                .FirstOrDefault();
            if (faction == null) return;

            int nextId = 0;
            for (int i = 0; i < manager.companies.Count; i++)
            {
                Company c = manager.companies[i];
                if (c != null && c.loadID >= nextId) nextId = c.loadID + 1;
            }

            for (int i = 0; i < foodTraderDefs.Length; i++)
            {
                string defName = foodTraderDefs[i];
                if (manager.companies.Any(c => c != null && c.traderKind != null && c.traderKind.defName == defName)) continue;
                TraderKindDef kind = DefDatabase<TraderKindDef>.GetNamedSilentFail(defName);
                if (kind == null) continue;
                Company company = new Company(faction, kind, nextId++);
                manager.companies.Add(company);
            }
        }
    }
}
