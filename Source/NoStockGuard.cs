using System.Linq;
using HarmonyLib;
using RimWorld;
using VanillaTradingExpanded;
using Verse;

namespace VTEHub
{
    // 无股票投资版：VTE 原生股票入口不在本模组中提供。
    // 终端菜单里的原版「打开股票市场」选项由 BuildingTradingTerminal_Patch 过滤；
    // 这里兜底拦截仍被其他入口触发的原生股票任务与旧股票结算。
    [HarmonyPatch(typeof(JobDriver_OpenStockMarket), "DoAction")]
    public static class NativeStockEntryGuardPatch
    {
        [HarmonyPrefix]
        public static bool Prefix()
        {
            Messages.Message("VTEHub.StockRemoved".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }
    }

    [HarmonyPatch(typeof(TransactionProcess), "PerformTransaction")]
    public static class LegacyStockSettlementGuardPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(TransactionProcess __instance)
        {
            if (__instance.companySharesToBuyOrSell == null
                || !__instance.companySharesToBuyOrSell.Any(pair => pair.Value != 0)) return true;
            Messages.Message("VTEHub.StockRemoved".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }
    }
}
