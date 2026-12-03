# VTETradingHub / VTE 贸易中心

把 Vanilla Trading Expanded（VTE）的行情、新闻、股票、K 线、合约和银行合并到一个窗口，并在此基础上增加股票模型、银行存款利息和在线商城。

- 当前版本：**1.8.0**
- 适用游戏：**RimWorld 1.6.x**（开发与校验版本 1.6.4871）
- 依赖：[Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077)、[Vanilla Trading Expanded](https://steamcommunity.com/sharedfiles/filedetails/?id=2785616901)
- 加载顺序：Harmony → Vanilla Trading Expanded → VTETradingHub

## 版本号规则

- **第三位**（1.7.x）：修 bug、UI 对齐、文案、数值微调
- **第二位**（1.x.0）：新增页面、功能模块或新系统
- **第一位**（x.0.0）：大型重构或不兼容变更

当前 1.8.0 对应“商城物流波动与丢件”这一功能模块；之后的纯修复只递增第三位，例如 1.8.1、1.8.2，直到新增下一个页面/模块才进入 1.9.0。

## 当前版本状态

1.8.0 是**可编译、可通过 Harmony PatchAll 校验**的开发版本，已包含编译好的 DLL。

已经验证的部分：

- 全部源码在 RimWorld 1.6 的 `Assembly-CSharp.dll`、VTE 1.6 DLL、Harmony 1.6 下编译通过
- 用真实程序集加载并执行 `PatchAll` 通过
- 股票模型、银行存款利率、手续费曲线和贷款下限做过离线数值验证

尚未完成的部分：

- 交易中心各页签的最终 UI 排版没有逐页实机走查
- 在线商城的真实下单、等待、空投送达闭环没有完整实机验收
- 没有做 1.7 适配或测试

建议使用前备份存档；如果出现红字，请提交 `Player.log` 和相关截图。

## 功能

### 1. 合并式贸易中心

- 选中交易终端出现「打开贸易中心」按钮，自动选择社交最高且能到达终端的殖民者
- 右键终端也可打开
- 页签：行情、新闻、股票/K线、合约、银行、模型、商城
- 银行页可在各派系银行之间切换
- 银行窗口底部显示存款年利率和昨日利息

### 2. 股票/K线合并页

- 股票交易和 K 线合并为一个「股票/K线」页
- 左侧公司列表，右上 K 线，右下交易面板
- 价格直接使用 VTE 当前价，买卖从页内选中的 VTE 银行直接扣款/入账
- 不额外收股票手续费
- 显示持股数、平均成本、浮动盈亏，可勾选关注公司新闻
- 页内子标签「交易 / 我的持仓」
- 持仓页显示：公司、持股数、均价、现价、市值、组合占比、浮动盈亏、收益率
- 顶部汇总总市值、总成本、总盈亏、总收益率和银行余额
- 持仓行可直接点「交易」回到该公司的交易页
- 贸易中心不再内嵌 VTE 原生股票窗口

### 3. 聚合 K 线

VTE 只记录每日收盘价，没有日内 OHLC。本 Mod 按 5/10/20 日聚合：

- 开盘 = 区间首日收盘
- 收盘 = 区间末日收盘
- 最高/最低 = 区间极值

### 4. 股票价格模型

- 每家公司有最小经营模型：产能 → 库存 → 销量 → 收入/成本/利润
- 股票有内在价值锚，价格向锚均值回复
- GARCH(1,1) 波动率聚集、小概率跳跃
- 每日涨跌幅上限默认 ±10%
- 每 15 个游戏日（1 quadrum）结算季度财报
- 财报超预期/不及预期会修正内在价值
- 「模型」页显示现价、估值区间、低估/合理/高估判断、日波动、库存、涨跌停状态、季度营收和利润
- 估值由经营模型估算，带约 ±10%~25% 误差区间；区间内视为合理，不构成买卖保证

### 5. 银行存款与贷款

- 存款按日计息、每日复利入账
- 全局政策利率默认年化 16%，会均值回复波动
- 各银行按派系好感加减存款利差
- 新贷款按政策利率浮动，并设置高于存款利率的下限，避免借低存高
- 已有贷款保持原合同，不追溯修改
- 存款利率和贷款下限可在 Mod 设置里调整

### 6. 银行手续费曲线

存取款手续费从原版的 5%~40% 调整为 0%~20%：

| 好感度 | 手续费 |
|---|---|
| -100 | 20% |
| -50 | 15% |
| 0 | 10% |
| 50 | 4% |
| 80~100 | 0% |

该曲线覆盖存款、取款、界面显示和贷款手续费计算。

### 7. 在线商城

- 按 VTE 轨道公司的贸易类型生成挂单，每家公司最多 12 条
- 敌对派系不挂单
- 商品单价跟随 VTE 当前行情；有品质/材质的商品按实际 MarketValue 折算
- 挂单每 15 个游戏日刷新
- 用选中的 VTE 银行余额支付
- 运费随全局物流指数、VTE 燃油价格和派系好感浮动，最低 100 银
- 到货时间 1~5 天波动
- 有概率丢件，丢件全额赔付货值，运费不退
- 下单后由空投仓送到殖民地贸易落点
- 订单独立保存，读档/关窗口不会丢

## 安装

1. 确保已安装 Harmony 和 Vanilla Trading Expanded。
2. 将本目录放进 RimWorld 的 `Mods` 文件夹，或使用仓库中的文件自行打包。
3. 在 Mod 列表中启用，放在 VTE 之后。
4. 重启游戏。老存档可直接加载，不需要新档。

删除本 Mod 不会破坏 VTE 的存档；但尚未送达的商城订单会随 Mod 一起消失。

## 编译

仓库中的 `Assemblies/VTETradingHub.dll` 已编译。需要自行重编时：

- 源文件：`Source/*.cs`
- 目标框架：.NET Framework 4.x，C# 5 语法
- 引用：RimWorld 1.6 的 `Assembly-CSharp.dll`、`UnityEngine*.dll`、`netstandard.dll`、`System.Runtime.dll`，Harmony 的 `0Harmony.dll`，VTE 的 `VanillaTradingExpanded.dll`

编译命令示意：

```bash
csc -target:library -out:Assemblies/VTETradingHub.dll \
  -reference:Assembly-CSharp.dll \
  -reference:UnityEngine.dll \
  -reference:UnityEngine.CoreModule.dll \
  -reference:UnityEngine.IMGUIModule.dll \
  -reference:UnityEngine.TextRenderingModule.dll \
  -reference:netstandard.dll \
  -reference:System.Runtime.dll \
  -reference:0Harmony.dll \
  -reference:VanillaTradingExpanded.dll \
  Source/*.cs
```

## 文件结构

```
VTETradingHub/
├─ About/About.xml
├─ Assemblies/VTETradingHub.dll
├─ Languages/ChineseSimplified/Keyed/VTEHub.xml
├─ Languages/English/Keyed/VTEHub.xml
└─ Source/
   ├─ VTETradingHub.cs   # 贸易中心窗口、K线、模型页、商城页
   ├─ StockDynamics.cs   # 股票经营模型与季度财报
   ├─ BankInterest.cs    # 存款利息、政策利率、贷款浮动
   ├─ BankFees.cs        # 手续费曲线
   ├─ Marketplace.cs     # 在线商城挂单、订单、空投送达
   └─ Settings.cs        # Mod 设置
```

## 已知限制

- 强依赖 VTE 1.6 的窗口和类型；VTE 更新后可能需要重新适配
- 银行窗口利息行通过反射读取 `Window_Bank.bank` 字段，VTE 改字段名会失效
- 商城挂单由各贸易类型的库存生成器产生，可能包含不适合零售的物品，后续可按实际列表调整过滤
- 股票模型目前不会因为玩家供货、袭击工厂等行为直接改变公司产能/库存
- K 线不是标准日内 OHLC
- 未包含赌场功能

## 版本记录

- **1.8.0**：商城物流价格/时效波动与丢件赔付
- **1.7.0**：自动补齐金穗粮油、丰收篮果蔬两家 VTE 粮油公司
- **1.6.1**：修复股票/K线页子标签被公司列表遮住的问题
- **1.6.0**：股票/K线页新增「我的持仓」子页面
- **1.5.1**：模型页改为估值区间和低估/合理/高估判断，校准锚公式
- **1.5.0**：股票和 K 线合并为「股票/K线」页，交易改用单银行直接成交
- **1.4.1**：修复商城数量 `+/-` 按钮被输入框旧值覆盖的问题；敌对派系不挂单
- **1.4.0**：新增在线商城
- **1.3.1**：银行手续费改为 0%~20% 曲线
- **1.3.0**：存款利息、政策利率、新贷款浮动
- **1.2.0**：季度财报、营收/利润、库存损耗
- **1.1.0**：股票经营模型、GARCH、涨跌停、模型页
- **1.0.0**：合并贸易中心、聚合 K 线
