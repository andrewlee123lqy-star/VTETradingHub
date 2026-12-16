using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using VanillaTradingExpanded;

namespace VTEHub
{
    [StaticConstructorOnStartup]
    public static class VTEHubBootstrap
    {
        static VTEHubBootstrap()
        {
            new Harmony("lqy.vte.tradinghub").PatchAll(typeof(VTEHubBootstrap).Assembly);
        }
    }

    [HarmonyPatch(typeof(Building), "GetGizmos")]
    public static class BuildingGetGizmos_Patch
    {
        // Building_TradingTerminal 自身没有覆写 GetGizmos，只能挂在基类 Building 上再按类型过滤
        [HarmonyPostfix]
        public static void GetGizmos_Postfix(Building __instance, ref IEnumerable<Gizmo> __result)
        {
            Building_TradingTerminal terminal = __instance as Building_TradingTerminal;
            if (terminal == null || !terminal.Spawned) return;
            List<Gizmo> list = __result == null ? new List<Gizmo>() : __result.ToList();
            list.Add(BuildingTradingTerminal_Patch.MakeHubGizmo(terminal));
            __result = list;
        }
    }

    [HarmonyPatch(typeof(Building_TradingTerminal))]
    public static class BuildingTradingTerminal_Patch
    {
        [HarmonyPostfix]
        [HarmonyPatch("GetFloatMenuOptions")]
        public static void GetFloatMenuOptions_Postfix(Building_TradingTerminal __instance, Pawn myPawn, ref IEnumerable<FloatMenuOption> __result)
        {
            if (__instance == null || myPawn == null || !__instance.CanUseTerminalNow) return;
            if (!myPawn.CanReach(__instance, PathEndMode.InteractionCell, Danger.Some)) return;
            List<FloatMenuOption> list = __result == null ? new List<FloatMenuOption>() : __result.ToList();
            // 无股票投资版：从终端菜单移除原版 VTE 的股票入口。
            string stockLabel = "VTE.OpenStockMarket".Translate().ToString();
            list.RemoveAll(option => option != null && option.Label == stockLabel);
            list.Insert(0, new FloatMenuOption("VTEHub.OpenHub".Translate(), delegate
            {
                OpenHub(__instance, myPawn);
            }, MenuOptionPriority.High));
            __result = list;
        }

        internal static Gizmo MakeHubGizmo(Building_TradingTerminal terminal)
        {
            Command_Action cmd = new Command_Action();
            cmd.defaultLabel = "VTEHub.OpenHub".Translate();
            cmd.defaultDesc = "VTEHub.OpenHubDesc".Translate();
            Texture2D icon = ContentFinder<Texture2D>.Get("UI/Commands/ViewArt", false);
            cmd.icon = icon == null ? BaseContent.BadTex : icon;
            cmd.action = delegate
            {
                Pawn pawn = BestNegotiator(terminal);
                if (pawn == null)
                {
                    Messages.Message("VTEHub.NoNegotiator".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }
                OpenHub(terminal, pawn);
            };
            if (!terminal.CanUseTerminalNow)
            {
                cmd.Disable("VTEHub.TerminalUnusable".Translate());
            }
            return cmd;
        }

        public static Pawn BestNegotiator(Building_TradingTerminal terminal)
        {
            if (terminal == null || terminal.Map == null) return null;
            return terminal.Map.mapPawns.FreeColonistsSpawned
                .Where(p => p.health.capacities.CapableOf(PawnCapacityDefOf.Talking))
                .Where(p => p.CanReach(terminal, PathEndMode.InteractionCell, Danger.Some))
                .OrderByDescending(p => p.skills.GetSkill(SkillDefOf.Social).Level)
                .FirstOrDefault();
        }

        public static void OpenHub(Building_TradingTerminal terminal, Pawn pawn)
        {
            if (Find.WindowStack.IsOpen<Window_TradingHub>()) return;
            Find.WindowStack.Add(new Window_TradingHub(terminal, pawn));
        }
    }

    public class Window_TradingHub : Window
    {
        private readonly Pawn negotiator;
        private readonly Building_TradingTerminal terminal;

        private int tab;
        private readonly Window_MarketPrices prices;
        private readonly Window_News news;
        private readonly Window_Contracts contracts;

        private readonly List<Faction> bankFactions;
        private int bankIndex;
        private Window_Bank bank;

        private readonly List<Company> companies;
        private int marketBankIndex;
        private int marketCompanyIndex;
        private int marketBuyQty = 1;
        private string marketQtyBuffer;
        private Vector2 marketCompanyScroll;
        private Vector2 marketListingScroll;
        private Vector2 marketOrderScroll;
        private string marketMessage;

