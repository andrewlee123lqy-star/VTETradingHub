# VTETradingHub / VTE 贸易中心 · 无股票投资版

把 Vanilla Trading Expanded（VTE）的行情、新闻、合约、银行和在线商城合并到一个窗口的轻量版本。

- 分支：**`无股票投资版`**（`main` 分支保留完整股票/K线/AI 投资者版本）
- 当前版本：**2.0.0**
- 适用游戏：**RimWorld 1.7.x**（本地验证版本 1.7.5028 / Waylith）
- 依赖：[Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077)、[Vanilla Trading Expanded](https://steamcommunity.com/sharedfiles/filedetails/?id=2785616901)
- 加载顺序：Harmony → Vanilla Trading Expanded → VTETradingHub

## 这个版本移除了什么

- 「股票/K线」页签：股票交易、五档盘口、日 K/5/10/20 日 K、持仓页、公司估值/盈利卡。
- 「AI 投资者」页签与全部 30 个神经网络模型、3 个规则投资者、投资者 CSV、`Models/` 资产。
- 股票价格模型、GARCH/均值回复/涨跌停、公司季度财报、财报信件与财报修订、股票估值、公司库存报告的股票侧逻辑。
- 公司/行业板块/全市场三类自建新闻及其 Worker（这些新闻只用于影响股价）。
- 所有股票/模型/投资者/财报相关设置、键位、翻译和文档。
- 终端菜单里的原版 VTE「打开股票市场」入口，以及原版股票任务/旧股票结算的兜底拦截。

保留的内容：**行情、新闻（仅商品/贸易类）、合约、银行、商城、供应商库存与每日 5–10 条商品新闻**。

## 功能

### 1. 贸易中心窗口

- 选中交易终端会多出一个「打开贸易中心」按钮；右键终端也会多一个入口。
- 页签只剩 5 个：**行情 / 新闻 / 合约 / 银行 / 商城**。
- 行情、新闻、合约页内嵌 VTE 原有界面；银行与商城页为本 Mod 实现。
- 打开贸易中心时游戏暂停（与旧版非股票页签一致）。

### 2. 银行

- 存取款手续费 0%~20% 曲线（好感 -100 为 20%，0 为 10%，80 及以上为 0%）。
- 存款按日结息并复利入账，年化利率围绕全局基准利率波动，派系好感决定银行利差。
- 新贷款按政策利率浮动并设置高于存款利率的下限。
- 可在 Mod 设置关闭存款利息或调整基准利率/波动。

### 3. 在线商城

- 每家公司按 15 个游戏日为一季，从自身贸易类别选一种标准堆叠商品；季末未售库存作废并换品。
- 所有公司每日限量补货，商城订单与模拟销量共用库存；跨季已预留订单仍按原路径送达或丢件赔付。
- 商城挂单价格跟随 VTE 行情；运费随物流指数、VTE 燃油价格和派系好感浮动；到货 1~5 天，有概率丢件，丢件全额赔付货值（运费不退）。
- 使用选中 VTE 银行余额支付；订单独立保存，读档/关窗口不丢。
- 可在 Mod 设置调整基础运费率、物流波动、丢件率与经营压力。

### 4. 每日商品新闻

- 每天固定生成 **5–10 条**商品/贸易新闻，数量由游戏日确定；当天已有新闻计入额度，不重复追加。
- 只从 **VTE 原生派系/定居点商品新闻** 与 **本 Mod 的 6 种全球商品事件** 中抽取：
  - 全球航运中断、农业丰收、能源危机、军备竞赛、医疗突破、奢侈品繁荣。
- 只影响 VTE 商品价格与商城供货成本；不再生成公司、板块、全市场股价新闻。
- 每条新闻价格冲击默认乘以 **35%**，可在 Mod 设置中调整到 10%–100%；关闭后恢复 VTE 原生随机新闻行为。
- 中文游戏使用新增 6 种全球商品事件的中文文本；VTE 原生商品新闻文本仍由 VTE 自身提供，没有中文翻译，因此中文游戏仍可能出现中英混排。

### 5. 无股票保护

- `BuildingTradingTerminal_Patch` 会从终端菜单过滤原版 `VTE.OpenStockMarket` 选项。
- `NoStockGuard.cs` 兜底拦截 `JobDriver_OpenStockMarket.DoAction` 与旧 `TransactionProcess` 股票结算，避免从其他入口进入股票交易。
- 本 Mod 不再包含 `NeuralNet*`、`StockDynamics`、`StockMarketSession`、`AIInvestors`、`WorldResourceLedger` 中的股票/财报/投资者逻辑。

## 验证记录（2.0.0）

- 构建：RimWorld 1.7.5028 引用程序集 + VTE 1.6 程序集下 **0 警告 / 0 错误**。
- 8 个启用项（Harmony、Core/Royalty/Ideology/Biotech、VTE、VTETradingHub、临时探针）quick-test：
  - 贸易中心只显示 5 个页签：行情、新闻、合约、银行、商城（截图见工作区 `logs/nostock-market.png`）。
  - 商城：30 家公司、30 条挂单；实测下单 1 件「清醒丸」，支付 135 银（货款 35 + 运费 100）；为验证交割把测试订单加速到当日，成功送达并清空订单队列。
  - 新闻：当天 10 条，Worker 只有 `NewsWorker_FactionAction`、`NewsWorker_SettlementAction`、`NewsWorker_GlobalTradeAction`；无公司/板块/宏观股价新闻。
  - 未加载任何 `Stock*`/`AIInvestor*` 组件；无 VTEHub 错误/异常。
- 96 项完整 Mod 列表读取旧股票存档（副本）验证：
  - 存档可加载；`hostStockComponents=0`；旧 `WorldResourceLedger` 的 32 个供应商与 32 条商城挂单正常恢复。
  - 已移除的旧股票组件（`StockDynamicsComponent` / `StockMarketSession` / `AIInvestorComponent`）与旧公司/板块/宏观新闻 Def 会在读档日志中报「找不到类/找不到 Def」；这是已移除内容的预期缺失，不影响加载与商城/银行。
  - 建议新开档以获得干净日志；旧存档的股票/投资者/财报数据不会恢复。

## 安装

1. 确保已安装 Harmony 和 Vanilla Trading Expanded。
2. 将本目录放进 RimWorld 的 `Mods` 文件夹，或使用仓库文件自行打包。
3. 在 Mod 列表中启用，放在 VTE 之后。**同一个 Mod 只能启用一个版本**；要玩完整股票版请切回 `main` 分支。
4. 重启游戏。

## 编译

仓库中的 `Assemblies/VTETradingHub.dll` 已按 RimWorld 1.7.5028 重新编译。需要自行重编时：

```powershell
dotnet build .\VTETradingHub.csproj -c Release -p:VteReference="C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\2785616901\1.6\Assemblies\VanillaTradingExpanded.dll"
```

- 依赖通过 NuGet 还原 `Krafs.Rimworld.Ref 1.7.5028` 与 `Lib.Harmony 3.0.0-rc.4`（仅编译引用，运行时由游戏/模组提供）。
- VTE 1.7 的 `loadFolders.xml` 仍指向其 `1.6/Assemblies/VanillaTradingExpanded.dll`，本项目与该实际加载的程序集编译匹配。

## 文件结构

```
VTETradingHub/
├─ VTETradingHub.csproj
├─ About/About.xml
├─ Assemblies/VTETradingHub.dll
├─ Defs/News/VTEHub_News.xml          # 仅 6 种全球商品事件
├─ Languages/ChineseSimplified/Keyed/VTEHub.xml
├─ Languages/ChineseSimplified/Keyed/VTEHub_News.xml
├─ Languages/English/Keyed/VTEHub.xml
└─ Source/
   ├─ VTETradingHub.cs                # 贸易中心窗口（行情/新闻/合约/银行/商城）
   ├─ Settings.cs                     # 银行、商城、经营压力、每日商品新闻
   ├─ BankFees.cs                     # 手续费曲线
   ├─ BankInterest.cs                 # 存款利息、政策利率、贷款浮动
   ├─ Marketplace.cs                  # 在线商城挂单、订单、空投送达
   ├─ WorldResourceLedger.cs          # 供应商库存、季度换品、商城预留与交割
   ├─ NewsDirector.cs                 # 每日 5–10 条商品新闻调度
   ├─ NewsEvents.cs                   # 全球商品新闻 Worker 与中文文本
   ├─ NoStockGuard.cs                 # 拦截原版 VTE 股票入口/旧股票结算
   └─ FoodTraders.cs                  # 补齐粮油轨道供应商
```

## 已知限制

- 本分支是**新版本**而不是旧股票存档的迁移工具：旧股票持仓/投资者/财报不会恢复；旧存档可加载但日志会提示已移除的组件/新闻缺失。
- 原版 VTE 股票市场被入口拦截，不再提供任何股票交易界面；若需要股票功能请使用 `main` 分支。
- 强依赖 VTE 的窗口和类型；VTE 更新其程序集后可能需要重新适配。当前 1.7 的 VTE 仍通过 `loadFolders.xml` 加载 1.6 程序集。
- 银行窗口利息行通过反射读取 `Window_Bank.bank` 字段，VTE 改字段名会失效。
- 商城自动选品限于可按件数交付的标准堆叠商品；有独特属性的装备、动物和其他个体商品由原版贸易处理。
- 未包含赌场功能。

## 版本记录

- **2.0.0**：无股票投资版：移除股票/K线、AI 投资者、股票模型与估值卡、投资者 CSV、模型资产、公司财报和公司/板块/宏观股价新闻；只保留行情、商品新闻、合约、银行与商城；屏蔽原版 VTE 股票入口
- **1.13.2**：旧存档规则账户 `tradeCount` 迁移修复（`main` 分支）
- **1.13.1**：模型页合并入股票页（`main` 分支）
- **1.13.0**：30 个神经网络 AI 投资者部署（`main` 分支）
- **1.12.0**：每日 5–10 条新闻调度与 35 种自建事件（`main` 分支）
- **1.11.3**：RimWorld 1.7.5028 / .NET 10 重新编译
- 更早的 1.0–1.11 历史记录保留在 `main` 分支
