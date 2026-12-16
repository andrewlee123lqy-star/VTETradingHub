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
        private int marketSubView;
        private Vector2 marketSellInventoryScroll;
        private Vector2 playerListingScroll;
        private Vector2 playerSaleScroll;
        private ThingDef sellSelectedProduct;
        private int sellQty = 1;
        private string sellQtyBuffer;
        private float sellPrice;
        private string sellPriceBuffer;
        private string sellMessage;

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

                if (marketSubView == 0) Widgets.DrawHighlight(new Rect(0f, 0f, 90f, 30f));
                else Widgets.DrawHighlight(new Rect(95f, 0f, 130f, 30f));
                if (Widgets.ButtonText(new Rect(0f, 0f, 90f, 30f), "VTEHub.Market.ViewBuy".Translate())) marketSubView = 0;
                if (Widgets.ButtonText(new Rect(95f, 0f, 130f, 30f), "VTEHub.Market.ViewSell".Translate())) marketSubView = 1;

                string bankText = bankFactions[marketBankIndex].Name + " — " + bank.Name;
                if (Widgets.ButtonText(new Rect(235f, 0f, 400f, 28f), "VTEHub.Market.Bank".Translate() + " " + bankText))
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
                Widgets.Label(new Rect(650f, 0f, 220f, 28f), "VTEHub.Market.Balance".Translate(bank.DepositAmount.ToStringMoney()));
                Widgets.Label(new Rect(880f, 0f, 300f, 28f),
                    "VTEHub.Market.DailySupply".Translate(day / 15 + 1));
                if (marketSubView == 1)
                {
                    DrawMarketSellView(rect, comp, bank, day);
                    return;
                }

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
            Widgets.Label(new Rect(370f, y, 80f, 26f), listing.unitPrice.ToStringDecimalIfSmall());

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

        private void SelectSellProduct(PlayerSellable item)
        {
            if (item == null || item.Product == null) return;
            sellSelectedProduct = item.Product;
            sellQty = 1;
            sellQtyBuffer = "1";
            sellPrice = Mathf.Clamp(MarketplaceComponent.NormalizePlayerPrice(item.MarketPrice), 0.01f, 999999f);
            sellPriceBuffer = MarketplaceComponent.FormatPlayerPrice(sellPrice);
        }

        private void SetSellPrice(float price)
        {
            sellPrice = Mathf.Clamp(MarketplaceComponent.NormalizePlayerPrice(price), 0.01f, 999999f);
            sellPriceBuffer = MarketplaceComponent.FormatPlayerPrice(sellPrice);
        }

        // 商城「出售 / 我的挂单」子页。买家判定逻辑在 MarketplaceComponent 中，
        // 这里只展示同一套公式算出的每日概率与可能购买量。
        private void DrawMarketSellView(Rect rect, MarketplaceComponent comp, Bank bank, int day)
        {
            float top = 40f;
            float rightX = 262f;
            float rightWidth = rect.width - rightX;
            List<PlayerSellable> inventory = comp.SellableInventory();
            PlayerSellable selected = sellSelectedProduct == null ? null : inventory.Find(x => x.Product == sellSelectedProduct);
            if (selected == null && inventory.Count > 0)
            {
                SelectSellProduct(inventory[0]);
                selected = inventory[0];
            }
            if (selected == null) sellSelectedProduct = null;

            Widgets.Label(new Rect(0f, top, 250f, 24f), "VTEHub.Market.SellInventory".Translate());
            Rect listRect = new Rect(0f, top + 28f, 250f, rect.height - top - 30f);
            Widgets.DrawBoxSolid(listRect, new Color(0f, 0f, 0f, 0.18f));
            Rect listView = new Rect(0f, 0f, 238f, Mathf.Max(rect.height - top - 30f, inventory.Count * 30f));
            Widgets.BeginScrollView(new Rect(4f, top + 32f, 242f, rect.height - top - 38f), ref marketSellInventoryScroll, listView);
            if (inventory.Count == 0)
                Widgets.Label(new Rect(8f, 4f, 230f, 44f), "VTEHub.Market.NoInventoryToSell".Translate());
            for (int i = 0; i < inventory.Count; i++)
            {
                PlayerSellable item = inventory[i];
                Rect itemRect = new Rect(0f, i * 30f, 234f, 26f);
                if (sellSelectedProduct == item.Product) Widgets.DrawHighlight(itemRect);
                if (Widgets.ButtonText(itemRect, item.Product.LabelCap.ToString() + "  ×" + item.Count))
                    SelectSellProduct(item);
            }
            Widgets.EndScrollView();

            float listTop;
            if (selected != null)
            {
                float market = MarketplaceComponent.NormalizePlayerPrice(selected.MarketPrice);
                if (market < 0.01f) market = 0.01f;
                Widgets.Label(new Rect(rightX, top, rightWidth, 24f),
                    "VTEHub.Market.SellSelected".Translate(selected.Product.LabelCap.ToString(), selected.Count.ToString(),
                        selected.Listed.ToString(), selected.Listable.ToString()));
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(rightX, top + 24f, rightWidth, 20f),
                    "VTEHub.Market.SellMarketPrice".Translate(MarketplaceComponent.FormatPlayerPrice(market)));
                Text.Font = GameFont.Small;

                float y = top + 52f;
                Widgets.Label(new Rect(rightX, y + 2f, 55f, 24f), "VTEHub.Market.Quantity".Translate());
                int maxQty = Mathf.Max(1, Mathf.Min(selected.Listable, 9999));
                if (Widgets.ButtonText(new Rect(rightX + 58f, y, 34f, 28f), "-"))
                {
                    sellQty = Mathf.Max(1, sellQty - 1);
                    sellQtyBuffer = sellQty.ToString();
                }
                if (sellQtyBuffer.NullOrEmpty()) sellQtyBuffer = sellQty.ToString();
                Widgets.TextFieldNumeric<int>(new Rect(rightX + 96f, y, 90f, 28f), ref sellQty, ref sellQtyBuffer, 1, maxQty);
                sellQty = Mathf.Clamp(sellQty, 1, maxQty);
                if (Widgets.ButtonText(new Rect(rightX + 190f, y, 34f, 28f), "+"))
                {
                    sellQty = Mathf.Min(maxQty, sellQty + 1);
                    sellQtyBuffer = sellQty.ToString();
                }

                y = top + 90f;
                Widgets.Label(new Rect(rightX, y + 2f, 55f, 24f), "VTEHub.Market.UnitPrice".Translate());
                if (sellPriceBuffer.NullOrEmpty()) sellPriceBuffer = MarketplaceComponent.FormatPlayerPrice(sellPrice);
                Widgets.TextFieldNumeric<float>(new Rect(rightX + 58f, y, 110f, 28f), ref sellPrice, ref sellPriceBuffer, 0.01f, 999999f);
                sellPrice = Mathf.Clamp(sellPrice, 0.01f, 999999f);
                if (Widgets.ButtonText(new Rect(rightX + 180f, y, 64f, 28f), "VTEHub.Market.PriceMarket".Translate()))
                    SetSellPrice(market);
                if (Widgets.ButtonText(new Rect(rightX + 248f, y, 64f, 28f), "-10%"))
                    SetSellPrice(market * 0.9f);
                if (Widgets.ButtonText(new Rect(rightX + 316f, y, 64f, 28f), "+10%"))
                    SetSellPrice(market * 1.1f);

                float effectivePrice = MarketplaceComponent.NormalizePlayerPrice(sellPrice);
                if (effectivePrice < 0.01f) effectivePrice = 0.01f;
                float ratio = effectivePrice / market;
                float diffPct = (ratio - 1f) * 100f;
                string ratioText = diffPct.ToString("+0.0;-0.0;0.0") + "%";
                string priceStatus;
                Color priceColor;
                if (ratio < 0.95f)
                {
                    priceStatus = "VTEHub.Market.PriceLow".Translate();
                    priceColor = new Color(0.45f, 0.85f, 0.45f);
                }
                else if (ratio > 1.05f)
                {
                    priceStatus = "VTEHub.Market.PriceHigh".Translate();
                    priceColor = new Color(0.9f, 0.4f, 0.35f);
                }
                else
                {
                    priceStatus = "VTEHub.Market.PriceFair".Translate();
                    priceColor = new Color(0.72f, 0.72f, 0.72f);
                }
                y = top + 126f;
                GUI.color = priceColor;
                Widgets.Label(new Rect(rightX, y, 360f, 22f), "VTEHub.Market.PriceRelative".Translate(ratioText, priceStatus));
                GUI.color = Color.white;

                int chance = Mathf.RoundToInt(MarketplaceComponent.BuyerAppearanceChance(ratio) * 100f);
                float qFactor = MarketplaceComponent.PlayerBuyerQuantityFactor(ratio);
                int qMin = Mathf.Clamp(Mathf.RoundToInt(1f * qFactor), 1, Mathf.Max(1, sellQty));
                int qMax = Mathf.Clamp(Mathf.RoundToInt(MarketplaceComponent.PlayerBuyerMaxDemand(market) * qFactor), qMin,
                    Mathf.Max(1, sellQty));
                Text.Font = GameFont.Tiny;
                if (selected.Listable <= 0)
                    Widgets.Label(new Rect(rightX, y + 24f, rightWidth, 20f), "VTEHub.Market.SellNoListable".Translate());
                else
                    Widgets.Label(new Rect(rightX, y + 24f, rightWidth, 20f),
                        "VTEHub.Market.SellChance".Translate(chance.ToString(), qMin.ToString(), qMax.ToString()));
                Text.Font = GameFont.Small;

                bool canSell = selected.Listable >= sellQty && sellQty >= 1 && effectivePrice >= 0.01f && effectivePrice <= 999999f && bank != null;
                if (Widgets.ButtonText(new Rect(rightX, top + 180f, 150f, 30f), "VTEHub.Market.SellButton".Translate(), active: canSell) && canSell)
                {
                    string message;
                    if (comp.CreatePlayerListing(selected.Product, sellQty, effectivePrice, bank, day, out message))
                    {
                        sellMessage = message;
                        sellPrice = effectivePrice;
                        sellPriceBuffer = MarketplaceComponent.FormatPlayerPrice(effectivePrice);
                        int listable = comp.ListableQuantity(selected.Product);
                        sellQty = Mathf.Clamp(sellQty, 1, Mathf.Max(1, listable));
                        sellQtyBuffer = sellQty.ToString();
                    }
                    else sellMessage = message;
                }
                if (!sellMessage.NullOrEmpty())
                {
                    Text.Font = GameFont.Tiny;
                    Widgets.Label(new Rect(rightX, top + 214f, rightWidth, 22f), sellMessage);
                    Text.Font = GameFont.Small;
                }
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(rightX, top + 238f, rightWidth, 54f),
                    "VTEHub.Market.SellHint".Translate() + " " + "VTEHub.Market.SellPayoutHint".Translate()
                    + " " + "VTEHub.Market.SellPricePrecision".Translate());
                Text.Font = GameFont.Small;
                listTop = top + 300f;
            }
            else
            {
                if (!sellMessage.NullOrEmpty())
                {
                    Widgets.Label(new Rect(rightX, top, rightWidth, 24f), sellMessage);
                    top += 28f;
                }
                listTop = top + 20f;
            }

            float listHeight = Mathf.Clamp(rect.height * 0.22f, 120f, 200f);
            Widgets.Label(new Rect(rightX, listTop, rightWidth, 24f),
                "VTEHub.Market.MyListings".Translate(comp.playerListings.Count.ToString()));
            Rect listingViewRect = new Rect(rightX, listTop + 28f, rightWidth - 8f, listHeight);
            Rect listingContent = new Rect(0f, 0f, rightWidth - 28f, Mathf.Max(listHeight, comp.playerListings.Count * 28f + 4f));
            Widgets.BeginScrollView(listingViewRect, ref playerListingScroll, listingContent);
            if (comp.playerListings.Count == 0)
            {
                Widgets.Label(new Rect(4f, 0f, 400f, 24f), "VTEHub.Market.NoPlayerListings".Translate());
            }
            else
            {
                List<PlayerListing> snapshot = new List<PlayerListing>(comp.playerListings);
                bool canceled = false;
                for (int i = 0; i < snapshot.Count; i++)
                {
                    PlayerListing listing = snapshot[i];
                    if (listing == null || listing.Product == null) continue;
                    float y = i * 28f;
                    Rect row = new Rect(0f, y, listingContent.width, 26f);
                    if (i % 2 == 1) Widgets.DrawLightHighlight(row);
                    Widgets.Label(new Rect(0f, y, 180f, 26f), listing.Product.LabelCap.ToString());
                    Widgets.Label(new Rect(185f, y, 55f, 26f), listing.Quantity + "/" + listing.ListedQuantity);
                    Widgets.Label(new Rect(245f, y, 70f, 26f),
                        listing.UnitPrice.ToStringDecimalIfSmall() + " " + "VTEHub.Market.SilverUnit".Translate());
                    float market = MarketplaceComponent.NormalizePlayerPrice(WorldResourceLedger.PriceFor(listing.Product));
                    bool pending = listing.PendingQuantity > 0;
                    if (market >= 0.01f)
                    {
                        float ratio = listing.UnitPrice / market;
                        Color ratioColor = ratio < 0.95f ? new Color(0.45f, 0.85f, 0.45f)
                            : ratio > 1.05f ? new Color(0.9f, 0.4f, 0.35f) : new Color(0.72f, 0.72f, 0.72f);
                        GUI.color = ratioColor;
                        Widgets.Label(new Rect(320f, y, 70f, 26f), ((ratio - 1f) * 100f).ToString("+0.0;-0.0;0.0") + "%");
                        GUI.color = Color.white;
                        if (pending)
                        {
                            GUI.color = new Color(0.95f, 0.8f, 0.35f);
                            Widgets.Label(new Rect(395f, y, 80f, 26f), "VTEHub.Market.FreightPendingShort".Translate(listing.PendingQuantity.ToString()));
                            GUI.color = Color.white;
                        }
                        else
                        {
                            Widgets.Label(new Rect(395f, y, 65f, 26f),
                                Mathf.RoundToInt(MarketplaceComponent.BuyerAppearanceChance(ratio) * 100f) + "%");
                        }
                    }
                    else
                    {
                        Widgets.Label(new Rect(320f, y, 65f, 26f), "—");
                        Widgets.Label(new Rect(395f, y, 80f, 26f),
                            pending ? "VTEHub.Market.FreightPendingShort".Translate(listing.PendingQuantity.ToString()).ToString() : "—");
                    }
                    Text.Font = GameFont.Tiny;
                    Widgets.Label(new Rect(465f, y + 4f, 200f, 20f), listing.PayoutBankName ?? "—");
                    Text.Font = GameFont.Small;
                    bool canCancel = !pending;
                    if (canCancel && Widgets.ButtonText(new Rect(listingContent.width - 82f, y, 76f, 24f), "VTEHub.Market.CancelListing".Translate()))
                    {
                        string message;
                        if (comp.CancelPlayerListing(listing, out message)) { sellMessage = message; canceled = true; }
                        else sellMessage = message;
                    }
                    if (canceled) break;
                }
            }
            Widgets.EndScrollView();

            float salesTop = listTop + 36f + listHeight;
            Widgets.Label(new Rect(rightX, salesTop, rightWidth, 24f), "VTEHub.Market.RecentSales".Translate());
            Rect salesViewRect = new Rect(rightX, salesTop + 28f, rightWidth - 8f, Mathf.Max(60f, rect.height - salesTop - 36f));
            Rect salesContent = new Rect(0f, 0f, rightWidth - 28f, Mathf.Max(60f, comp.playerSales.Count * 26f + 4f));
            Widgets.BeginScrollView(salesViewRect, ref playerSaleScroll, salesContent);
            if (comp.playerSales.Count == 0)
            {
                Widgets.Label(new Rect(4f, 0f, 400f, 24f), "VTEHub.Market.NoPlayerSales".Translate());
            }
            else
            {
                int row = 0;
                for (int i = comp.playerSales.Count - 1; i >= 0; i--)
                {
                    PlayerSale sale = comp.playerSales[i];
                    if (sale == null || sale.Product == null) continue;
                    float y = row * 26f;
                    Rect line = new Rect(0f, y, salesContent.width, 24f);
                    if (row % 2 == 1) Widgets.DrawLightHighlight(line);
                    Text.Font = GameFont.Tiny;
                    Widgets.Label(new Rect(0f, y, 52f, 24f), "D" + sale.Day);
                    Widgets.Label(new Rect(56f, y, 170f, 24f), sale.Product.LabelCap.ToString());
                    Widgets.Label(new Rect(230f, y, 52f, 24f), "x" + sale.Quantity);
                    Widgets.Label(new Rect(286f, y, 78f, 24f),
                        sale.UnitPrice.ToStringDecimalIfSmall() + " " + "VTEHub.Market.SilverUnit".Translate());
                    Widgets.Label(new Rect(366f, y, 92f, 24f), sale.Total.ToStringMoney());
                    float ratio = sale.PriceRatio;
                    GUI.color = ratio < 0.95f ? new Color(0.45f, 0.85f, 0.45f)
                        : ratio > 1.05f ? new Color(0.9f, 0.4f, 0.35f) : new Color(0.72f, 0.72f, 0.72f);
                    Widgets.Label(new Rect(462f, y, 70f, 24f), ((ratio - 1f) * 100f).ToString("+0.0;-0.0;0.0") + "%");
                    GUI.color = Color.white;
                    Text.Font = GameFont.Small;
                    row++;
                }
            }
            Widgets.EndScrollView();
        }
    }
}