        public Window_TradingHub(Building_TradingTerminal terminal, Pawn negotiator)
        {
            this.terminal = terminal;
            this.negotiator = negotiator;
            forcePause = true;
            doCloseX = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            prices = new Window_MarketPrices();
            news = new Window_News();
            contracts = new Window_Contracts(negotiator);
            bankFactions = TradingManager.Instance.banksByFaction.Keys.ToList();
            if (bankFactions.Count > 0) bank = new Window_Bank(negotiator, bankFactions[0]);
            companies = TradingManager.Instance.companies == null ? new List<Company>() : TradingManager.Instance.companies;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(1200f, Mathf.Min(950f, (float)UI.screenHeight)); }
        }

        public override void DoWindowContents(Rect inRect)
        {
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = true;

            string[] tabLabels = new string[]
            {
                "VTEHub.TabPrices".Translate(),
                "VTEHub.TabNews".Translate(),
                "VTEHub.TabContracts".Translate(),
                "VTEHub.TabBank".Translate(),
                "VTEHub.TabMarket".Translate()
            };

            float tabX = 0f;
            for (int i = 0; i < tabLabels.Length; i++)
            {
                Rect tabRect = new Rect(tabX, 0f, 96f, 30f);
                if (tab == i) Widgets.DrawHighlight(tabRect);
                if (Widgets.ButtonText(tabRect, tabLabels[i])) tab = i;
                tabX += 100f;
            }

            Rect content = new Rect(0f, 36f, inRect.width, inRect.height - 36f);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = true;
            GUI.color = Color.white;
            forcePause = true;
            if (tab == 0) DrawEmbedded(prices, content);
            else if (tab == 1) DrawEmbedded(news, content);
            else if (tab == 2) DrawEmbedded(contracts, content);
            else if (tab == 3) DrawBankTab(content);
            else if (tab == 4) DrawMarketTab(content);
        }

