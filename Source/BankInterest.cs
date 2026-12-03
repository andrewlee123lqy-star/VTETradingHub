using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using VanillaTradingExpanded;

namespace VTEHub
{
    public class BankInterestState : IExposable
    {
        public int lastDay = -1;
        public float depositRate;     // 年化存款利率
        public float accrued;         // 不足 1 银的累计利息
        public int lastInterest;      // 昨日实际入账

        public void ExposeData()
        {
            Scribe_Values.Look(ref lastDay, "lastDay", -1);
            Scribe_Values.Look(ref depositRate, "depositRate", 0.16f);
            Scribe_Values.Look(ref accrued, "accrued", 0f);
            Scribe_Values.Look(ref lastInterest, "lastInterest", 0);
        }
    }

    public class BankInterestComponent : GameComponent
    {
        public static BankInterestComponent Instance;

        public float policyRate = 0.16f;   // 全局基准年化利率
        public int policyDay = -1;

        private Dictionary<int, BankInterestState> states = new Dictionary<int, BankInterestState>();
        private List<int> stateKeys = new List<int>();
        private List<BankInterestState> stateValues = new List<BankInterestState>();

        public BankInterestComponent()
        {
            Instance = this;
        }

        public BankInterestComponent(Game game)
        {
            Instance = this;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref policyRate, "vteHubBankPolicyRate", 0.16f);
            Scribe_Values.Look(ref policyDay, "vteHubBankPolicyDay", -1);
            Scribe_Collections.Look(ref states, "vteHubBankInterestStates", LookMode.Value, LookMode.Deep, ref stateKeys, ref stateValues);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (states == null) states = new Dictionary<int, BankInterestState>();
                Instance = this;
            }
        }

        public float PolicyRate
        {
            get { return Mathf.Clamp(policyRate, 0.04f, 0.32f); }
        }

        public BankInterestState GetState(Bank bank)
        {
            if (bank == null || bank.parentFaction == null) return null;
            int key = bank.parentFaction.loadID;
            BankInterestState state;
            if (states.TryGetValue(key, out state) && state != null)
            {
                if (state.depositRate <= 0f) state.depositRate = DepositRateFor(bank);
                return state;
            }
            state = new BankInterestState();
            state.depositRate = DepositRateFor(bank);
            states[key] = state;
            return state;
        }

        public float DepositRateFor(Bank bank)
        {
            float spread = 0f;
            if (bank != null && bank.parentFaction != null && Faction.OfPlayer != null && bank.parentFaction.HasGoodwill)
            {
                float goodwill = Mathf.InverseLerp(-100f, 100f, bank.parentFaction.PlayerGoodwill);
                spread = Mathf.Lerp(-0.015f, 0.015f, goodwill);
            }
            return Mathf.Clamp(PolicyRate + spread, 0.04f, 0.30f);
        }

        // 新贷款的最低年化利率：至少比存款高 2 个百分点，避免借低存高
        public float LoanAnnualRate(Bank bank)
        {
            float deposit = DepositRateFor(bank);
            return Mathf.Clamp(Mathf.Max(PolicyRate + 0.03f, deposit + 0.02f), 0.05f, 0.35f);
        }

        public void ApplyDaily(int day)
        {
            if (!VTEHubMod.BankInterestEnabled) return;
            TradingManager manager = TradingManager.Instance;
            if (manager == null || manager.banksByFaction == null) return;
            if (policyDay < 0) policyDay = day;
            if (day <= policyDay) return;
            policyDay = day;

            float baseRate = VTEHubMod.BankBaseRate;
            float volatility = VTEHubMod.BankRateVolatility;
            policyRate = Mathf.Clamp(
                policyRate + 0.02f * (baseRate - policyRate) + 0.003f * volatility * Rand.Gaussian(0f, 1f),
                0.06f, 0.28f);

            foreach (Bank bank in manager.banksByFaction.Values)
            {
                if (bank == null) continue;
                BankInterestState state = GetState(bank);
                if (state == null) continue;
                state.lastDay = day;
                state.depositRate = DepositRateFor(bank);

                int deposit = bank.DepositAmount;
                if (deposit <= 0)
                {
                    state.accrued = 0f;
                    state.lastInterest = 0;
                    continue;
                }

                float dailyRate = Mathf.Pow(1f + state.depositRate, 1f / 60f) - 1f;
                float total = state.accrued + deposit * dailyRate;
                int whole = Mathf.FloorToInt(total);
                state.accrued = total - whole;
                state.lastInterest = whole;
                if (whole > 0)
                {
                    bank.DepositAmount += whole;
                }
            }
        }
    }

    [HarmonyPatch(typeof(TradingManager), "GameComponentTick")]
    public static class BankInterestTickPatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            if (BankInterestComponent.Instance == null) return;
            if (Find.TickManager == null) return;
            if (Find.TickManager.TicksGame % GenDate.TicksPerDay != 0) return;
            BankInterestComponent.Instance.ApplyDaily(Find.TickManager.TicksGame / GenDate.TicksPerDay);
        }
    }

    // 新贷款按当前政策利率浮动；老贷款已经存了固定 repay 值，不受影响
    [HarmonyPatch(typeof(LoanOption), "GetRepayAmountFrom")]
    public static class LoanRatePatch
    {
        [HarmonyPostfix]
        public static void Postfix(LoanOption __instance, Bank bank, ref int __result)
        {
            if (!VTEHubMod.BankInterestEnabled) return;
            if (__instance == null || bank == null || BankInterestComponent.Instance == null) return;
            float rateValue = 1f;
            if (__instance.repayAmountPerDeposit.HasValue) rateValue = __instance.repayAmountPerDeposit.Value;
            else if (__instance.loanAmountPerDeposit.HasValue) rateValue = __instance.loanAmountPerDeposit.Value;
            int principal = __instance.GetLoanAmountFrom(bank, rateValue);
            if (principal <= 0) return;

            float termDays = __instance.loanRepayPeriodDays;
            float policyDelta = BankInterestComponent.Instance.PolicyRate - 0.16f;
            int adjusted = __result + Mathf.RoundToInt(principal * policyDelta * termDays / 60f);
            int minRepay = Mathf.CeilToInt(principal * Mathf.Pow(1f + BankInterestComponent.Instance.LoanAnnualRate(bank), termDays / 60f));
            adjusted = Mathf.Max(adjusted, minRepay);
            adjusted = Mathf.Max(adjusted, principal);
            __result = adjusted;
        }
    }

    [HarmonyPatch(typeof(Window_Bank), "DoWindowContents")]
    public static class BankWindowInterestPatch
    {
        [HarmonyPostfix]
        public static void Postfix(Window_Bank __instance, Rect inRect)
        {
            if (__instance == null) return;
            FieldInfo field = typeof(Window_Bank).GetField("bank", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field == null) return;
            Bank bank = field.GetValue(__instance) as Bank;
            if (bank == null) return;
            string text;
            if (!VTEHubMod.BankInterestEnabled)
            {
                text = "VTEHub.BankInterestDisabled".Translate();
            }
            else if (BankInterestComponent.Instance == null)
            {
                text = "VTEHub.BankInterestNoData".Translate();
            }
            else
            {
                BankInterestState state = BankInterestComponent.Instance.GetState(bank);
                if (state == null) return;
                text = "VTEHub.BankInterestLine".Translate(
                    (state.depositRate * 100f).ToString("F1"),
                    state.lastInterest.ToString());
            }
            Rect rect = new Rect(inRect.x, inRect.height - 30f, 520f, 24f);
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.75f, 0.9f, 0.75f);
            Widgets.Label(rect, text);
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
        }
    }
}
