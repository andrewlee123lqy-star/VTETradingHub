using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using VanillaTradingExpanded;
using Verse;

namespace VTEHub
{
    // Replaces VTE's low-frequency random news MTB with a deterministic daily
    // batch of 5..10 commodity/trade events. The native per-tick MTB roll is suppressed only
    // for the duration of TradingManager.GameComponentTick by temporarily
    // setting newsSpawnRate to +Infinity (Rand.MTBEventOccurs returns false),
    // then restoring the user's VTE setting before this mod generates the day's
    // batch. Other mods may still call CreateNews/RegisterNews normally.
    [HarmonyPatch(typeof(TradingManager), "GameComponentTick")]
    public static class TradingManagerDailyNewsPatch
    {
        internal const int MinNewsPerDay = 5;
        internal const int MaxNewsPerDay = 10;

        private static bool suppressedNativeRoll;
        private static float savedNativeRate;
        private static int lastEnsuredDay = -1;
        private static int lastAttemptDay = -1;
        private static int lastAttemptTick = -100000;
        private static TradingManager lastManager;

        [HarmonyPrefix]
        public static void Prefix()
        {
            suppressedNativeRoll = false;
            if (!VTEHubMod.DailyNewsEnabled) return;
            Settings settings = VanillaTradingExpandedMod.settings;
            if (settings == null) return;
            savedNativeRate = settings.newsSpawnRate;
            // MTBEventOccurs returns false for positive infinity, so the native
            // random roll cannot add an extra event outside the daily 5..10.
            settings.newsSpawnRate = float.PositiveInfinity;
            suppressedNativeRoll = true;
        }

        [HarmonyPostfix]
        public static void Postfix(TradingManager __instance)
        {
            RestoreNativeRate();
            if (!VTEHubMod.DailyNewsEnabled || __instance == null) return;
            try
            {
                if (!ReferenceEquals(lastManager, __instance))
                {
                    lastManager = __instance;
                    lastEnsuredDay = -1;
                    lastAttemptDay = -1;
                }
                EnsureDailyNews(__instance);
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[VTEHub] Daily news batch failed: " + ex, 190337412);
            }
        }

        [HarmonyFinalizer]
        public static Exception Finalizer(Exception __exception)
        {
            RestoreNativeRate();
            return __exception;
        }

        private static void RestoreNativeRate()
        {
            if (!suppressedNativeRoll) return;
            Settings settings = VanillaTradingExpandedMod.settings;
            if (settings != null) settings.newsSpawnRate = savedNativeRate;
            suppressedNativeRoll = false;
        }

        internal static int DailyTarget(int day)
        {
            // Stable per save-day without depending on game RNG or load order.
            unchecked
            {
                uint hash = (uint)day * 2654435761u + 0x9E3779B9u;
                hash ^= hash >> 15;
                hash *= 0x2C1B3C6Du;
                hash ^= hash >> 12;
                return MinNewsPerDay + (int)(hash % (uint)(MaxNewsPerDay - MinNewsPerDay + 1));
            }
        }

        private static int GameDayOfNews(News news, int currentAbsTick, int currentGameTick)
        {
            if (news == null) return -1;
            long gameTick = (long)news.creationTick - currentAbsTick + currentGameTick;
            return gameTick < 0 ? -1 : (int)(gameTick / 60000L);
        }

        private static void EnsureDailyNews(TradingManager manager)
        {
            TickManager tickManager = Find.TickManager;
            if (tickManager == null || manager.AllNews == null) return;
            int currentAbsTick = tickManager.TicksAbs;
            int currentGameTick = tickManager.TicksGame;
            int today = currentGameTick / 60000;
            if (today == lastEnsuredDay) return;
            // If startup has no companies/world yet, retry at most once per second.
            if (today == lastAttemptDay && currentGameTick - lastAttemptTick < 60) return;
            lastAttemptDay = today;
            lastAttemptTick = currentGameTick;

            List<News> todaysNews = manager.AllNews
                .Where(n => n != null && n.def != null)
                .Where(n => GameDayOfNews(n, currentAbsTick, currentGameTick) == today)
                .ToList();
            int already = todaysNews.Count;
            int target = DailyTarget(today);
            if (already >= target)
            {
                // Preserve existing news (including other mods' events) and never
                // add more when the day is already at/above its target.
                lastEnsuredDay = today;
                return;
            }

            HashSet<string> used = new HashSet<string>(
                todaysNews.Where(n => n.def != null).Select(n => n.def.defName));
            HashSet<string> blocked = new HashSet<string>();
            int toSpawn = target - already;
            int spawned = 0;
            int attempts = 0;
            while (spawned < toSpawn && attempts < toSpawn * 5 + 5)
            {
                attempts++;
                List<NewsDef> candidates = DefDatabase<NewsDef>.AllDefs
                    .Where(def => def != null && def.commonality > 0f
                                  && !used.Contains(def.defName) && !blocked.Contains(def.defName)
                                  && IsCommodityNews(def)
                                  && CanOccurSafely(def))
                    .ToList();
                if (candidates.Count == 0) break;
                NewsDef chosen = GenCollection.RandomElementByWeight(candidates, def => def.commonality);
                if (chosen == null) break;
                try
                {
                    News news = manager.CreateNews(chosen);
                    if (news == null || news.def == null)
                    {
                        blocked.Add(chosen.defName);
                        continue;
                    }
                    // Many more events per day than native MTB: scale each event's
                    // impact (default 35%) so total daily price pressure stays sane.
                    news.priceImpact *= VTEHubMod.DailyNewsImpactScale;
                    manager.RegisterNews(news);
                    used.Add(chosen.defName);
                    spawned++;
                }
                catch (Exception ex)
                {
                    blocked.Add(chosen.defName);
                    Log.WarningOnce("[VTEHub] Could not create daily news " + chosen.defName + ": " + ex.Message, 190337413);
                }
            }
            if (spawned > 0)
            {
                Log.Message("[VTEHub] Daily news: spawned " + spawned + " event(s); today "
                            + (already + spawned) + "/" + target + ".");
            }
            // Retry next tick only if the day still has fewer than the 5-event floor
            // and a startup dependency (e.g. companies) was not ready yet.
            if (already + spawned >= MinNewsPerDay || already >= MinNewsPerDay)
                lastEnsuredDay = today;
        }

        private static bool CanOccurSafely(NewsDef def)
        {
            try
            {
                return def.CanOccur;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // 无股票投资版不再生成公司/板块/宏观股价新闻，只保留会作用于 VTE
        // 商品价格和商城供货成本的 faction/settlement/global commodity 事件。
        private static bool IsCommodityNews(NewsDef def)
        {
            return def != null && def.Worker is NewsWorker_TradeItemsImpact;
        }
    }
}