        // VTE 的窗口内部全部用 0 开始的绝对坐标，不理会传入 Rect 的 x/y。
        // 这里用 GUI.BeginGroup 平移裁剪，并按它原本的窗口宽度居中，避免盖住上方页签。
        private static void DrawEmbedded(Window window, Rect area)
        {
            if (window == null) return;
            float width = Mathf.Min(window.InitialSize.x, area.width);
            Rect outer = new Rect(area.x + (area.width - width) * 0.5f, area.y, width, area.height);
            GUI.BeginGroup(outer);
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                Text.WordWrap = true;
                GUI.color = Color.white;
                window.DoWindowContents(new Rect(0f, 0f, width, area.height));
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        private void DrawBankTab(Rect rect)
        {
            GUI.BeginGroup(rect);
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                DrawBankTabContents(new Rect(0f, 0f, rect.width, rect.height));
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        private void DrawBankTabContents(Rect rect)
        {
            if (bankFactions == null || bankFactions.Count == 0)
            {
                Widgets.Label(new Rect(0f, 0f, rect.width, 30f), "VTEHub.NoBanks".Translate());
                return;
            }

            Rect selectorRect = new Rect(0f, 0f, 420f, 28f);
            string currentName = bankFactions[bankIndex].Name;
            if (bank != null) currentName = currentName + " — " + TradingManager.Instance.banksByFaction[bankFactions[bankIndex]].Name;
            if (Widgets.ButtonText(selectorRect, "VTEHub.BankSelector".Translate() + " " + currentName))
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                for (int i = 0; i < bankFactions.Count; i++)
                {
                    int index = i;
                    Faction faction = bankFactions[i];
                    Bank b = TradingManager.Instance.banksByFaction[faction];
                    options.Add(new FloatMenuOption(faction.Name + " — " + b.Name, delegate
                    {
                        bankIndex = index;
                        bank = new Window_Bank(negotiator, faction);
                    }));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }

            Rect bankRect = new Rect(0f, 34f, rect.width, rect.height - 34f);
            if (bank != null) DrawEmbedded(bank, bankRect);
        }

        private Bank GetMarketBank()
        {
            if (bankFactions == null || bankFactions.Count == 0 || TradingManager.Instance == null) return null;
            if (marketBankIndex < 0 || marketBankIndex >= bankFactions.Count) marketBankIndex = 0;
            Bank bank;
            if (TradingManager.Instance.banksByFaction.TryGetValue(bankFactions[marketBankIndex], out bank)) return bank;
            return null;
        }

        private void DrawMarketTab(Rect rect)
        {
            GUI.BeginGroup(rect);
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                MarketplaceComponent comp = MarketplaceComponent.Instance;
                if (comp == null)
                {
                    Widgets.Label(new Rect(0f, 0f, rect.width, 30f), "VTEHub.Market.NoData".Translate());
                    return;
                }
                if (!VTEHubMod.MarketEnabled)
                {
                    Widgets.Label(new Rect(0f, 0f, rect.width, 30f), "VTEHub.Market.Disabled".Translate());
                    return;
                }
                Bank bank = GetMarketBank();
                if (bank == null)
                {
                    Widgets.Label(new Rect(0f, 0f, rect.width, 30f), "VTEHub.Market.NoBank".Translate());
                    return;
                }
                int day = Find.TickManager.TicksGame / GenDate.TicksPerDay;
                comp.EnsureListings(day);

                string bankText = bankFactions[marketBankIndex].Name + " — " + bank.Name;
                if (Widgets.ButtonText(new Rect(0f, 0f, 430f, 28f), "VTEHub.Market.Bank".Translate() + " " + bankText))
                {
                    List<FloatMenuOption> options = new List<FloatMenuOption>();
                    for (int i = 0; i < bankFactions.Count; i++)
                    {
                        int index = i;
                        Faction faction = bankFactions[i];
                        Bank b;
                        if (!TradingManager.Instance.banksByFaction.TryGetValue(faction, out b)) continue;
                        options.Add(new FloatMenuOption(faction.Name + " — " + b.Name, delegate
                        {
                            marketBankIndex = index;
                        }));
                    }
                    Find.WindowStack.Add(new FloatMenu(options));
                }
                Widgets.Label(new Rect(445f, 0f, 300f, 28f), "VTEHub.Market.Balance".Translate(bank.DepositAmount.ToStringMoney()));
                Widgets.Label(new Rect(760f, 0f, 300f, 28f),
                    "VTEHub.Market.DailySupply".Translate(day / 15 + 1));

                List<Company> list = TradingManager.Instance.companies;
                if (list == null || list.Count == 0)
                {
                    Widgets.Label(new Rect(0f, 40f, rect.width, 30f), "VTEHub.NoCompanies".Translate());
                    return;
                }
                if (marketCompanyIndex < 0 || marketCompanyIndex >= list.Count) marketCompanyIndex = 0;

                Rect listRect = new Rect(0f, 40f, 250f, rect.height - 40f);
                Widgets.DrawBoxSolid(listRect, new Color(0f, 0f, 0f, 0.18f));
                Rect listView = new Rect(0f, 0f, 238f, Mathf.Max(rect.height - 40f, list.Count * 30f));
                Widgets.BeginScrollView(new Rect(4f, 44f, 242f, rect.height - 48f), ref marketCompanyScroll, listView);
                for (int i = 0; i < list.Count; i++)
                {
                    Rect item = new Rect(0f, i * 30f, 234f, 26f);
                    if (marketCompanyIndex == i) Widgets.DrawHighlight(item);
                    if (Widgets.ButtonText(item, list[i].name)) marketCompanyIndex = i;
                }
                Widgets.EndScrollView();

                Company company = list[marketCompanyIndex];
                int etaMin, etaMax;
                comp.DeliveryRange(out etaMin, out etaMax);
                Widgets.Label(new Rect(760f, 28f, 430f, 20f),
                    "VTEHub.Market.Logistics".Translate(
                        comp.logisticsIndex.ToString("F2"),
                        (comp.ShippingRateFor(company) * 100f).ToString("F0"),
                        etaMin.ToString(),
                        etaMax.ToString()));
                Widgets.Label(new Rect(262f, 40f, 700f, 24f), company.name);
                Widgets.Label(new Rect(262f, 64f, 900f, 20f), "VTEHub.Market.ShippingHint".Translate());

                Widgets.Label(new Rect(262f, 88f, 60f, 28f), "VTEHub.Market.Quantity".Translate());
                if (Widgets.ButtonText(new Rect(324f, 88f, 34f, 28f), "-"))
                {
                    marketBuyQty = Mathf.Max(1, marketBuyQty - 1);
                    marketQtyBuffer = marketBuyQty.ToString();
                }
                if (marketQtyBuffer.NullOrEmpty()) marketQtyBuffer = marketBuyQty.ToString();
                Widgets.TextFieldNumeric<int>(new Rect(362f, 88f, 70f, 28f), ref marketBuyQty, ref marketQtyBuffer, 1, 999);
                marketBuyQty = Mathf.Clamp(marketBuyQty, 1, 999);
                if (Widgets.ButtonText(new Rect(436f, 88f, 34f, 28f), "+"))
                {
                    marketBuyQty = Mathf.Min(999, marketBuyQty + 1);
                    marketQtyBuffer = marketBuyQty.ToString();
                }

                Widgets.Label(new Rect(262f, 118f, 300f, 20f), "VTEHub.Market.Item".Translate());
                Widgets.Label(new Rect(562f, 118f, 70f, 20f), "VTEHub.Market.Stock".Translate());
                Widgets.Label(new Rect(632f, 118f, 80f, 20f), "VTEHub.Market.UnitPrice".Translate());
                Widgets.Label(new Rect(712f, 118f, 90f, 20f), "VTEHub.Market.Total".Translate());

                List<MarketListing> listings = comp.ListingsFor(company.loadID);
                Rect listingView = new Rect(0f, 0f, rect.width - 290f, Mathf.Max(380f, listings.Count * 30f + 10f));
                Widgets.BeginScrollView(new Rect(262f, 140f, rect.width - 270f, 390f), ref marketListingScroll, listingView);
                if (listings.Count == 0)
                {
                    Widgets.Label(new Rect(0f, 0f, 500f, 24f), "VTEHub.Market.NoListings".Translate());
                }
                for (int i = 0; i < listings.Count; i++)
                {
                    MarketListing listing = listings[i];
                    if (listing == null || listing.PilotProduct == null) continue;
                    float y = i * 30f;
                    Widgets.Label(new Rect(0f, y, 300f, 26f), listing.Label);
                    int stock = listing.Stock;
                    Widgets.Label(new Rect(300f, y, 60f, 26f), stock.ToString());
                    Widgets.Label(new Rect(370f, y, 80f, 26f), listing.unitPrice.ToString("F1"));

                    int qty = marketBuyQty;
                    double goods = Math.Ceiling(listing.unitPrice * (double)qty);
                    bool available = qty > 0 && qty <= stock && goods > 0 && goods <= int.MaxValue / 2;
                    int total = available ? (int)goods + comp.ShippingCost(company, (int)goods) : 0;
                    Widgets.Label(new Rect(450f, y, 100f, 26f), available ? total.ToStringMoney() : "—");

                    bool canBuy = available && bank.DepositAmount >= total;
                    string buyLabel = (stock == 0 ? "VTEHub.Industry.Stockout" : qty > stock ? "VTEHub.Industry.Limited" : "VTEHub.Market.Buy").Translate();
                    if (Widgets.ButtonText(new Rect(560f, y, 100f, 26f), buyLabel, active: canBuy) && canBuy)
                    {
                        string message;
                        if (comp.TryBuy(company, listing, qty, bank, day, out message)) marketMessage = message;
                        else if (!message.NullOrEmpty()) marketMessage = message;
                    }
                }
                Widgets.EndScrollView();

                if (!marketMessage.NullOrEmpty())
                {
                    Widgets.Label(new Rect(262f, 536f, 900f, 24f), marketMessage);
                }

                Widgets.Label(new Rect(262f, 562f, 400f, 24f), "VTEHub.Market.Orders".Translate());
                Rect orderView = new Rect(0f, 0f, rect.width - 290f, Mathf.Max(240f, comp.orders.Count * 26f + 10f));
                Widgets.BeginScrollView(new Rect(262f, 588f, rect.width - 270f, rect.height - 600f), ref marketOrderScroll, orderView);
                if (comp.orders.Count == 0)
                {
                    Widgets.Label(new Rect(0f, 0f, 500f, 24f), "VTEHub.Market.NoOrders".Translate());
                }
                for (int i = 0; i < comp.orders.Count; i++)
                {
                    MarketOrder order = comp.orders[i];
                    if (order == null || (order.IsPilot ? order.PilotProduct == null : order.thing == null)) continue;
                    int orderMinDays = Mathf.Max(0, order.deliverDayMin - day);
                    int orderMaxDays = Mathf.Max(0, order.deliverDayMax - day);
                    string label = order.IsPilot ? order.PilotProduct.LabelCap.ToString() : order.thing.LabelCap.ToString();
                    int units = order.IsPilot ? order.PilotQuantity : order.thing.stackCount;
                    string line = label + " x" + units + " — " + order.companyName;
                    Widgets.Label(new Rect(0f, i * 26f, 500f, 24f), line);
                    Widgets.Label(new Rect(500f, i * 26f, 220f, 24f),
                        orderMaxDays <= 0
                            ? "VTEHub.Market.Today".Translate()
                            : "VTEHub.Market.DaysRange".Translate(orderMinDays.ToString(), orderMaxDays.ToString()));
                }
                Widgets.EndScrollView();
            }
            finally
            {
                GUI.EndGroup();
            }
        }
    }
}
