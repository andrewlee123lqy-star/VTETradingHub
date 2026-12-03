using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using VanillaTradingExpanded;

namespace VTEHub
{
    // 把 VTE 的银行手续费从原来的 5%~40% 压到 0%~20%：
    // 好感 -100 -> 20%，-50 -> 15%，0 -> 10%，50 -> 4%，80 及以上 -> 0%。
    [HarmonyPatch(typeof(Bank), "get_Fees")]
    public static class BankFeePatch
    {
        private static readonly float[] goodwillPoints = new float[] { -100f, -50f, 0f, 50f, 80f, 100f };
        private static readonly float[] feePoints = new float[] { 0.20f, 0.15f, 0.10f, 0.04f, 0f, 0f };

        [HarmonyPostfix]
        public static void Postfix(Bank __instance, ref float __result)
        {
            if (__instance == null || __instance.parentFaction == null) return;
            if (Faction.OfPlayer == null) return;
            __result = FeeForGoodwill(__instance.parentFaction.GoodwillWith(Faction.OfPlayer));
        }

        public static float FeeForGoodwill(float goodwill)
        {
            if (goodwill <= goodwillPoints[0]) return feePoints[0];
            for (int i = 0; i < goodwillPoints.Length - 1; i++)
            {
                if (goodwill <= goodwillPoints[i + 1])
                {
                    float t = Mathf.InverseLerp(goodwillPoints[i], goodwillPoints[i + 1], goodwill);
                    return Mathf.Lerp(feePoints[i], feePoints[i + 1], t);
                }
            }
            return 0f;
        }
    }
}
