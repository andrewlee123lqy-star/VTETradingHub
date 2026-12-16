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
        private int companyIndex;
        private int candleSpan = 1;
        private readonly bool stocksOnly;
        private Vector2 companyScroll;

        private int marketBankIndex;
        private int marketCompanyIndex;
        private int marketBuyQty = 1;
        private string marketQtyBuffer;
        private Vector2 marketCompanyScroll;
        private Vector2 marketListingScroll;
        private Vector2 marketOrderScroll;
        private string marketMessage;

        private int stockBankIndex;
        private int stockQty = 1;
        private string stockQtyBuffer;
        private string stockMessage;
        private int stockSubView;
        private Vector2 stockHoldingsScroll;
        private Vector2 investorScroll;

        internal static void OpenStocks(Building_TradingTerminal terminal, Pawn negotiator)
        {
            Window_TradingHub hub = Find.WindowStack.WindowOfType<Window_TradingHub>();
            if (hub != null)
            {
                hub.tab = 2;
                hub.stockSubView = 0;
                hub.forcePause = false;
                return;
            }
            Find.WindowStack.Add(new Window_TradingHub(terminal, negotiator, true));
        }

        public Window_TradingHub(Building_TradingTerminal terminal, Pawn negotiator) : this(terminal, negotiator, false) { }

        private Window_TradingHub(Building_TradingTerminal terminal, Pawn negotiator, bool stocksOnly)
        {
            this.terminal = terminal;
            this.negotiator = negotiator;
            this.stocksOnly = stocksOnly;
            forcePause = !stocksOnly;
            doCloseX = stocksOnly;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;

            if (!stocksOnly)
            {
                prices = new Window_MarketPrices();
                news = new Window_News();
                contracts = new Window_Contracts(negotiator);
            }

            bankFactions = TradingManager.Instance.banksByFaction.Keys.ToList();
            if (!stocksOnly && bankFactions.Count > 0)
            {
                bank = new Window_Bank(negotiator, bankFactions[0]);
            }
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

            if (stocksOnly)
            {
                DrawCandlesTab(inRect);
                return;
            }

            string[] tabLabels = new string[]
            {
                "VTEHub.TabPrices".Translate(),
                "VTEHub.TabNews".Translate(),
                "VTEHub.TabStocksKline".Translate(),
                "VTEHub.TabContracts".Translate(),
                "VTEHub.TabBank".Translate(),
                "VTEHub.TabMarket".Translate(),
                "VTEHub.TabInvestors".Translate()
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
            forcePause = tab != 2;
            if (tab == 0) DrawEmbedded(prices, content);
            else if (tab == 1) DrawEmbedded(news, content);
            else if (tab == 2) DrawCandlesTab(content);
            else if (tab == 3) DrawEmbedded(contracts, content);
            else if (tab == 4) DrawBankTab(content);
            else if (tab == 5) DrawMarketTab(content);
            else if (tab == 6) DrawInvestorsTab(content);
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

        // Stage-4 investor board: grouped by style, compact metrics only, so 30
        // models do not flood the player's accounting view with raw trade logs.
        private void DrawInvestorsTab(Rect rect)
        {
            GUI.BeginGroup(rect);
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                Text.WordWrap = true;
                GUI.color = Color.white;
                AIInvestorComponent investors = Current.Game.GetComponent<AIInvestorComponent>();
                if (investors == null)
                {
                    Widgets.Label(new Rect(0f, 0f, rect.width, 28f), "VTEHub.Investors.NoData".Translate());
                    return;
                }
                List<AIInvestorAccount> accounts = investors.Accounts;
                List<AIInvestorAccount> modelAccounts = accounts.Where(a => a != null && !string.IsNullOrEmpty(a.ModelId)).ToList();
                List<AIInvestorAccount> ruleAccounts = accounts.Where(a => a != null && string.IsNullOrEmpty(a.ModelId) && a.StrategyId == "rule-value").ToList();
                float top = 0f;
                Widgets.Label(new Rect(0f, top, rect.width, 28f),
                    "VTEHub.Investors.Title".Translate(modelAccounts.Count, NeuralNetModelLoader.Styles.Count, ruleAccounts.Count));
                top += 28f;
                Widgets.Label(new Rect(0f, top, rect.width, 22f),
                    "VTEHub.Investors.Summary".Translate(
                        investors.LastSettledDay < 0 ? "-" : investors.LastSettledDay.ToString(),
                        VTEHubMod.NeuralInvestorsEnabled ? "ON" : "OFF"));
                top += 24f;
                if (!VTEHubMod.NeuralInvestorsEnabled)
                {
                    GUI.color = new Color(0.95f, 0.72f, 0.35f);
                    Widgets.Label(new Rect(0f, top, rect.width, 22f), "VTEHub.Investors.Disabled".Translate());
                    GUI.color = Color.white;
                    top += 24f;
                }
                if (VTEHubMod.NeuralInvestorsEnabled && NeuralNetModelLoader.Models.Count == 0)
                {
                    GUI.color = new Color(0.95f, 0.55f, 0.45f);
                    Widgets.Label(new Rect(0f, top, rect.width, 22f), "VTEHub.Investors.NoModels".Translate());
                    GUI.color = Color.white;
                    top += 24f;
                }
                Widgets.Label(new Rect(0f, top, rect.width, 20f), "VTEHub.Investors.Hint".Translate());
                top += 26f;
                if (modelAccounts.Count == 0 && ruleAccounts.Count == 0)
                {
                    Widgets.Label(new Rect(0f, top, rect.width, 28f), "VTEHub.Investors.NoData".Translate());
                    return;
                }

                List<NeuralStyleInfo> groups = new List<NeuralStyleInfo>(NeuralNetModelLoader.Styles);
                foreach (AIInvestorAccount account in modelAccounts)
                {
                    if (groups.Any(g => g.StyleId == account.StyleId)) continue;
                    groups.Add(new NeuralStyleInfo { StyleId = account.StyleId, StyleLabel = account.StyleLabel, ModelCount = 0 });
                }
                float rowHeight = 24f;
                float totalHeight = 8f;
                foreach (NeuralStyleInfo group in groups)
                {
                    int count = modelAccounts.Count(a => a.StyleId == group.StyleId);
                    if (count > 0) totalHeight += rowHeight * (count + 1);
                }
                if (ruleAccounts.Count > 0) totalHeight += rowHeight * (ruleAccounts.Count + 1);

                Widgets.Label(new Rect(8f, top, 250f, 20f), "VTEHub.Investors.ColName".Translate());
                Widgets.Label(new Rect(270f, top, 110f, 20f), "VTEHub.Investors.ColEquity".Translate());
                Widgets.Label(new Rect(390f, top, 90f, 20f), "VTEHub.Investors.ColReturn".Translate());
                Widgets.Label(new Rect(490f, top, 100f, 20f), "VTEHub.Investors.ColDrawdown".Translate());
                Widgets.Label(new Rect(600f, top, 70f, 20f), "VTEHub.Investors.ColTrades".Translate());
                Widgets.Label(new Rect(680f, top, 90f, 20f), "VTEHub.Investors.ColCash".Translate());
                Widgets.Label(new Rect(780f, top, 160f, 20f), "VTEHub.Investors.ColStatus".Translate());
                top += 24f;
                Rect view = new Rect(0f, top, rect.width - 18f, Mathf.Max(80f, rect.height - top - 4f));
                Rect content = new Rect(0f, 0f, view.width - 18f, Mathf.Max(totalHeight, view.height));
                Widgets.BeginScrollView(view, ref investorScroll, content);
                float y = 4f;
                foreach (NeuralStyleInfo group in groups)
                {
                    List<AIInvestorAccount> list = modelAccounts.Where(a => a.StyleId == group.StyleId)
                        .OrderByDescending(a => a.Equity).ThenBy(a => a.Name, StringComparer.Ordinal).ToList();
                    if (list.Count == 0) continue;
                    double avgReturn = list.Average(a => a.Equity / AIInvestorAccount.StartingCash - 1d);
                    double avgDrawdown = list.Average(a => a.MaxDrawdown);
                    int totalTrades = list.Sum(a => a.TradeCount);
                    Widgets.DrawBoxSolid(new Rect(0f, y, content.width, rowHeight - 2f), new Color(1f, 1f, 1f, 0.07f));
                    GUI.color = new Color(0.96f, 0.84f, 0.48f);
                    Widgets.Label(new Rect(8f, y, content.width - 16f, rowHeight),
                        "VTEHub.Investors.GroupSummary".Translate(
                            string.IsNullOrEmpty(group.StyleLabel) ? group.StyleId : group.StyleLabel,
                            list.Count.ToString(),
                            (avgReturn * 100d).ToString("+0.0;-0.0;0.0") + "%",
                            (avgDrawdown * 100d).ToString("0.0") + "%",
                            totalTrades.ToString()));
                    GUI.color = Color.white;
                    y += rowHeight;
                    foreach (AIInvestorAccount account in list)
                    {
                        NeuralModelInfo info = NeuralNetModelLoader.Find(account.ModelId);
                        bool fallback = info == null || !info.Valid;
                        bool recommended = !string.IsNullOrEmpty(NeuralNetModelLoader.RecommendedModelId)
                            && NeuralNetModelLoader.RecommendedModelId == account.ModelId;
                        DrawInvestorRow(account, y, recommended, fallback, rowHeight);
                        y += rowHeight;
                    }
                }
                if (ruleAccounts.Count > 0)
                {
                    Widgets.DrawBoxSolid(new Rect(0f, y, content.width, rowHeight - 2f), new Color(1f, 1f, 1f, 0.07f));
                    GUI.color = new Color(0.72f, 0.80f, 0.90f);
                    Widgets.Label(new Rect(8f, y, content.width - 16f, rowHeight), "VTEHub.Investors.RuleGroup".Translate(ruleAccounts.Count.ToString()));
                    GUI.color = Color.white;
                    y += rowHeight;
                    foreach (AIInvestorAccount account in ruleAccounts.OrderByDescending(a => a.Equity).ThenBy(a => a.InvestorId, StringComparer.Ordinal))
                    {
                        DrawInvestorRow(account, y, false, false, rowHeight);
                        y += rowHeight;
                    }
                }
                Widgets.EndScrollView();
            }
            finally
            {
                GUI.color = Color.white;
                GUI.EndGroup();
            }
        }

        private static void DrawInvestorRow(AIInvestorAccount account, float y, bool recommended, bool fallback, float rowHeight)
        {
            double equity = account.Equity;
            double ret = equity / AIInvestorAccount.StartingCash - 1d;
            double cashRatio = equity > 0d ? account.Cash / equity : 0d;
            string name = (recommended ? "★ " : "") + (string.IsNullOrEmpty(account.Name) ? account.InvestorId : account.Name);
            float x = 8f;
            if (!string.IsNullOrEmpty(account.ModelId))
            {
                Widgets.Label(new Rect(x, y, 250f, rowHeight), name);
                Widgets.Label(new Rect(270f, y, 110f, rowHeight), ((float)equity).ToStringMoney());
                GUI.color = ret >= 0d ? new Color(0.45f, 0.85f, 0.45f) : new Color(0.9f, 0.4f, 0.35f);
                Widgets.Label(new Rect(390f, y, 90f, rowHeight), (ret * 100d).ToString("+0.0;-0.0;0.0") + "%");
                GUI.color = new Color(0.95f, 0.72f, 0.35f);
                Widgets.Label(new Rect(490f, y, 100f, rowHeight), (account.MaxDrawdown * 100d).ToString("0.0") + "%");
                GUI.color = Color.white;
                Widgets.Label(new Rect(600f, y, 70f, rowHeight), account.TradeCount.ToString());
                Widgets.Label(new Rect(680f, y, 90f, rowHeight), (cashRatio * 100d).ToString("0.0") + "%");
                GUI.color = fallback ? new Color(0.95f, 0.55f, 0.45f) : new Color(0.55f, 0.85f, 0.55f);
                Widgets.Label(new Rect(780f, y, 160f, rowHeight), fallback ? "VTEHub.Investors.Fallback".Translate() : "VTEHub.Investors.Ready".Translate());
                GUI.color = Color.white;
            }
            else
            {
                Widgets.Label(new Rect(x, y, 250f, rowHeight), name);
                Widgets.Label(new Rect(270f, y, 110f, rowHeight), ((float)equity).ToStringMoney());
                GUI.color = ret >= 0d ? new Color(0.45f, 0.85f, 0.45f) : new Color(0.9f, 0.4f, 0.35f);
                Widgets.Label(new Rect(390f, y, 90f, rowHeight), (ret * 100d).ToString("+0.0;-0.0;0.0") + "%");
                GUI.color = new Color(0.95f, 0.72f, 0.35f);
                Widgets.Label(new Rect(490f, y, 100f, rowHeight), (account.MaxDrawdown * 100d).ToString("0.0") + "%");
                GUI.color = Color.white;
                Widgets.Label(new Rect(600f, y, 70f, rowHeight), account.TradeCount.ToString());
                Widgets.Label(new Rect(680f, y, 90f, rowHeight), (cashRatio * 100d).ToString("0.0") + "%");
                GUI.color = new Color(0.72f, 0.80f, 0.90f);
                Widgets.Label(new Rect(780f, y, 160f, rowHeight), "VTEHub.Investors.RuleStatus".Translate());
                GUI.color = Color.white;
            }
        }

        private void DrawCandlesTab(Rect rect)
        {
            GUI.BeginGroup(rect);
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                DrawCandlesTabContents(new Rect(0f, 0f, rect.width, rect.height));
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        private Bank GetStockBank()
        {
            if (bankFactions == null || bankFactions.Count == 0 || TradingManager.Instance == null) return null;
            if (stockBankIndex < 0 || stockBankIndex >= bankFactions.Count) stockBankIndex = 0;
            Bank bank;
            if (TradingManager.Instance.banksByFaction.TryGetValue(bankFactions[stockBankIndex], out bank)) return bank;
            return null;
        }

        private void DrawCandlesTabContents(Rect rect)
        {
            if (companies == null || companies.Count == 0)
            {
                Widgets.Label(new Rect(0f, 0f, rect.width, 30f), "VTEHub.NoCompanies".Translate());
                return;
            }

            if (stockSubView == 0) Widgets.DrawHighlight(new Rect(0f, 0f, 90f, 30f));
            else Widgets.DrawHighlight(new Rect(95f, 0f, 120f, 30f));
            if (Widgets.ButtonText(new Rect(0f, 0f, 90f, 30f), "VTEHub.Stock.ViewTrade".Translate())) stockSubView = 0;
            if (Widgets.ButtonText(new Rect(95f, 0f, 120f, 30f), "VTEHub.Stock.ViewHoldings".Translate())) stockSubView = 1;

            Rect body = new Rect(0f, 36f, rect.width, rect.height - 36f);
            GUI.BeginGroup(body);
            try
            {
                Rect local = new Rect(0f, 0f, body.width, body.height);
                if (stockSubView == 0) DrawStockTradeView(local);
                else DrawHoldingsView(local);
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        private void DrawStockTradeView(Rect rect)
        {
            if (companyIndex < 0 || companyIndex >= companies.Count) companyIndex = 0;
            Rect listRect = new Rect(0f, 0f, 250f, rect.height);
            Widgets.DrawBoxSolid(listRect, new Color(0f, 0f, 0f, 0.12f));
            Rect listView = new Rect(4f, 4f, 240f, Mathf.Max(rect.height - 8f, companies.Count * 30f));
            Widgets.BeginScrollView(new Rect(4f, 4f, 242f, rect.height - 8f), ref companyScroll, listView);
            for (int i = 0; i < companies.Count; i++)
            {
                Rect itemRect = new Rect(4f, i * 30f + 4f, 232f, 26f);
                if (companyIndex == i) Widgets.DrawHighlight(itemRect);
                if (Widgets.ButtonText(itemRect, companies[i].name)) companyIndex = i;
            }
            Widgets.EndScrollView();

            Company company = companies[companyIndex];
            if (company == null) return;
            float rightX = 258f;
            float rightWidth = rect.width - rightX;
            float chartHeight = Mathf.Min(400f, rect.height * 0.49f);
            int[] spans = { 1, 5, 10, 20 };
            string[] keys = { "VTEHub.Span1", "VTEHub.Span5", "VTEHub.Span10", "VTEHub.Span20" };
            for (int i = 0; i < spans.Length; i++)
            {
                Rect buttonRect = new Rect(rightX + i * 68f, 0f, 64f, 28f);
                if (candleSpan == spans[i]) Widgets.DrawHighlight(buttonRect);
                if (Widgets.ButtonText(buttonRect, keys[i].Translate())) candleSpan = spans[i];
            }
            StockMarketSession market = StockMarketSession.CurrentMarket;
            float depthWidth = Mathf.Min(230f, rightWidth * 0.36f);
            DrawCandleChart(new Rect(rightX, 34f, rightWidth - depthWidth - 12f, chartHeight - 34f), company, candleSpan);
            DrawStockBook(new Rect(rect.width - depthWidth, 0f, depthWidth, chartHeight), market, company);
            Widgets.DrawLineHorizontal(rightX, chartHeight + 2f, rightWidth);
            DrawStockTradePanel(new Rect(rightX, chartHeight + 10f, rightWidth, rect.height - chartHeight - 12f), company);
            // Model-page information is merged into the stock page: the right
            // side of the trade panel shows valuation, risk and earnings for
            // the currently selected company.
            const float modelX = 620f;
            float modelWidth = rightWidth - modelX;
            if (modelWidth >= 170f)
            {
                Widgets.DrawBoxSolid(new Rect(rightX + modelX - 10f, chartHeight + 8f, 1f, rect.height - chartHeight - 12f),
                    new Color(1f, 1f, 1f, 0.08f));
                DrawStockModelCard(new Rect(rightX + modelX, chartHeight + 10f, modelWidth, rect.height - chartHeight - 12f), company);
            }
        }

        private static void DrawStockBook(Rect rect, StockMarketSession market, Company company)
        {
            int local = market == null ? -1 : market.LocalTick;
            bool open = StockMarketSession.IsTradingTime(local);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            string phase = (open ? "VTEHub.Book.Open" : "VTEHub.Book.Closed").Translate();
            int ticksPerHour = GenDate.TicksPerDay / 24;
            string clock = local < 0 ? "--:--" : string.Format("{0:00}:{1:00}", local / ticksPerHour, local % ticksPerHour * 60 / ticksPerHour);
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 23f), "VTEHub.Book.Clock".Translate(phase, clock));
            Widgets.Label(new Rect(rect.x, rect.y + 24f, rect.width, 24f), "VTEHub.Book.Depth".Translate());
            StockBook book = market == null ? null : market.BookFor(company);
            if (book == null || !open || book.Pending == null)
            {
                Widgets.Label(new Rect(rect.x, rect.y + 50f, rect.width, 44f), "VTEHub.Book.NoQuotes".Translate());
                return;
            }
            float rowHeight = Mathf.Clamp((rect.height - 50f) / 10f, 14f, 22f);
            Text.Font = rowHeight < 20f ? GameFont.Tiny : GameFont.Small;
            for (int row = 0; row < 10; row++)
            {
                bool ask = row < 5;
                int level = ask ? 4 - row : row - 5;
                int quantity = book.Quantity(ask, level);
                Rect line = new Rect(rect.x, rect.y + 50f + row * rowHeight, rect.width, rowHeight);
                if (row % 2 == 0) Widgets.DrawLightHighlight(line);
                GUI.color = ask ? new Color(0.92f, 0.49f, 0.43f) : new Color(0.52f, 0.84f, 0.58f);
                Widgets.Label(new Rect(line.x, line.y, line.width * 0.27f, line.height),
                    (ask ? "VTEHub.Book.Ask" : "VTEHub.Book.Bid").Translate(level + 1));
                GUI.color = Color.white;
                Widgets.Label(new Rect(line.x + line.width * 0.28f, line.y, line.width * 0.46f, line.height),
                    quantity == 0 ? "—" : (book.PriceCents(ask, level) / 100d).ToString("F2"));
                Widgets.Label(new Rect(line.x + line.width * 0.76f, line.y, line.width * 0.24f, line.height), quantity.ToString());
            }
            Text.Font = GameFont.Small;
        }

        private void DrawHoldingsView(Rect rect)
        {
            float totalValue = 0f;
            float totalCost = 0f;
            int holdings = 0;
            for (int i = 0; i < companies.Count; i++)
            {
                Company c = companies[i];
                if (c == null || c.sharesHeldByPlayer == null || c.sharesHeldByPlayer.Count == 0) continue;
                holdings++;
                totalValue += StockMarketSession.DisplayPrice(c) * c.sharesHeldByPlayer.Count;
                for (int j = 0; j < c.sharesHeldByPlayer.Count; j++) totalCost += c.sharesHeldByPlayer[j].valueBought;
            }
            float totalProfit = totalValue - totalCost;
            float totalPct = totalCost > 0f ? totalProfit / totalCost * 100f : 0f;
            Bank bank = GetStockBank();
            int cash = bank == null ? 0 : bank.DepositAmount;

            Widgets.Label(new Rect(0f, 0f, 900f, 24f),
                "VTEHub.Stock.PortfolioSummary".Translate(
                    Mathf.RoundToInt(totalValue).ToStringMoney(),
                    Mathf.RoundToInt(totalCost).ToStringMoney(),
                    Mathf.RoundToInt(totalProfit).ToStringMoney(),
                    totalPct.ToString("+0.0;-0.0;0.0") + "%",
                    cash.ToStringMoney()));

            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(8f, 34f, 290f, 20f), "VTEHub.Stock.PortfolioCompany".Translate());
            Widgets.Label(new Rect(300f, 34f, 65f, 20f), "VTEHub.Stock.Held".Translate());
            Widgets.Label(new Rect(370f, 34f, 75f, 20f), "VTEHub.Stock.AvgCost".Translate());
            Widgets.Label(new Rect(450f, 34f, 75f, 20f), "VTEHub.Stock.Price".Translate());
            Widgets.Label(new Rect(530f, 34f, 110f, 20f), "VTEHub.Stock.Value".Translate());
            Widgets.Label(new Rect(645f, 34f, 60f, 20f), "VTEHub.Stock.Allocation".Translate());
            Widgets.Label(new Rect(710f, 34f, 110f, 20f), "VTEHub.Stock.Profit".Translate());
            Widgets.Label(new Rect(835f, 34f, 80f, 20f), "VTEHub.Stock.ProfitPct".Translate());
            Text.Font = GameFont.Small;

            if (holdings == 0)
            {
                Widgets.Label(new Rect(0f, 66f, 500f, 24f), "VTEHub.Stock.NoHoldings".Translate());
                return;
            }

            float rowHeight = 28f;
            Rect scrollView = new Rect(0f, 60f, rect.width, rect.height - 60f);
            Rect scrollContent = new Rect(0f, 0f, rect.width - 18f, holdings * rowHeight + 4f);
            Widgets.BeginScrollView(scrollView, ref stockHoldingsScroll, scrollContent);
            int row = 0;
            for (int i = 0; i < companies.Count; i++)
            {
                Company c = companies[i];
                if (c == null || c.sharesHeldByPlayer == null || c.sharesHeldByPlayer.Count == 0) continue;
                int count = c.sharesHeldByPlayer.Count;
                float cost = 0f;
                for (int j = 0; j < count; j++) cost += c.sharesHeldByPlayer[j].valueBought;
                float value = StockMarketSession.DisplayPrice(c) * count;
                float profit = value - cost;
                float pct = cost > 0f ? profit / cost * 100f : 0f;
                float allocation = totalValue > 0f ? value / totalValue * 100f : 0f;
                float y = row * rowHeight;
                Rect line = new Rect(0f, y, scrollContent.width, rowHeight);
                if (row % 2 == 1) Widgets.DrawLightHighlight(line);

                Widgets.Label(new Rect(8f, y, 290f, rowHeight), c.name);
                Widgets.Label(new Rect(300f, y, 65f, rowHeight), count.ToString());
                Widgets.Label(new Rect(370f, y, 75f, rowHeight), (cost / count).ToString("F1"));
                Widgets.Label(new Rect(450f, y, 75f, rowHeight), StockMarketSession.DisplayPrice(c).ToString("F1"));
                Widgets.Label(new Rect(530f, y, 110f, rowHeight), Mathf.RoundToInt(value).ToStringMoney());
                Widgets.Label(new Rect(645f, y, 60f, rowHeight), allocation.ToString("F1") + "%");
                GUI.color = profit >= 0f ? new Color(0.45f, 0.85f, 0.45f) : new Color(0.9f, 0.4f, 0.35f);
                Widgets.Label(new Rect(710f, y, 110f, rowHeight), Mathf.RoundToInt(profit).ToStringMoney());
                Widgets.Label(new Rect(835f, y, 80f, rowHeight), pct.ToString("+0.0;-0.0;0.0") + "%");
                GUI.color = Color.white;
                if (Widgets.ButtonText(new Rect(930f, y, 80f, 24f), "VTEHub.Stock.Trade".Translate()))
                {
                    companyIndex = i;
                    stockSubView = 0;
                }
                row++;
            }
            Widgets.EndScrollView();
        }

        private void DrawStockTradePanel(Rect rect, Company company)
        {
            GUI.BeginGroup(rect);
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                Widgets.Label(new Rect(0f, 0f, 600f, 24f),
                    "VTEHub.Stock.Company".Translate(company.name, StockMarketSession.DisplayPrice(company).ToString("F1")));

                Bank bank = GetStockBank();
                if (bank == null)
                {
                    Widgets.Label(new Rect(0f, 30f, 600f, 24f), "VTEHub.Stock.NoBank".Translate());
                    return;
                }
                string bankText = bankFactions[stockBankIndex].Name + " — " + bank.Name;
                if (Widgets.ButtonText(new Rect(0f, 30f, 430f, 28f), "VTEHub.Stock.Bank".Translate() + " " + bankText))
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
                            stockBankIndex = index;
                        }));
                    }
                    Find.WindowStack.Add(new FloatMenu(options));
                }
                Widgets.Label(new Rect(445f, 30f, 165f, 28f), "VTEHub.Stock.Balance".Translate(bank.DepositAmount.ToStringMoney()));

                if (company.sharesHeldByPlayer == null) company.sharesHeldByPlayer = new List<Share>();
                int held = company.sharesHeldByPlayer.Count;
                float costBasis = 0f;
                for (int i = 0; i < company.sharesHeldByPlayer.Count; i++) costBasis += company.sharesHeldByPlayer[i].valueBought;
                float avg = held > 0 ? costBasis / held : 0f;
                float profit = StockMarketSession.DisplayPrice(company) * held - costBasis;
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(0f, 62f, 600f, 22f),
                    "VTEHub.Stock.Holdings".Translate(held.ToString(), avg.ToString("F1"), profit.ToString("+0.0;-0.0;0.0")));
                Text.Font = GameFont.Small;

                Widgets.Label(new Rect(0f, 94f, 55f, 28f), "VTEHub.Stock.Quantity".Translate());
                if (Widgets.ButtonText(new Rect(58f, 94f, 34f, 28f), "-"))
                {
                    stockQty = Mathf.Max(1, stockQty - 1);
                    stockQtyBuffer = stockQty.ToString();
                }
                if (stockQtyBuffer.NullOrEmpty()) stockQtyBuffer = stockQty.ToString();
                Widgets.TextFieldNumeric<int>(new Rect(96f, 94f, 90f, 28f), ref stockQty, ref stockQtyBuffer, 1, 999);
                stockQty = Mathf.Clamp(stockQty, 1, 999);
                if (Widgets.ButtonText(new Rect(190f, 94f, 34f, 28f), "+"))
                {
                    stockQty = Mathf.Min(999, stockQty + 1);
                    stockQtyBuffer = stockQty.ToString();
                }

                int qty = Mathf.Clamp(stockQty, 1, 999);
                StockMarketSession market = StockMarketSession.CurrentMarket;
                StockBook book = market == null ? null : market.BookFor(company);
                bool open = market != null && market.IsOpen;
                DrawMarketOrder(new Rect(0f, 130f, 295f, 34f), company, bank, market, book, open, true, qty, held);
                DrawMarketOrder(new Rect(310f, 130f, 295f, 34f), company, bank, market, book, open, false, qty, held);

                Widgets.CheckboxLabeled(new Rect(0f, 174f, 320f, 24f),
                    "VTEHub.Stock.FollowNews".Translate(), ref company.playerFollowsNews);
                if (!stockMessage.NullOrEmpty())
                {
                    Widgets.Label(new Rect(0f, 202f, 600f, 24f), stockMessage);
                }
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        // Compact per-company valuation/earnings card merged from the former
        // Model tab.  It sits right of the order controls so the selected
        // company's model context is visible while trading.
        private void DrawStockModelCard(Rect rect, Company company)
        {
            GUI.BeginGroup(rect);
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                Text.WordWrap = false;
                GUI.color = Color.white;
                Widgets.DrawBoxSolid(new Rect(0f, 0f, rect.width, rect.height), new Color(1f, 1f, 1f, 0.035f));
                Widgets.DrawBoxSolid(new Rect(0f, 0f, 2f, rect.height), new Color(0.96f, 0.84f, 0.48f, 0.65f));
                float pad = 12f;
                float width = Mathf.Max(120f, rect.width - pad * 2f);
                bool compact = rect.width < 275f || rect.height < 350f;
                float rowHeight = Mathf.Clamp((rect.height - 102f) / 10f, 17f, compact ? 23f : 25f);
                float labelWidth = compact ? 80f : 96f;
                float valueX = pad + labelWidth;
                float valueWidth = Mathf.Max(40f, rect.width - valueX - 8f);

                Widgets.Label(new Rect(pad, 4f, width, 24f), "VTEHub.Stock.ModelCardTitle".Translate());
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = new Color(0.72f, 0.72f, 0.72f);
                Widgets.Label(new Rect(pad, 4f, width, 24f), "VTEHub.Stock.ModelCardBadge".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;

                if (!VTEHubMod.StockModelEnabled)
                {
                    Text.Font = GameFont.Small;
                    Text.WordWrap = true;
                    Widgets.Label(new Rect(pad, 34f, width, 60f), "VTEHub.ModelDisabled".Translate());
                    return;
                }
                StockDynamicsComponent dynamics = StockDynamicsComponent.Instance;
                if (dynamics == null)
                {
                    Text.Font = GameFont.Small;
                    Text.WordWrap = true;
                    Widgets.Label(new Rect(pad, 34f, width, 60f), "VTEHub.ModelNoData".Translate());
                    return;
                }
                StockState st = dynamics.GetState(company);
                if (st == null)
                {
                    Text.Font = GameFont.Small;
                    Text.WordWrap = true;
                    Widgets.Label(new Rect(pad, 34f, width, 60f), "VTEHub.ModelNoData".Translate());
                    return;
                }

                float price = StockMarketSession.DisplayPrice(company);
                float anchor = Mathf.Max(0.01f, st.anchor);
                float dailyVol = Mathf.Sqrt(Mathf.Max(0f, st.variance));
                float uncertainty = Mathf.Clamp(0.10f + dailyVol * 2f, 0.10f, 0.25f);
                float lower = anchor * (1f - uncertainty);
                float upper = anchor * (1f + uncertainty);

                string verdict;
                Color verdictColor;
                if (price > upper)
                {
                    verdict = "VTEHub.ModelOverpriced".Translate();
                    verdictColor = new Color(0.9f, 0.4f, 0.35f);
                }
                else if (price < lower)
                {
                    verdict = "VTEHub.ModelUnderpriced".Translate();
                    verdictColor = new Color(0.45f, 0.85f, 0.45f);
                }
                else
                {
                    verdict = "VTEHub.ModelFair".Translate();
                    verdictColor = new Color(0.72f, 0.72f, 0.72f);
                }

                // Valuation range bar: anchor at centre, current price as a marker.
                float barY = 34f;
                float barHeight = 8f;
                Rect track = new Rect(pad, barY, width, barHeight);
                Widgets.DrawBoxSolid(track, new Color(verdictColor.r, verdictColor.g, verdictColor.b, 0.30f));
                Widgets.DrawBoxSolid(new Rect(pad + width / 2f - 1f, barY - 3f, 2f, barHeight + 6f), new Color(1f, 1f, 1f, 0.55f));
                float markerT = Mathf.Clamp01((price - lower) / Mathf.Max(0.0001f, upper - lower));
                float markerX = pad + markerT * Mathf.Max(1f, width - 6f);
                Widgets.DrawBoxSolid(new Rect(markerX, barY - 4f, 6f, barHeight + 8f), verdictColor);
                Text.Font = GameFont.Tiny;
                GUI.color = new Color(0.62f, 0.62f, 0.62f);
                Text.Anchor = TextAnchor.UpperLeft;
                Widgets.Label(new Rect(pad, barY + barHeight + 1f, 70f, 16f), lower.ToString("F0"));
                Text.Anchor = TextAnchor.UpperRight;
                Widgets.Label(new Rect(pad + width - 70f, barY + barHeight + 1f, 70f, 16f), upper.ToString("F0"));
                Text.Anchor = TextAnchor.UpperCenter;
                Widgets.Label(new Rect(pad + width / 2f - 50f, barY + barHeight + 1f, 100f, 16f),
                    "VTEHub.Stock.ModelAnchorShort".Translate() + " " + anchor.ToString("F1"));
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                TooltipHandler.TipRegion(new Rect(pad, barY - 4f, width, barHeight + 22f), "VTEHub.ModelValuationTip".Translate());

                float y = 66f;
                string anchorDeviation = ((price - anchor) / anchor * 100f).ToString("+0.0;-0.0;0.0") + "%";
                DrawStockModelRow(pad, y, labelWidth, valueX, valueWidth, rowHeight, compact,
                    "VTEHub.ModelAnchor".Translate(), lower.ToString("F0") + "~" + upper.ToString("F0"), Color.white);
                TooltipHandler.TipRegion(new Rect(pad, y - 1f, width, rowHeight), "VTEHub.ModelValuationTip".Translate());
                y += rowHeight;
                DrawStockModelRow(pad, y, labelWidth, valueX, valueWidth, rowHeight, compact,
                    "VTEHub.ModelDeviation".Translate(), verdict, verdictColor);
                y += rowHeight;
                DrawStockModelRow(pad, y, labelWidth, valueX, valueWidth, rowHeight, compact,
                    "VTEHub.Stock.ModelPriceAnchor".Translate(), price.ToString("F1") + " / " + anchor.ToString("F1"), Color.white);
                y += rowHeight;
                DrawStockModelRow(pad, y, labelWidth, valueX, valueWidth, rowHeight, compact,
                    "VTEHub.Stock.ModelAnchorDeviation".Translate(), anchorDeviation, verdictColor);
                y += rowHeight;
                DrawStockModelRow(pad, y, labelWidth, valueX, valueWidth, rowHeight, compact,
                    "VTEHub.ModelVolatility".Translate(), (dailyVol * 100f).ToString("F1") + "%", Color.white);
                y += rowHeight;
                WorldResourceLedger ledger = WorldResourceLedger.Instance;
                IndustrialPlant plant = ledger == null ? null : ledger.PlantFor(company.loadID);
                string inventory = plant == null || plant.Suspended || plant.Product == null ? "—" : plant.Available.ToString();
                DrawStockModelRow(pad, y, labelWidth, valueX, valueWidth, rowHeight, compact,
                    "VTEHub.ModelInventory".Translate(), inventory, Color.white);
                y += rowHeight;

                string status;
                Color statusColor;
                if (st.limitState > 0)
                {
                    status = "VTEHub.ModelLimitUp".Translate();
                    statusColor = new Color(0.9f, 0.4f, 0.35f);
                }
                else if (st.limitState < 0)
                {
                    status = "VTEHub.ModelLimitDown".Translate();
                    statusColor = new Color(0.45f, 0.85f, 0.45f);
                }
                else
                {
                    status = "VTEHub.ModelNormal".Translate();
                    statusColor = Color.white;
                }
                DrawStockModelRow(pad, y, labelWidth, valueX, valueWidth, rowHeight, compact,
                    "VTEHub.ModelStatus".Translate(), status, statusColor);
                y += rowHeight;
                DrawStockModelRow(pad, y, labelWidth, valueX, valueWidth, rowHeight, compact,
                    "VTEHub.ModelQuarterRevenue".Translate(), Mathf.RoundToInt(st.quarterRevenue).ToStringMoney(), Color.white);
                y += rowHeight;
                Color profitColor = st.quarterProfit >= 0f ? new Color(0.45f, 0.85f, 0.45f) : new Color(0.9f, 0.4f, 0.35f);
                DrawStockModelRow(pad, y, labelWidth, valueX, valueWidth, rowHeight, compact,
                    "VTEHub.ModelQuarterProfit".Translate(), Mathf.RoundToInt(st.quarterProfit).ToStringMoney(), profitColor);
                y += rowHeight;

                string lastReport = "—";
                Color lastReportColor = Color.white;
                if (st.lastReportQuarter >= 0)
                {
                    lastReport = "VTEHub.Stock.ModelLastReportValue".Translate(
                        (st.lastReportQuarter + 1).ToString(),
                        (st.lastReportSurprise * 100f).ToString("+0.0;-0.0;0.0") + "%");
                    lastReportColor = st.lastReportSurprise >= 0f ? new Color(0.45f, 0.85f, 0.45f) : new Color(0.9f, 0.4f, 0.35f);
                }
                DrawStockModelRow(pad, y, labelWidth, valueX, valueWidth, rowHeight, compact,
                    "VTEHub.Stock.ModelLastReport".Translate(), lastReport, lastReportColor);
                if (st.lastReportQuarter >= 0)
                {
                    CompanyQuarterReport report = dynamics.ReportFor(company.loadID, st.lastReportQuarter);
                    string tip = report != null ? report.Line(company.name) : "VTEHub.LastReportTip".Translate(
                        (st.lastReportQuarter + 1).ToString(),
                        Mathf.RoundToInt(st.lastReportRevenue).ToStringMoney(),
                        Mathf.RoundToInt(st.lastReportProfit).ToStringMoney(),
                        (st.lastReportSurprise * 100f).ToString("+0.0;-0.0;0.0"));
                    TooltipHandler.TipRegion(new Rect(pad, y - 1f, width, rowHeight), tip);
                }
                y += rowHeight;

                if (y + 26f <= rect.height)
                {
                    Text.Font = GameFont.Tiny;
                    Text.WordWrap = true;
                    GUI.color = new Color(0.60f, 0.60f, 0.60f);
                    Widgets.Label(new Rect(pad, y + 2f, width, Mathf.Min(32f, rect.height - y - 2f)),
                        "VTEHub.Stock.ModelNote".Translate());
                    Text.WordWrap = false;
                    GUI.color = Color.white;
                }
            }
            finally
            {
                Text.Anchor = TextAnchor.UpperLeft;
                Text.WordWrap = true;
                GUI.color = Color.white;
                GUI.EndGroup();
            }
        }

        private static void DrawStockModelRow(float pad, float y, float labelWidth, float valueX, float valueWidth,
            float rowHeight, bool compact, string label, string value, Color valueColor)
        {
            Text.Font = compact ? GameFont.Tiny : GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = new Color(0.70f, 0.70f, 0.70f);
            Widgets.Label(new Rect(pad, y, labelWidth, rowHeight), label);
            GUI.color = valueColor;
            Widgets.Label(new Rect(valueX, y, valueWidth, rowHeight), value);
            GUI.color = Color.white;
        }

        private void DrawMarketOrder(Rect rect, Company company, Bank bank, StockMarketSession market,
            StockBook book, bool open, bool buy, int quantity, int held)
        {
            int silver = 0;
            double average = 0d;
            bool hasDepth = open && book != null && book.Quote(buy, quantity, out silver, out average);
            bool funded = buy ? bank.DepositAmount >= silver : held >= quantity;
            bool active = hasDepth && funded && (buy || (long)bank.DepositAmount + silver <= int.MaxValue);
            if (Widgets.ButtonText(new Rect(rect.x, rect.y, 84f, rect.height),
                (buy ? "VTEHub.Stock.Buy" : "VTEHub.Stock.Sell").Translate(), active: active) && active)
            {
                int paid;
                if (market.TryTrade(company, bank, buy, quantity, out paid))
                    stockMessage = (buy ? "VTEHub.Stock.Bought" : "VTEHub.Stock.Sold").Translate(quantity, paid.ToStringMoney());
                else stockMessage = "VTEHub.Book.OrderChanged".Translate();
            }
            string detail;
            if (!open) detail = "VTEHub.Book.Closed".Translate();
            else if (!hasDepth) detail = "VTEHub.Book.Thin".Translate();
            else if (!funded) detail = (buy ? "VTEHub.Book.NoCash" : "VTEHub.Book.NoShares").Translate();
            else if (!active) detail = "VTEHub.Book.OrderChanged".Translate();
            else detail = "VTEHub.Book.Estimate".Translate(average.ToString("F2"), silver.ToStringMoney());
            Widgets.Label(new Rect(rect.x + 90f, rect.y + 4f, rect.width - 90f, 28f), detail);
        }

        private void DrawCandleChart(Rect rect, Company company, int span)
        {
            StockMarketSession market = StockMarketSession.CurrentMarket;
            StockBook book = market == null ? null : market.BookFor(company);
            List<StockCandle> samples = new List<StockCandle>();
            if (span > 1 && company.recorder != null && company.recorder.records != null)
            {
                List<float> records = company.recorder.records;
                int count = book == null ? records.Count : Math.Min(book.LegacyCount, records.Count);
                for (int i = 0; i < count; i++) samples.Add(new StockCandle(records[i]));
            }
            if (book != null)
            {
                samples.AddRange(book.History);
                if (market.IsOpen && book.CompleteSession && book.Pending != null) samples.Add(book.Pending);
            }
            List<float[]> candles = new List<float[]>();
            int first = Math.Max(0, ((samples.Count + span - 1) / span - 80) * span);
            for (int i = first; i < samples.Count; i += span)
            {
                int end = Math.Min(i + span, samples.Count);
                float high = samples[i].High, low = samples[i].Low;
                for (int j = i + 1; j < end; j++)
                {
                    high = Math.Max(high, samples[j].High);
                    low = Math.Min(low, samples[j].Low);
                }
                candles.Add(new[] { samples[i].Open, high, low, samples[end - 1].Close });
            }
            if (candles.Count == 0)
            {
                Widgets.Label(new Rect(rect.x, rect.y, rect.width, 30f), (span == 1 ? "VTEHub.Book.NoDaily" : "VTEHub.NoData").Translate());
                return;
            }

            float min = float.MaxValue;
            float max = float.MinValue;
            for (int i = 0; i < candles.Count; i++)
            {
                min = Mathf.Min(min, candles[i][2]);
                max = Mathf.Max(max, candles[i][1]);
            }
            if (Mathf.Approximately(min, max))
            {
                min -= 1f;
                max += 1f;
            }
            float pad = (max - min) * 0.08f;
            min -= pad;
            max += pad;

            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 24f), "VTEHub.CandleTitle".Translate(company.name, span));

            Rect inner = new Rect(rect.x + 48f, rect.y + 30f, rect.width - 62f, rect.height - 58f);

            for (int g = 0; g <= 4; g++)
            {
                float value = Mathf.Lerp(min, max, g / 4f);
                float y = inner.yMax - ((value - min) / (max - min)) * inner.height;
                Widgets.DrawBoxSolid(new Rect(inner.x, y, inner.width, 1f), new Color(1f, 1f, 1f, 0.08f));
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(new Rect(rect.x, y - 8f, 44f, 16f), value.ToString("F1"));
            }

            Text.Anchor = TextAnchor.UpperLeft;
            float candleWidth = inner.width / candles.Count;
            float bodyWidth = Mathf.Max(2f, candleWidth * 0.6f);

            for (int i = 0; i < candles.Count; i++)
            {
                float open = candles[i][0];
                float high = candles[i][1];
                float low = candles[i][2];
                float close = candles[i][3];
                float cx = inner.x + (i + 0.5f) * candleWidth;
                float yOpen = inner.yMax - ((open - min) / (max - min)) * inner.height;
                float yClose = inner.yMax - ((close - min) / (max - min)) * inner.height;
                float yHigh = inner.yMax - ((high - min) / (max - min)) * inner.height;
                float yLow = inner.yMax - ((low - min) / (max - min)) * inner.height;
                Color color = close >= open ? new Color(0.35f, 0.85f, 0.45f) : new Color(0.9f, 0.35f, 0.3f);

                Widgets.DrawBoxSolid(new Rect(cx - 0.5f, yHigh, 1f, Mathf.Max(1f, yLow - yHigh)), color);
                float top = Mathf.Min(yOpen, yClose);
                float height = Mathf.Max(1f, Mathf.Abs(yOpen - yClose));
                Widgets.DrawBoxSolid(new Rect(cx - bodyWidth / 2f, top, bodyWidth, height), color);
                Rect hover = new Rect(cx - candleWidth / 2f, inner.y, candleWidth, inner.height);
                if (Mouse.IsOver(hover)) TooltipHandler.TipRegion(hover, "VTEHub.Book.Ohlc".Translate(
                    open.ToString("F2"), high.ToString("F2"), low.ToString("F2"), close.ToString("F2")));
            }

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperCenter;
            int labelStep = Mathf.Max(1, Mathf.CeilToInt(candles.Count / 10f));
            for (int i = 0; i < candles.Count; i += labelStep)
            {
                float cx = inner.x + (i + 0.5f) * candleWidth;
                Widgets.Label(new Rect(cx - 30f, inner.yMax + 3f, 60f, 16f), span == 1 ? (first + i + 1).ToString() : (first + i * span + 1) + "-" + Math.Min(first + (i + 1) * span, samples.Count));
            }
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
        }
    }
}
