# Design Document

## Overview

本设计描述 `unity-tcg-card-game` 的完整技术方案：一款 Unity 客户端 + 专用服务端的回合制 TCG。设计的核心取舍由需求已经固定下来：**服务端权威**、**规则引擎为纯 C#**、**给定随机种子可完全重放**、**按 Player_Side 过滤隐藏信息**、**基于事件序列同步并支持快照恢复**。

因此整体方案围绕一个中心构件展开：一个不依赖 `UnityEngine` 的确定性状态机 `Rules_Engine`。它有三个宿主：

| 宿主 | 用途 | 是否权威 |
| --- | --- | --- |
| `MyCard.Server`（.NET 控制台进程） | 在线对局 | 是 |
| `MyCard.Client`（Unity 运行时） | 与 AI_Opponent 的本地对局（Requirement 12） | 是（本地对局中） |
| 测试宿主（xUnit + 属性测试） | 规则验证、重放校验 | 不适用 |

在线对局中客户端**不运行** Rules_Engine 实例，只维护一份由 Game_Event 驱动的 `Player_View`（受过滤的状态副本）。这样避免了「客户端预测 + 回滚」的复杂度，也从结构上排除了客户端权威分歧（Requirement 10.1）。需求中提到的「本地预演」由 Requirement 12 的 AI 对局与 AI 搜索共用同一引擎来满足，而不是用于在线对局的乐观预测。

### 关键设计决策

| 决策 | 选择 | 理由 |
| --- | --- | --- |
| 引擎纯度 | `MyCard.Core` 程序集设置 `noEngineReferences: true` | 编译期强制「无 Unity API 依赖」，可被 .NET 服务端与 xUnit 直接引用（Unity Assembly Definition 支持该开关） |
| 代码共享方式 | 服务端/测试工程用 `<Compile Include="../../Assets/Scripts/Core/**/*.cs">` glob 引用同一份源码 | 避免 DLL 双向同步；单一事实来源，重构不会产生两套规则 |
| 时间处理 | 引擎不读时钟；所有时间推进以带 `MatchClockMs` 时间戳的输入进入引擎 | 保证可重放性（Requirement 4.9 / 15.6）：日志里记录了时间戳，重放即可复现超时行为 |
| 随机源 | 自实现 PCG32 + Fisher–Yates，禁用 `System.Random`/`UnityEngine.Random` | `System.Random` 的算法在不同 .NET 运行时之间不保证一致，跨进程重放会分歧 |
| 状态可变性 | `Game_State` 为可变类 + `Clone()`；引擎在克隆体上试算，成功才换入 | 满足「被拒绝的操作状态完全不变」（10.3）的结构性保证；同时让 Hard 难度 AI 的搜索克隆足够便宜 |
| 卡牌数据格式 | JSON Lines（每行一个卡牌 JSON 对象） | 需求 1.5 要求报出**出错行号**；JSONL 天然一行一条目，且序列化输出可规范化以满足往返一致性 |
| 套牌码编码 | varint 序列（版本 + 职业 + 卡池指纹 + (序号, 份数) 对）→ Base64Url | 直接编码卡牌 ID 会超过 256 字符上限（3.10）；序号化后约 130 字符 |
| 传输层 | WebSocket over TLS（服务端 Kestrel，客户端 `ClientWebSocket`） | 项目未安装任何 Unity 网络包；WebSocket 提供有序可靠的消息帧，天然契合「事件序列 + 序号」模型，并满足 13.12 的传输加密要求 |
| 序列化 | Newtonsoft.Json（`com.unity.nuget.newtonsoft-json`） | 客户端与服务端可用同一套 DTO 与合约代码 |
| 属性测试库 | CsCheck（xUnit 宿主） | 单包、无 FSharp.Core 依赖、收缩能力强；不自行实现属性测试框架 |

### 环境基线

- Unity 2022.3 LTS（`ProjectVersion.txt`），API 兼容级别 .NET Standard 2.1，C# 9。
- 需新增 Unity 包：`com.unity.nuget.newtonsoft-json`（`com.unity.test-framework` 已由 `com.unity.feature.development` 引入）。
- 服务端与测试工程：.NET 8，`net8.0`；共享源码以 `netstandard2.1` 语法为下限书写。
- 解决方案文件命名为 `MyCard.Server.sln`，避免与 Unity 自动生成的 `MyCard.sln` 冲突。

## Architecture

### 程序集与依赖

```mermaid
graph TD
    Core["MyCard.Core<br/>纯 C#，noEngineReferences<br/>卡牌 / 套牌 / 规则 / 效果 / 事件 / 随机 / 日志"]
    Proto["MyCard.Protocol<br/>纯 C#<br/>消息信封 + DTO + JSON 编解码"]
    AI["MyCard.AI<br/>纯 C#<br/>选择器 / 评分 / 搜索"]
    Client["MyCard.Client<br/>Unity<br/>UI_Shell / 表现播放 / 网络客户端 / 本地 AI 会话"]
    SrvLogic["MyCard.ServerLogic<br/>纯 C#（服务端专用）<br/>账号 / 匹配队列 / 会话凭据 / 连接监督 / 日志存储"]
    Srv["MyCard.Server<br/>.NET 8 + Kestrel<br/>WebSocket 端点 / 对局会话调度"]
    CoreT["MyCard.Core.Tests<br/>xUnit + CsCheck"]
    SrvT["MyCard.ServerLogic.Tests<br/>xUnit + CsCheck"]
    ClientT["MyCard.Client.Tests<br/>Unity Test Framework"]

    AI --> Core
    Proto --> Core
    Client --> Core
    Client --> Proto
    Client --> AI
    SrvLogic --> Core
    SrvLogic --> Proto
    Srv --> SrvLogic
    CoreT --> Core
    CoreT --> AI
    SrvT --> SrvLogic
    ClientT --> Client
```

约束：`MyCard.Core`、`MyCard.Protocol`、`MyCard.AI` 不引用 `UnityEngine`；`MyCard.ServerLogic` 与 `MyCard.Server` 不被客户端引用，因此账号哈希、匹配队列、权威日志等逻辑不会随客户端分发。

### 目录结构

```
Assets/
  Scripts/
    Core/        MyCard.Core.asmdef        (noEngineReferences: true)
      Cards/ Decks/ Match/ Rules/ Effects/ Events/ Rng/ Log/
    Protocol/    MyCard.Protocol.asmdef    (noEngineReferences: true)
    AI/          MyCard.AI.asmdef          (noEngineReferences: true)
    Client/      MyCard.Client.asmdef
      Shell/ Screens/ Match/ Net/ LocalPlay/ ViewModels/
  StreamingAssets/CardData/cards.jsonl
  Tests/EditMode/  MyCard.Client.Tests.asmdef
Server/
  MyCard.ServerLogic/   (Accounts/ Matchmaking/ Sessions/ Logging/ + .csproj)
  MyCard.Server/        (Program.cs, WebSocketEndpoint.cs, MatchActor.cs + .csproj)
Tests/
  MyCard.Core.Tests/        (Generators/ Properties/ Examples/)
  MyCard.ServerLogic.Tests/
MyCard.Server.sln
```

### 部署拓扑

```mermaid
graph LR
    C1[Game_Client A] -- wss --> GW[MyCard.Server<br/>Kestrel WebSocket]
    C2[Game_Client B] -- wss --> GW
    GW --> ACC[Account_Service]
    GW --> MM[Matchmaking_Service]
    GW --> MA["MatchActor 池<br/>每个 Match 一个单线程 actor"]
    MA --> RE[权威 Rules_Engine 实例]
    MA --> LOG[Match_Log_Store]
    ACC --> DB[(账号 / Collection / Deck 存储)]
    LOG --> FS[(对局日志，保留 7 天)]
    C3[Game_Client 离线] --> LRE["本地 Rules_Engine + AI_Opponent"]
```

### 在线对局数据流

```mermaid
sequenceDiagram
    participant U as 玩家
    participant CL as Game_Client
    participant MA as MatchActor（服务端）
    participant RE as Rules_Engine
    participant LG as Match_Log

    U->>CL: 点击出牌
    CL->>CL: 界面元素置为等待状态（10.9）
    CL->>MA: SubmitAction{actionSeq, action, sessionToken}
    MA->>MA: 校验 Session_Token、去重（actionSeq）
    MA->>RE: Apply(MatchInput{clockMs, side, action})
    alt 合法
        RE-->>MA: Accepted{newState, events[]}
        MA->>LG: 追加操作记录 + 事件记录（未过滤）
        MA-->>CL: Ack + EventBatch（按 side 过滤，序号连续）
        MA-->>CL: EventBatch（对手，按其 side 过滤）
        CL->>CL: 按序号升序播放，更新 Player_View
    else 非法
        RE-->>MA: Rejected{reason}（状态逐字段不变）
        MA-->>CL: Reject{reason}
        CL->>CL: 解除等待状态并提示
    end
```

### 确定性与时间模型

引擎的唯一输入类型是 `MatchInput`，它把「玩家意图」和「时间推进」统一成可记录、可重放的离散事件：

```mermaid
graph LR
    A["MatchInput<br/>{ MatchClockMs, Side, Payload }"] --> B{Payload}
    B --> P1[PlayerAction<br/>打出/攻击/英雄技能/结束回合/投降/替换提交]
    B --> P2[TimerExpiry<br/>替换倒计时 / 回合 75 秒 / 断线自动结束回合]
```

规则：
1. 引擎内部**不调用**任何时钟 API。`MatchClockMs` 由宿主（MatchActor 或本地会话）在入队时戳上，单位毫秒，自 Match 开始单调递增。
2. 引擎在 `Game_State` 中维护 `PhaseDeadlineMs`。收到时间戳大于 `PhaseDeadlineMs` 的 `PlayerAction` 时拒绝（Requirement 5.14）；`TimerExpiry` 只在时间戳 ≥ `PhaseDeadlineMs` 时被接受。
3. Match_Log 记录每个 `MatchInput`（含时间戳），所以重放能复现超时导致的自动结束回合，满足 15.6 的「逐条一致」。
4. 所有随机取值只来自 `Match_Random`（PCG32，由 Match 初始化种子构造）。引擎中禁止 `DateTime.Now`、`Guid.NewGuid()`、`System.Random`、哈希序遍历（字典迭代统一走显式排序的键列表）。

`Card_Instance` 的实例 ID 与 `ZoneEntrySeq` 均来自 `Game_State` 内的单调计数器，而非 GUID，保证重放时逐字段相等。

### 隐藏信息模型

```mermaid
graph TD
    GS["权威 Game_State<br/>（含双方手牌身份与牌库顺序）"]
    GS -->|"State_Projector.Project(state, A)"| VA["Player_View(A)"]
    GS -->|"State_Projector.Project(state, B)"| VB["Player_View(B)"]
    GS -->|"Rules_Engine 产出"| EV["Game_Event 序列（完整）"]
    EV -->|"Event_Filter.Filter(e, A)"| EA["A 可见事件"]
    EV -->|"Event_Filter.Filter(e, B)"| EB["B 可见事件"]
    EV --> LOG["Match_Log（不过滤，15.3）"]
    EA --> RA["Client_State_Reducer"] --> VA2["客户端 Player_View(A) 副本"]
```

不变的对应关系（也是后文属性 22/24/25 的断言）：把 `Event_Filter` 过滤后的事件序列喂给 `Client_State_Reducer`，得到的副本必须等于 `State_Projector.Project(权威状态, side)`。对手手牌与双方牌库中的卡只暴露 `InstanceId` 与张数，卡牌 ID、名称、费用、属性一律置空（Requirement 10.6）。

### 效果结算模型

```mermaid
graph TD
    A[接受一个 PlayerAction] --> B[目标合法性校验]
    B -->|非法| Z[拒绝，状态不变]
    B -->|合法| C[扣除法力费用]
    C --> D[压入卡牌效果原语队列]
    D --> E{取出下一个效果原语}
    E -->|队列空| H[死亡结算收敛循环]
    E --> F[结算原语：目标失效则跳过并产出事件]
    F --> G[收集本次激活的 Trigger 到待结算队列]
    G --> E2{"深度 < 20 ?"}
    E2 -->|是| E
    E2 -->|否| T[产出连锁被截断事件，丢弃未开始的 Trigger]
    T --> H
    H --> I{"存在生命值 ≤ 0 的 Card_Instance ?"}
    I -->|是| J[移入 Graveyard，按 ZoneEntrySeq 顺序结算亡语] --> H
    I -->|否| K[检查胜负判定] --> L[返回事件序列]
```

关键点：Trigger 不在原语结算中途递归执行，而是入队，在当前原语结算完成后按激活顺序结算（7.7）；同一 Game_Event 上多个 Trigger 按所属 `Card_Instance` 的 `(ZoneEntrySeq, ZoneIndex)` 升序结算（7.8）；死亡结算是一个不动点循环（7.12）。

## Components and Interfaces

### 1. 卡牌数据（`Core/Cards`）

```csharp
public enum CardType { Minion, Spell, Weapon, HeroPower }
public enum Rarity { Basic, Common, Rare, Epic, Legendary }
public enum HeroClass { Neutral, Warrior, Mage, Hunter, Priest }

public sealed class CardDefinition          // 运行期只读
{
    public string CardId { get; }            // 1..64，集合内唯一
    public string Name { get; }              // 1..40
    public string Text { get; }              // 0..300
    public int ManaCost { get; }             // 0..30
    public CardType Type { get; }
    public Rarity Rarity { get; }
    public HeroClass Class { get; }
    public string EffectScriptRef { get; }   // 0..64；Spell/HeroPower 必须非空
    public int? BaseAttack { get; }          // Minion/Weapon: 0..99
    public int? BaseHealth { get; }          // Minion: 1..99
    public int? Durability { get; }          // Weapon: 1..99
    public TargetRule TargetRule { get; }    // 由效果脚本声明的合法目标集合规则
}

public interface ICardParser
{
    ParseOutcome Parse(string text);         // 全量校验，全有或全无
}

public readonly struct ParseOutcome
{
    public bool Success { get; }
    public CardPool Pool { get; }                       // 失败时为 null
    public IReadOnlyList<ParseError> Errors { get; }    // 失败时列出全部错误
}

public sealed class ParseError
{
    public int LineNumber { get; }        // 1 起
    public string CardId { get; }         // 可为空（行本身无法解析时）
    public string FieldName { get; }
    public ParseErrorKind Kind { get; }   // Malformed, MissingField, OutOfRange,
                                          // BadEnum, DuplicateId, UnknownEffectScript, UnknownField
    public IReadOnlyList<int> DuplicateLines { get; }   // DuplicateId 时列出各次出现行号
}

public sealed class CardPoolStore     // 持有「上一次成功加载的集合」
{
    public LoadStatus Status { get; }  // NotLoaded, Loaded
    public CardPool Pool { get; }      // NotLoaded 时为空集合
    public ParseOutcome Reload(string text);   // 失败时保持 Pool 不变（1.5 / 1.11）
}

public interface ICardSerializer { string Serialize(CardPool pool); }   // 规范化输出
public interface IEffectScriptRegistry { bool IsRegistered(string effectScriptRef); }
```

`CardPool` 内部同时维护按 `CardId` 排序的列表，`Card_Index_Registry` 由该排序列表派生序号，供套牌码使用；并暴露 `PoolFingerprint`（对全部卡牌 ID 有序拼接后的 FNV-1a 32 位摘要），供套牌码校验卡池一致性。

### 2. 套牌（`Core/Decks`）

```csharp
public sealed class Deck
{
    public string Name { get; }                       // 1..24，非全空白
    public HeroClass Class { get; }
    public IReadOnlyList<DeckEntry> Entries { get; }   // ≤ 30 条
}
public readonly struct DeckEntry { public string CardId { get; } public int Copies { get; } }  // 1 或 2

public interface IDeckValidator
{
    DeckValidationResult Validate(Deck deck, CardPool pool, Collection collection);
}

public sealed class DeckValidationResult
{
    public bool IsLegal { get; }        // 满足 3.2/3.3/3.4/3.5 全部约束
    public bool IsIncomplete { get; }   // 3.9：其余约束满足但份数和 < 30
    public bool IsPlayable => IsLegal && !IsIncomplete;
    public IReadOnlyList<DeckViolation> Violations { get; }  // 类别：TotalCount, DuplicateOrCopies,
                                                            // LegendaryLimit, ClassMismatch, NotOwned, NameLength
}

public interface IDeckCodeCodec
{
    string Encode(Deck deck, CardIndexRegistry registry);          // ≤ 256 可见 ASCII
    DeckCodeResult Decode(string code, CardIndexRegistry registry);// 失败给出原因类别
}
```

### 3. 对局状态（`Core/Match`）

```csharp
public enum ZoneKind { Hand, Board, DrawPile, Graveyard }
public enum MatchPhase { Mulligan, Action, Finished }
public enum PlayerSide { First, Second }

public sealed class CardInstance
{
    public int InstanceId { get; }           // Game_State 内单调计数器
    public string CardId { get; }
    public PlayerSide Owner { get; }
    public ZoneKind Zone { get; internal set; }
    public int ZoneEntrySeq { get; internal set; }   // 进入当前区域的全局单调序号（决定 Trigger 顺序）
    public int CurrentAttack { get; internal set; }
    public int CurrentHealth { get; internal set; }
    public int MaxHealth { get; internal set; }
    public int AttacksThisTurn { get; internal set; }
    public bool CanAttack { get; internal set; }
    public StatusFlags Status { get; internal set; }  // Taunt, Charge
    public bool IsCoin { get; }                       // 法力水晶补偿卡
    public CardInstance Clone();
}

public sealed class PlayerState
{
    public HeroState Hero { get; }
    public int ManaCrystals { get; internal set; }      // ≤ 10
    public int AvailableMana { get; internal set; }     // ≤ ManaCrystals（Coin 例外见下）
    public int BonusMana { get; internal set; }         // Coin 提供的临时法力，用于保持 7.13 不变量
    public int FatigueCount { get; internal set; }
    public int HeroPowerUsesThisTurn { get; internal set; }
    public List<CardInstance> Hand { get; }             // ≤ 10
    public List<CardInstance> Board { get; }            // ≤ 7，索引即左右顺序
    public List<CardInstance> DrawPile { get; }         // 首位 = 顶部
    public List<CardInstance> Graveyard { get; }
    public bool MulliganSubmitted { get; internal set; }
    public bool IsDisconnected { get; internal set; }
}

public sealed class GameState
{
    public string MatchId { get; }
    public ulong Seed { get; }
    public MatchPhase Phase { get; internal set; }
    public PlayerSide CurrentTurn { get; internal set; }
    public int TurnNumber { get; internal set; }
    public long MatchClockMs { get; internal set; }
    public long PhaseDeadlineMs { get; internal set; }
    public MatchOutcome Outcome { get; internal set; }   // None / FirstWins / SecondWins / Draw
    public EndReason EndReason { get; internal set; }
    public MatchRandom Random { get; }                   // PCG32 状态，随 Clone 一起复制
    public GameState Clone();
    public bool StructuralEquals(GameState other);       // 逐字段比较，用于属性测试与重放校验
}
```

> `AvailableMana` 与 `BonusMana` 分离，是为了让「可用法力值不超过法力水晶上限」这条不变量（7.13）在使用法力水晶补偿卡后仍然成立：Coin 增加 `BonusMana`，支付时先扣 `BonusMana`，回合结束两者一起清零（5.13）。

### 4. 规则引擎（`Core/Rules`）

```csharp
public enum ActionKind { PlayCard, MinionAttack, UseHeroPower, EndTurn, Concede, SubmitMulligan }

public sealed class PlayerAction
{
    public ActionKind Kind { get; }
    public PlayerSide Side { get; }
    public int ActionSeq { get; }             // 提交方自增序号，用于服务端去重（10.12）
    public int? SourceInstanceId { get; }
    public int? TargetInstanceId { get; }     // 目标为英雄时用英雄的保留实例 ID
    public int? BoardIndex { get; }           // 打出 Minion 的位置索引
    public IReadOnlyList<int> MulliganInstanceIds { get; }
}

public sealed class MatchInput
{
    public long MatchClockMs { get; }
    public PlayerAction Action { get; }        // 与 Timer 二者其一
    public TimerExpiry Timer { get; }
}

public interface IRulesEngine
{
    GameState State { get; }                                     // 只读视角
    static GameState CreateMatch(MatchSetup setup);               // Requirement 4
    ApplyResult Apply(MatchInput input);
}

public sealed class ApplyResult
{
    public bool Accepted { get; }
    public RejectReason Reason { get; }                 // 非法时给出被违反的规则
    public IReadOnlyList<GameEvent> Events { get; }     // 仅 Accepted 时非空
}

public enum RejectReason
{
    None, NotYourTurn, NotInActionPhase, TurnAlreadyEnded, MatchFinished,
    InsufficientMana, BoardFull, HandNotContainCard, InvalidBoardIndex,
    InvalidTarget, MustAttackTaunt, AttackerCannotAttack, TargetIsOwn,
    HeroPowerAlreadyUsed, IllegalMulligan, MulliganAlreadySubmitted, UnknownInstance,
    TimerNotDue
}

public interface ILegalActionEnumerator
{
    // 对己方可执行操作做规范化排序枚举；仅依赖可见信息，因此 GameState 与 Player_View 两种输入等价
    IReadOnlyList<PlayerAction> Enumerate(PlayerView view);
    IReadOnlyList<PlayerAction> Enumerate(GameState state, PlayerSide side);
}
```

宿主把倒计时提前上报属于宿主缺陷而非玩家操作错误，单独一个取值以免与「未进入行动阶段」混淆；对三种 `TimerKind` 通用。

`Apply` 的实现骨架保证「拒绝即不变」：

```csharp
public ApplyResult Apply(MatchInput input)
{
    var candidate = _state.Clone();
    var events = new List<GameEvent>();
    var reason = _validator.Validate(candidate, input);
    if (reason != RejectReason.None) return ApplyResult.Reject(reason);   // _state 从未被触碰
    _mutator.Execute(candidate, input, events);
    _effectResolver.Drain(candidate, events);
    _deathProcessor.RunToFixpoint(candidate, events);
    _outcomeJudge.Evaluate(candidate, events);
    Debug.Assert(StateInvariants.Check(candidate));                       // 7.13
    _state = candidate;
    return ApplyResult.Accept(events);
}
```

`Legal_Action_Enumerator` 是 UI 高亮（14.5/14.6）、AI 决策（12.2/12.9）与属性测试「合法性判定一致性」的共同来源，避免三处各写一套判定。

### 5. 效果结算（`Core/Effects`）

```csharp
public enum EffectKind { DealDamage, Heal, DrawCards, SummonMinion, ModifyStat,
                         Destroy, ApplyStatus, GenerateCard }
public enum TriggerKind { Battlecry, Deathrattle, TurnStart, TurnEnd, TookDamage }

public interface IEffectScript
{
    string Ref { get; }
    TargetRule TargetRule { get; }
    IReadOnlyList<EffectPrimitive> Primitives { get; }
    IReadOnlyList<TriggerDefinition> Triggers { get; }
}

public sealed class EffectResolver
{
    public const int MaxChainDepth = 20;
    public void Drain(GameState s, List<GameEvent> events);      // 原语队列 + Trigger 队列
}

public sealed class TargetSelector
{
    public IReadOnlyList<int> LegalTargets(GameState s, PlayerSide side, CardDefinition def);
    public bool IsLegalTarget(GameState s, PlayerSide side, CardDefinition def, int targetId);
}
```

效果脚本以数据描述（JSON 里的原语列表）+ 少量内置组合器实现，`IEffectScriptRegistry` 在启动时注册；`Card_Parser` 借它校验 `EffectScriptRef` 是否已注册（1.7）。

### 6. 事件与投影（`Core/Events`）

```csharp
public enum GameEventKind
{
    MatchStarted, MulliganResolved, TurnStarted, ManaCrystalGained, ManaSpent,
    CardDrawn, CardBurned, FatigueDamage, CardPlayed, MinionSummoned, MinionAttacked,
    DamageDealt, HealApplied, StatModified, StatusApplied, MinionDied, DeathrattleResolved,
    TargetInvalidated, TargetEffectSkipped, SummonSkippedBoardFull, ChainTruncated,
    HeroPowerUsed, TurnEnded, MatchFinished
}

public sealed class GameEvent
{
    public int Sequence { get; internal set; }   // 每个 Match 内自 1 起连续递增
    public int CausedByActionSeq { get; }
    public GameEventKind Kind { get; }
    public EventPayload Payload { get; }
}

public static class StateProjector { public static PlayerView Project(GameState s, PlayerSide side); }
public static class EventFilter    { public static GameEvent Filter(GameEvent e, PlayerSide side); }
public sealed class ClientStateReducer { public PlayerView Apply(PlayerView view, GameEvent e); }
```

### 7. 对局日志与重放（`Core/Log`）

```csharp
public sealed class MatchLog
{
    public MatchLogHeader Header { get; }        // MatchId, StartedAtUtc, Seed, 双方标识, 双方完整卡牌列表, 先后手
    public IReadOnlyList<LoggedInput> Inputs { get; }   // 已接受的 MatchInput + ActionSeq
    public IReadOnlyList<GameEvent> Events { get; }     // 未过滤，含 Sequence 与 CausedByActionSeq
    public MatchLogStatus Status { get; }        // Open, Finished, AbortedByException
}

public sealed class ReplayRunner
{
    public ReplayReport Replay(MatchLog log);    // 15.6 / 15.7
}
public sealed class ReplayReport
{
    public bool Matches { get; }
    public int? FirstDivergentEventSequence { get; }
    public GameEvent LoggedValue { get; }
    public GameEvent ReplayedValue { get; }
}
```

### 8. AI（`AI/`）

```csharp
public enum AiDifficulty { Easy, Normal, Hard }

public interface IActionSelector
{
    // 只接收 Player_View：从签名上保证 AI 无法访问对手手牌身份与牌库顺序（12.3）
    PlayerAction Select(PlayerView view, IReadOnlyList<PlayerAction> legal, AiBudget budget);
}

public sealed class RandomSelector  : IActionSelector { }   // Easy：以 AI 侧独立随机源均匀选择
public sealed class GreedySelector  : IActionSelector { }   // Normal：单步评分，平局取 legal 中最小下标
public sealed class SearchSelector  : IActionSelector { }   // Hard：本方回合序列搜索，预算 3s，超时取 best-so-far

public static class Evaluation
{
    // w1*(我方英雄有效生命 - 对方英雄有效生命) + w2*(我方场面攻血和 - 对方场面攻血和) - w3*剩余可用法力
    public static int Score(PlayerView view);
}

public sealed class AiOpponent
{
    public PlayerAction NextAction(PlayerView view);   // 内含 ≤10 次非法重选（12.9）与兜底 EndTurn（12.10/12.13）
}
```

Hard 难度搜索时把 `Player_View` 中未知的牌（自己牌库顺序、对手手牌）填充为「无信息占位卡」，模拟抽牌只减少张数、不产生具体卡面，从而在获得搜索能力的同时不越过 12.3 的信息边界。

### 9. 服务端（`ServerLogic/`、`Server/`）

```csharp
public sealed class MatchActor           // 每个 Match 一个，串行处理（10.2）
{
    public Task<ActionAck> SubmitAsync(PlayerSide side, PlayerAction action, long clockMs);
    public Task<Snapshot> RequestSnapshotAsync(PlayerSide side);
}

public sealed class ActionDeduplicator   // (side, actionSeq) → 首次结果缓存（10.12）
{
    public bool TryGetCached(PlayerSide side, int actionSeq, out ActionAck ack);
    public void Remember(PlayerSide side, int actionSeq, ActionAck ack);
}

public sealed class MatchmakingQueue     // 纯逻辑，时钟注入
{
    public EnqueueResult Enqueue(string accountId, Deck deck, long joinedAtMs);
    public PairResult TryPair();                       // 按 (joinedAtMs, creationSeq) 取最早两条
    public bool Cancel(string accountId);
    public void RequeuePreservingJoinTime(QueueEntry entry);   // 9.7 / 9.11
}

public sealed class ConnectionSupervisor // 心跳 10s → 断线；断线 90s → 判负（Requirement 11）
{
    public IReadOnlyList<SupervisorEvent> OnHeartbeat(PlayerSide side, long clockMs);
    public IReadOnlyList<SupervisorEvent> OnTick(long clockMs);
    public IReadOnlyList<SupervisorEvent> OnReconnect(PlayerSide side, long clockMs);
}

public sealed class AccountService
{
    public RegisterResult Register(string accountId, string credential);   // PBKDF2-HMAC-SHA256
    public LoginResult Login(string accountId, string credential, long nowMs);
    public SaveDeckResult SaveDeck(string accountId, Deck deck);          // ≤ 9 个（3.13/3.14）
    public WriteResult WriteCollection(string accountId, Collection c);    // 事务性（2.6/2.9）
}

public sealed class LoginThrottle        // 5 分钟内 10 次失败 → 锁定 5 分钟（13.6/13.7）
public sealed class SessionTokenService  // 每账号最多 1 个有效凭据，24h 有效期（13.4/13.8）
public sealed class MatchLogStore        // 落盘 + ≤3 次重试 + 7 天保留（15.4/15.5）
```

### 10. 客户端（`Client/`）

```csharp
public sealed class UiShell              // 场景/界面栈：Login → MainMenu → Collection / DeckBuilder / DeckSelect → Match → Result
public sealed class MatchPresenter       // 消费 Player_View，驱动对局界面（Requirement 14.4）
public sealed class EventPlayer          // 按 Sequence 升序播放；播放中锁定交互（14.11）
public sealed class InteractionGate      // 提交后置等待态、5 秒未确认解锁（10.9/10.11）
public sealed class SyncGuard            // 序号缺口/状态不一致 → 请求快照；3 次失败 → 提示（10.8/10.13）
public sealed class NetworkClient        // wss + JSON 信封；心跳；重连尝试（11.7/11.8）
public sealed class LocalAiSession       // 本地 Rules_Engine + AiOpponent + 表现延迟（12.1/12.5/12.14）
public sealed class CollectionViewModel  // 筛选 + 分页（每页 ≤ 8）+ 「已拥有/总数」（Requirement 2）
public sealed class DeckBuilderViewModel // 增删卡、费用曲线、剩余张数、套牌码导入导出（Requirement 3）
```

## Data Models

### 卡牌数据文件（JSON Lines）

- 文件：`Assets/StreamingAssets/CardData/cards.jsonl`，UTF-8 无 BOM，`\n` 换行。
- 每个非空行必须是一个完整 JSON 对象；空行与以 `#` 开头的行被忽略但仍占用行号（错误定位用）。
- 未知字段视为格式错误（`UnknownField`），避免拼写错误静默生效。

```json
{"cardId":"neutral_river_croc","name":"河狸","text":"","manaCost":2,"type":"Minion","rarity":"Basic","class":"Neutral","effectScriptRef":"","baseAttack":2,"baseHealth":3}
{"cardId":"mage_fireball","name":"火球术","text":"造成 6 点伤害。","manaCost":4,"type":"Spell","rarity":"Basic","class":"Mage","effectScriptRef":"spell.damage.single.6"}
```

`Card_Serializer` 的规范化输出规则（保证往返一致性 1.9）：按 `cardId` 升序输出；键顺序固定为上表顺序；仅在字段适用时输出（`baseAttack`/`baseHealth`/`durability`）；数字不带前导零；字符串使用最小转义。

卡池规模要求（1.10）由构建期校验脚本检查：≥120 张，中立 ≥40 张，4 个职业各 ≥20 张。

### 套牌码二进制布局

| 段 | 编码 | 说明 |
| --- | --- | --- |
| Version | 1 字节 | 当前为 `0x01` |
| HeroClass | varint | `HeroClass` 枚举值 |
| PoolFingerprint | 4 字节小端 | 卡池 FNV-1a 摘要；不一致 → `PoolMismatch` |
| EntryCount | varint | ≤ 30 |
| Entries | `(ordinalDelta varint, copies varint)` × N | 按序号升序，存差值以压缩 |

外层 Base64Url（无填充）。30 条条目的最坏情况约 97 字节 → 130 个可见 ASCII 字符，满足 ≤256（3.10）。解码失败类别：`TooLong`、`NonAsciiChar`、`BadBase64`、`BadVersion`、`UnknownHeroClass`、`PoolMismatch`、`UnknownCardOrdinal`、`ViolatesDeckRules`（对应 3.12）。

### 网络消息信封

```json
{ "type": "SubmitAction", "requestId": 42, "sessionToken": "...", "payload": { } }
```

| 方向 | 消息 |
| --- | --- |
| C→S | `Register`, `Login`, `GetProfile`, `SaveDeck`, `DeleteDeck`, `Enqueue`, `CancelQueue`, `ConfirmMatch`, `SubmitAction`, `RequestSnapshot`, `Heartbeat`, `Reconnect` |
| S→C | `Ack`, `Reject`, `MatchFound`, `EventBatch`, `Snapshot`, `MatchResult`, `OpponentDisconnected`, `QueueStatus`, `AuthRequired`, `ServerError` |

`EventBatch.payload = { fromSequence, events[] }`，事件已按接收方过滤；`Snapshot.payload = Player_View`。

### 持久化模型

| 实体 | 键 | 字段 |
| --- | --- | --- |
| Account | `accountId` (3..16) | `credentialHash`(PBKDF2, 100k, SHA256), `salt`(16B), `createdAtUtc`, `activeTokenId`, `failureTimestamps[]` |
| Collection | `accountId` | `{cardId: copies}`；注册时写入全部 Basic 各 2 份（2.1） |
| DeckRecord | `accountId + deckId` | `name`, `class`, `entries[]`, `isIncomplete`, `updatedAtUtc`；每账号 ≤ 9 |
| MatchLogRecord | `matchId` | `header`, `inputs[]`, `events[]`, `status`, `persistedAtUtc`（保留 7 天） |

Collection 与 Deck 的写入通过「写临时文件 + 原子替换」（或数据库事务）实现，失败时旧内容完整保留（2.9/3.16）。

### 结算数据（Requirement 8.4）

```csharp
public sealed class MatchResultPayload
{
    public MatchResultForReceiver Result { get; }   // Win / Lose / Draw（按接收方视角）
    public EndReason Reason { get; }                // HeroDown / BothHeroesDown / Concede / ReconnectTimeout / ServerError
    public int TurnNumber { get; }
    public int DurationSeconds { get; }
}
```

## Correctness Properties

*属性（Property）是一种在系统的所有合法执行过程中都应当成立的特征或行为——本质上是对「系统应该做什么」的形式化陈述。属性是人类可读的规格说明与机器可验证的正确性保证之间的桥梁。*

以下属性由需求文档的验收标准经可测性分析与去冗余归并后得出。归并原则：多条「拒绝该操作并保持状态不变」类标准合并为一条统一的不变性属性；同一模块内互相蕴含的标准合并为覆盖面更大的单条属性。每条属性对应恰好一个基于属性的测试。

### Property 1: 卡牌数据序列化往返一致性

*对于任意*合法的 Card_Definition 集合，`Card_Serializer` 输出的文本被 `Card_Parser` 解析后，应产出卡牌数量相等、且按卡牌 ID 一一对应的全部字段值均相等的集合。

**Validates: Requirements 1.4, 1.8, 1.9**

### Property 2: 卡牌解析的整份拒绝语义与错误报告完整性

*对于任意*合法卡牌文本与任意一组注入其中的格式错误（缺字段、字段越界、枚举取值非法、Spell/Hero_Power 效果脚本引用为空、效果脚本未注册、卡牌 ID 重复），`Card_Parser` 应拒绝整份文本、不产出部分加载结果、报出的错误集合（行号、卡牌 ID、字段名、错误类别）恰好等于被注入错误的集合（不遗漏、不虚报），并使 `CardPoolStore` 的集合保持为上一次成功加载的结果；若此前不存在成功加载的结果，则输出空集合且加载状态为未加载。

**Validates: Requirements 1.1, 1.2, 1.3, 1.5, 1.6, 1.7, 1.11, 1.12**

### Property 3: 注册写入的初始 Collection

*对于任意*卡牌数据集合，账号注册完成后写入的 Collection 应使其卡牌 ID 集合恰好等于该集合中稀有度为基础的全部 Card_Definition 的 ID 集合，且每个 ID 的持有份数均为 2。

**Validates: Requirements 2.1**

### Property 4: 收藏筛选的合取语义与分页完备性

*对于任意* Collection 与任意一组筛选条件（法力费用档、稀有度、Card_Type、职业归属、名称关键字），筛选结果应恰好等于该 Collection 中持有份数不低于 1 且同时满足全部已选条件的卡牌集合（名称关键字匹配不区分大小写），且全部分页按页序拼接后与该结果集合相等、每页条目数不超过 8。

**Validates: Requirements 2.3, 2.4, 2.8**

### Property 5: 账号数据写入的全有或全无与读回一致性

*对于任意* Collection 或 Deck 列表的写入序列，若 `Account_Service` 返回写入成功，则再次读取（含重新登录下发）得到的内容应与写入后的内容逐字段相等；若返回写入失败，则再次读取得到的内容应与该次写入之前的内容逐字段相等。

**Validates: Requirements 2.6, 2.9, 3.8, 13.9**

### Property 6: 套牌合法性判定、添加拒绝与统计守恒

*对于任意* Deck、卡牌数据集合与 Collection，`Deck_Validator` 的判定结果应满足：`IsLegal` 为真当且仅当「份数之和为 30」∧「同一卡牌 ID 至多出现 1 次且份数 ≤2」∧「传说卡份数为 1」∧「每张卡为中立或同职业」∧「Collection 持有份数不低于该条目份数」同时成立；`IsIncomplete` 为真当且仅当除份数之和外其余约束均成立且份数之和小于 30，此时 `IsPlayable` 为假；`Violations` 的类别集合恰好等于被违反约束的集合；任意会导致约束被违反的添加操作应被拒绝且 Deck_Entry 列表逐条不变；同时按 9 个费用区间统计的张数之和应等于份数之和，剩余可添加张数应等于 30 减去份数之和。

**Validates: Requirements 3.1, 3.2, 3.3, 3.4, 3.5, 3.6, 3.7, 3.9**

### Property 7: 套牌码往返一致性与长度上限

*对于任意*合法 Deck，`Deck_Code_Codec` 的编码结果应是长度不超过 256 的可见 ASCII 字符串，且对该结果解码后产出的 Deck 应与原 Deck 职业归属相同、Deck_Entry 列表中每个卡牌 ID 与其份数全部相等。

**Validates: Requirements 3.10, 3.11**

### Property 8: 套牌码导入失败分类与编辑内容保留

*对于任意*合法套牌码与任意一种定向破坏（超长、混入非可见 ASCII、Base64 破坏、版本号篡改、职业归属不可识别、卡池指纹不匹配、卡牌序号未注册、解码结果违反份数或传说约束），导入应被拒绝、返回的失败原因类别应与所施加的破坏类型对应，且当前编辑中的 Deck 内容逐条不变。

**Validates: Requirements 3.12**

### Property 9: 套牌保存的拒绝语义

*对于任意*账号的任意套牌保存请求序列，若请求的套牌名称为空、仅由空白字符组成或长度超过 24 个字符，或该账号已持久化 9 个 Deck 且请求为新建，或持久化过程返回失败，则该次保存应被拒绝，且该账号已持久化的 Deck 列表逐条不变；在任意时刻该列表长度不超过 9。

**Validates: Requirements 3.13, 3.14, 3.15, 3.16**

### Property 10: 开局初始状态

*对于任意*随机种子与任意两个合法 Deck，`Rules_Engine` 创建的 Match 初始状态应满足：双方 Hero 当前生命值与生命值上限为 30、护甲值为 0、法力水晶上限与可用法力值为 0；双方 Draw_Pile 加 Hand 的 Card_Instance 多重集恰好等于各自 Deck 展开后的 30 张卡；先手方 Hand 为 3 张且 Draw_Pile 为 27 张，后手方 Hand 为 5 张（含 1 张法力水晶补偿卡）且 Draw_Pile 为 26 张；全部 Card_Instance 的实例 ID 互不相同；Board 与 Graveyard 为空。

**Validates: Requirements 4.1, 4.2, 4.4, 4.5**

### Property 11: 替换阶段的守恒与结束条件

*对于任意*开局状态与任意一组合法替换选择，替换结算后该方 Hand 张数应与提交前相同，且该方 Hand 与 Draw_Pile 的 Card_Instance 多重集之并不变；未在 30 秒倒计时内提交的一方其 Hand 内容不变；替换阶段应在「双方均提交生效选择」或「倒计时到达 30 秒」中先发生者处结束，结束后回合归属为先手方且回合计数为 1。

**Validates: Requirements 4.6, 4.7, 4.8, 4.10**

### Property 12: 确定性重放与差异定位

*对于任意*随机种子、任意两个合法 Deck 与任意 MatchInput 序列，两次独立执行应产出逐字段相等的 Game_State 序列与 Game_Event 序列；对由此产生的 Match_Log 进行重放应报告一致；而对该日志中任意单个事件施加任意篡改后，重放应终止并返回等于被篡改位置的首个差异事件序号及该处的日志值与重放值对照。

**Validates: Requirements 4.9, 15.6, 15.7**

### Property 13: 回合循环步骤顺序与法力不结转

*对于任意*进行中的 Game_State，一次回合推进产出的事件序列应满足：法力水晶上限增加事件先于可用法力值重置事件、可用法力值重置事件先于抽牌事件；重置后的可用法力值等于该方法力水晶上限（上限封顶为 10）；回合结束时先结算全部回合结束 Trigger、再将未使用可用法力值清零、随后切换回合归属并使回合计数增加 1；因此新回合方的可用法力值不包含任何来自上一回合的结转。

**Validates: Requirements 5.1, 5.2, 5.3, 5.6, 5.9, 5.12, 5.13**

### Property 14: 抽牌三分支互斥与卡牌多重集守恒

*对于任意*状态下的一次抽牌结算，其结果应恰好落入以下三个互斥分支之一并满足对应断言：Draw_Pile 非空且 Hand 少于 10 张时，该卡从 Draw_Pile 顶部移入 Hand；Draw_Pile 非空且 Hand 已有 10 张时，该卡移入 Graveyard 并产出卡牌被烧毁事件且 Hand 内容不变；Draw_Pile 为空时，疲劳次数增加 1、该方 Hero 受到等于增加后疲劳次数的伤害且 Hand 内容不变。任一分支下该方四个区域的 Card_Instance 多重集之并均保持不变。

**Validates: Requirements 5.4, 5.5, 7.11**

### Property 15: 超时结束回合与手动结束回合等价

*对于任意*处于行动阶段的 Game_State，由行动阶段持续 75 秒触发的自动结束回合所产出的状态，应与当前回合方在同一状态下手动提交结束回合所产出的状态逐字段相等。

**Validates: Requirements 5.10**

### Property 16: 被拒绝的操作使状态逐字段不变

*对于任意* Game_State 与任意被判定为非法的 MatchInput（非当前回合方、不处于行动阶段、回合已结束、对局已结束、法力不足、战场已满、位置索引非法、目标非法、必须攻击嘲讽、攻击方不可攻击、攻击己方单位、英雄技能已使用、替换选择非法或重复提交），`Rules_Engine` 与 `Game_Server` 应返回标识被违反规则的拒绝原因、不产出任何 Game_Event，且拒绝前后的 Game_State（含双方可用法力值、四个区域的内容与顺序、Minion 可攻击标记与已攻击次数、本回合 Hero_Power 已使用次数、胜负结果）逐字段相等。

**Validates: Requirements 4.11, 4.12, 5.7, 5.8, 5.14, 6.2, 6.13, 6.14, 6.15, 7.4, 8.7, 10.3, 10.4**

### Property 17: 随从放置顺序与回合内行动次数标记

*对于任意* Board 状态与任意合法位置索引，打出的 Minion 应被插入到该索引处且其余 Minion 的相对左右顺序不变；该 Minion 进入 Board 时已攻击次数为 0，并在不具有冲锋属性时被标记为本回合不可攻击、具有冲锋属性时被标记为可攻击；一次攻击完成后其已攻击次数增加 1 并在达到 1 时被标记为不可攻击；回合开始时当前回合方全部 Minion 被标记为可攻击、已攻击次数归零、该方本回合 Hero_Power 已使用次数归零，且一次合法的 Hero_Power 使用后该次数为 1。

**Validates: Requirements 6.1, 6.3, 6.4, 6.5, 6.7, 6.12**

### Property 18: 伤害结算（同时交换与护甲吸收）

*对于任意*两个 Minion 之间的一次攻击结算，双方当前生命值的下降量应分别等于对方结算前的当前攻击力且均不小于 0（使用结算前的快照值，互不影响）；*对于任意*护甲值 A、当前生命值 H 与伤害量 N，对 Hero 造成伤害后其护甲值应等于 `max(0, A - N)`、当前生命值应等于 `H - max(0, N - A)`。

**Validates: Requirements 6.6, 6.11**

### Property 19: 攻击合法性判定等价

*对于任意* Game_State、任意攻击方与任意攻击目标，`Rules_Engine` 判定该攻击合法当且仅当：目标属于对方 Player_Side ∧ 攻击方当前攻击力大于 0 ∧ 攻击方被标记为可攻击 ∧ 攻击方本回合已攻击次数为 0 ∧（防守方 Board 上不存在嘲讽 Minion ∨ 目标为嘲讽 Minion 之一）。

**Validates: Requirements 6.8, 6.9**

### Property 20: 效果原语的跳过语义

*对于任意*效果结算过程：当需要指定目标的卡牌被打出而其合法目标集合为空时，该操作被接受、法力费用被扣除、仅结算不需要目标的原语并产出目标效果被跳过事件；当一个原语开始结算时其目标已不在被选定时所处的区域中，该原语对该目标被跳过、该卡牌其余原语继续结算并产出目标已失效事件；当召唤原语开始结算时该方 Board 已有 7 个 Minion，该次召唤被跳过并产出召唤因战场已满被跳过事件。上述任一跳过均不导致结算中断。

**Validates: Requirements 7.5, 7.6, 7.10**

### Property 21: Trigger 结算时机与顺序

*对于任意*效果结算过程，每个被激活的 Trigger 所产出的首个 Game_Event 的序号应大于激活它的那个效果原语的完成事件序号（即 Trigger 不在原语结算中途递归执行）；当多个 Trigger 在同一个 Game_Event 上被激活时，其结算顺序应等于各 Trigger 所属 Card_Instance 按 `(ZoneEntrySeq, ZoneIndex)` 升序排列的顺序；且每个 Trigger 在同一个 Game_Event 上最多激活一次。

**Validates: Requirements 7.2, 7.7, 7.8**

### Property 22: 连锁截断保留已完成的状态变更

*对于任意*会产生深度不小于 20 的 Trigger 连锁的效果结算，`Effect_Resolver` 应在深度达到 20 时停止结算尚未开始的 Trigger、产出标识连锁被截断的 Game_Event，且结算完成后的 Game_State 应包含在截断前已完成结算的全部效果所产生的状态变更（与在同一输入上仅执行前 20 层所得状态逐字段相等）。

**Validates: Requirements 7.9**

### Property 23: 死亡结算不动点

*对于任意*效果结算完成后的状态，`Rules_Engine` 应反复将当前生命值不大于 0 的 Card_Instance 从 Board 移入 Graveyard 并按其进入 Board 的先后顺序结算亡语，直至不存在此类 Card_Instance；因此每个对外产出的 Game_State 中不存在当前生命值不大于 0 的 Card_Instance，且亡语结算产出的事件顺序等于对应 Card_Instance 的入场顺序。

**Validates: Requirements 6.10, 7.12**

### Property 24: Game_State 不变量集合

*对于任意*初始状态与任意 MatchInput 序列，`Rules_Engine` 每个对外产出的 Game_State 都应满足：双方 Board 的 Minion 数量各不超过 7、双方 Hand 的卡牌数量各不超过 10、双方可用法力值不超过各自法力水晶上限、每个 Card_Instance 恰好存在于 Hand、Board、Draw_Pile、Graveyard 四个区域中的一个，且不存在当前生命值不大于 0 的 Card_Instance。

**Validates: Requirements 7.13**

### Property 25: 胜负判定唯一且不可变

*对于任意*初始状态与任意 MatchInput 序列，Match 的胜负结果应至多发生一次从「未判定」到某个终局结果的转移，此后对该 Match 的任何输入都不改变该结果；且该结果满足：恰好一方 Hero 当前生命值降至 0 或以下时该方为败方、另一方为胜方；双方同时降至 0 或以下时为平局；任一方在对局进行中提交投降（不论其是否为当前回合方）时该方为败方、另一方为胜方。

**Validates: Requirements 8.1, 8.2, 8.3, 8.8**

### Property 26: 结算数据与终局状态一致

*对于任意*已结束的 Match，下发给两个 Player_Side 的结算数据应满足：各自的对局结果为该方视角下的胜、负或平局且两份数据互为对偶（一方为胜则另一方为负，一方为平局则另一方亦为平局）；结束原因等于终局状态记录的结束原因；回合计数等于终局状态的回合计数；对局时长等于 Match 时钟自开始到结束的秒数（取整到 1 秒）。

**Validates: Requirements 8.4**

### Property 27: 匹配队列的 FIFO 配对

*对于任意*入队与配对操作序列，每一次成功配对选取的两个队列条目，应是当时全部未被配对条目中按 `(加入时刻, 条目创建顺序)` 升序排列的前两个条目。

**Validates: Requirements 9.1, 9.3**

### Property 28: 匹配队列状态机不变量

*对于任意*入队、取消、转 AI 对战、配对与时钟推进的操作序列，`Matchmaking_Service` 应始终满足：同一账号在任意时刻最多存在于一个队列条目中；使用不合法或未完成状态 Deck 的入队请求被拒绝且不创建条目；已存在条目的账号再次入队被拒绝且原条目及其加入时刻保持不变；取消或转 AI 对战后该账号不再参与后续配对；等待达到 60 秒仍未配对时条目及其加入时刻仍被保留。

**Validates: Requirements 9.5, 9.6, 9.8, 9.9, 9.10**

### Property 29: 配对失败重新入队保留原加入时刻

*对于任意*因一方确认超时或权威实例创建失败而取消的配对，被重新加入队列的条目其加入时刻应与首次入队时相同，且其在后续配对中的优先级与「从未离开队列」的情形完全一致。

**Validates: Requirements 9.7, 9.11**

### Property 30: 权威串行处理等价性

*对于任意*两个 Player_Side 的操作提交集合与任意到达顺序，`Game_Server` 更新后的权威 Game_State 应与按该到达顺序逐个交由权威 Rules_Engine 应用（且每次更新完成后才处理下一个操作）所得的状态逐字段相等，且不受任何客户端提交的状态字段值或规则判定结果影响。

**Validates: Requirements 10.1, 10.2**

### Property 31: 事件序号连续单调且日志完整未过滤

*对于任意* Match 的任意操作序列，产出的 Game_Event 序号序列应恰好等于 `1, 2, …, N`（自 1 起、单调递增、连续、顺序与权威 Rules_Engine 产出顺序一致）；写入 Match_Log 的内容应包含该 Match 的标识、开始时间、随机种子、双方标识、双方 Deck 完整卡牌列表与先后手归属、全部被判定为合法的操作（含自 1 起单调递增的操作序号）与全部 Game_Event（含事件序号与触发它的操作序号），且不隐去任一 Player_Side 的隐藏信息。

**Validates: Requirements 10.5, 15.1, 15.2, 15.3**

### Property 32: 隐藏信息过滤

*对于任意*权威 Game_State 与任意 Player_Side，过滤后下发给该方的事件与视图中，对方 Hand 与双方 Draw_Pile 内 Card_Instance 的卡牌身份信息（卡牌 ID、名称、法力费用与属性值）均为空，而对方 Hand 的卡牌张数与双方 Draw_Pile 的剩余张数应与权威状态相等。

**Validates: Requirements 10.6**

### Property 33: 客户端归约收敛于权威投影

*对于任意*权威 Game_State 与任意操作序列，将按某个 Player_Side 过滤后的 Game_Event 序列按序号升序依次应用于该方的 `Player_View`，所得结果应与 `State_Projector.Project(权威 Game_State, 该 Player_Side)` 逐字段相等。

**Validates: Requirements 10.7**

### Property 34: 快照恢复与同步失败判定

*对于任意*被注入序号缺口或状态不一致的事件下发序列，`Game_Client` 应暂停播放并请求完整快照，且在以快照覆盖本地副本后其 `Player_View` 与权威投影逐字段相等；若连续 3 次快照请求均超时未响应，则客户端进入停止播放并展示同步失败提示的状态。

**Validates: Requirements 10.8, 10.13**

### Property 35: 操作幂等性

*对于任意*操作与任意重复提交次数，具有相同提交方与相同操作序号的多次提交应使权威 Game_State 仅被更新一次，且每次返回的结果与首次处理该操作的结果逐字段相等。

**Validates: Requirements 10.12**

### Property 36: 断线计时重启与无效重连的不变性

*对于任意*心跳与时钟推进序列，`Connection_Supervisor` 每次将某个 Player_Side 标记为断线时都应为其设置一个自该时刻起 90 秒的新重连截止时刻（同一方在同一 Match 内多次断线时每次都重新计时）；而携带失效或与该 Match 任一 Player_Side 不匹配的 Session_Token 的重连请求应被拒绝，且该方的重连截止时刻与权威 Game_State 逐字段不变。

**Validates: Requirements 11.1, 11.6**

### Property 37: 连接监督器状态机

*对于任意*断线、重连、时钟推进与操作提交序列，`Connection_Supervisor` 应满足：处于断线状态且计时未结束的一方成为当前回合方后被自动执行结束回合、且其原连接提交的操作被拒绝；携带有效 Session_Token 的重连使其断线标记被清除、计时停止，并下发遵循隐藏信息规则的完整快照；一方计时结束仍未重连时该方判负、另一方判胜；双方计时均结束时该 Match 结束且无胜方；Match 结束后在收齐双方接收确认或经过 30 秒时释放会话资源。

**Validates: Requirements 8.5, 11.2, 11.4, 11.5, 11.11**

### Property 38: AI 决策的可见信息闭包

*对于任意* Game_State 与任意对隐藏信息的扰动（重排双方 Draw_Pile 顺序、替换人类玩家 Hand 中卡牌的身份，但保持双方 Draw_Pile 剩余张数与对方 Hand 张数不变），`AI_Opponent` 在任一难度下产出的 Player_Action 应保持不变。

**Validates: Requirements 12.3**

### Property 39: 合法操作枚举与引擎判定等价

*对于任意* Game_State 与任意 Player_Side，`Legal_Action_Enumerator` 枚举出的操作集合应恰好等于将该方全部候选操作逐个交由 `Rules_Engine` 判定后被接受的集合；界面高亮的合法目标与合法放置位置集合应与该结果完全相等（非合法项均不被高亮），且法力费用高于本方可用法力值的 Card_Instance 被置为不可打出状态并拒绝就其提交打出操作。

**Validates: Requirements 12.2, 14.5, 14.6**

### Property 40: AI 难度决策语义

*对于任意* `Player_View` 与其合法操作集合：Easy 难度选出的操作必属于该集合；Normal 难度选出的操作其评分等于集合内评分的最大值，且在存在多个最高评分操作时为其中下标最小者，因而对相同输入两次调用结果相同；Hard 难度的单回合决策计算时长不超过 3 秒，且在预算耗尽时返回已搜索完成部分中评分最高操作序列的首个操作。

**Validates: Requirements 12.6, 12.7, 12.8, 12.12**

### Property 41: AI 非法重选上限与结束回合兜底

*对于任意*会拒绝部分操作的 Game_State，`AI_Opponent` 在同一回合内因操作被判定为非法而重新选择的次数不超过 10 次、每次被拒绝后 Game_State 逐字段不变；且当其合法操作集合中除结束回合外不存在其他可选操作，或其行动阶段开始后 8 秒内未提交任何被接受的操作时，最终提交的操作为结束回合且不产生其他状态变更。

**Validates: Requirements 12.9, 12.10, 12.13**

### Property 42: 注册与凭据校验

*对于任意*账号标识与凭据，注册被接受当且仅当账号标识长度在 3 至 16 个字符之间 ∧ 凭据长度在 8 至 64 个字符之间 ∧ 该账号标识未被占用；被拒绝时不创建账号记录且不修改任何已存在账号的数据，并返回指明未通过的约束项；被接受后以加盐哈希形式存储的凭据应能通过原凭据的校验、且不通过任何其他凭据的校验。

**Validates: Requirements 13.1, 13.2, 13.3**

### Property 43: 会话凭据的唯一性与校验

*对于任意*登录与请求序列，`Account_Service` 应满足：每次签发新 Session_Token 时立即使该账号此前签发且尚未过期的全部凭据失效，因而每个账号在任一时刻最多存在 1 个有效凭据；凭据自签发时刻起 24 小时后失效；携带已过期、已被后续登录顶替或校验不通过的凭据的请求被拒绝，且不产生该请求所述的任何状态变更。

**Validates: Requirements 13.4, 13.8, 13.10, 13.11**

### Property 44: 登录节流状态机与统一失败响应

*对于任意*由（时刻, 账号标识, 凭据正确性）三元组构成的登录请求序列，`Account_Service` 应满足：同一账号标识在 5 分钟内累计出现 10 次失败后，自首次触发起的 5 分钟内其全部登录请求被拒绝且即使凭据正确也不签发凭据、响应中包含剩余锁定秒数；锁定时长结束后连续失败计数被重置为 0 并重新受理请求；一次成功登录将该计数重置为 0；且「账号标识不存在」与「凭据不匹配」两种情形返回的失败响应逐字段相等。

**Validates: Requirements 13.5, 13.6, 13.7**

## Error Handling

错误处理按「层」划分职责，原则是：**引擎层只返回拒绝原因，不抛异常；宿主层负责异常隔离与持久化；客户端层负责用户可见提示与状态回退**。

### 分层策略

| 层 | 错误表达方式 | 处理原则 |
| --- | --- | --- |
| `MyCard.Core` 规则判定 | `ApplyResult.Reject(RejectReason)` | 非法操作是正常控制流，不使用异常；在克隆体上试算，拒绝时权威状态从未被触碰（Property 16） |
| `MyCard.Core` 解析/编解码 | `ParseOutcome` / `DeckCodeResult` / `DeckValidationResult` | 全量校验后一次性返回全部错误；失败时不产出部分结果（Property 2、Property 8） |
| `MyCard.Core` 内部约束 | `InvariantViolationException` | 仅用于「本不该发生」的情形（不变量检查失败）；由宿主捕获并终止该 Match |
| `MyCard.ServerLogic` | 结果对象 + 结构化日志 | 账号、队列、日志存储的失败以显式结果返回；I/O 失败带重试策略 |
| `MyCard.Server` | 每 Match 一个隔离边界 | `MatchActor` 内的未预期异常只终止该 Match，不影响同进程其他 Match |
| `MyCard.Client` | 提示文本 + 状态回退 | 任何失败都必须使界面回到可操作状态，不留下永久等待态 |

### 关键错误路径

**卡牌数据加载失败**（1.5/1.11）：`CardPoolStore.Reload` 失败时保留上一次成功加载的集合；若从未成功加载，进入「未加载」状态，客户端在启动流程中展示数据损坏提示并阻止进入对局流程（避免用空卡池开局）。错误信息按行号升序聚合展示。

**账号/套牌持久化失败**（2.7/2.9/3.16）：写入采用「写临时文件 + 原子替换」；替换失败则旧文件完整保留，返回写入失败结果。客户端保留当前编辑内容并展示重试入口。收藏读取失败时不展示任何卡牌条目，只展示失败提示与重试入口。

**规则引擎未预期异常**（15.8）：`MatchActor` 用 try/catch 包住 `Apply`。捕获后：① 将异常信息、当前 Game_State 快照与最后一个已记录事件序号写入 Match_Log；② 将日志标记为 `AbortedByException` 并走持久化流程；③ 结束该 Match（结束原因 `ServerError`）；④ 在 3 秒内向双方下发对局因服务端错误终止的响应。actor 之间不共享可变状态，因此该异常不影响其他 Match。

**日志持久化失败**（15.5）：`MatchLogStore` 以不超过 5 秒的间隔最多重试 3 次；三次失败后写一条包含 Match 标识与失败原因的错误记录。持久化在结算数据下发之外的独立路径上执行，因此不阻塞结算下发。

**对局创建失败**（9.11）：配对后 5 秒内未能创建权威实例，则取消配对、向双方返回创建失败提示，并按各自原加入时刻重新入队（Property 29）。

**同步分歧**（10.8/10.13）：客户端 `SyncGuard` 在检测到序号缺口或应用事件后本地状态与事件描述不一致时暂停播放并请求快照。连续 3 次快照请求超时后进入终止态：停止播放、展示同步失败提示。快照是唯一的恢复手段，客户端不尝试本地修补。

**操作未确认**（10.11）：`InteractionGate` 为每次提交启动 5 秒计时；超时则解除等待态、展示未确认提示并允许重新提交。重新提交沿用同一操作序号，由服务端幂等去重保证不会重复生效（Property 35）。

**断线与重连**（11.x）：服务端侧断线不改变权威状态，只影响操作权限与自动结束回合；客户端侧断线后立即发起首次重连，其后两次间隔不超过 5 秒，90 秒内全部失败则丢弃本地副本并展示对局已结束提示。

**凭据失效**（13.11）：任何携带失效凭据的请求都在执行任何状态变更之前被拒绝，返回需要重新登录的响应；客户端收到该响应后清空本地凭据、回到登录界面并保留账号标识输入。

**AI 决策异常**：`AiOpponent` 内的选择器异常或预算耗尽都收敛到同一兜底路径——提交结束回合（Property 41），保证本地对局不会卡死在 AI 回合。

## Testing Strategy

采用**双轨测试**：基于属性的测试验证跨全部输入成立的普遍性质，示例测试验证具体场景、边界条件与错误分支。两者互补——属性测试覆盖输入空间，示例测试锚定具体行为与界面契约。

### 测试工程与框架

| 工程 | 框架 | 覆盖范围 |
| --- | --- | --- |
| `Tests/MyCard.Core.Tests` | xUnit + **CsCheck** | 卡牌解析/序列化、套牌校验与套牌码、规则引擎、效果结算、事件投影与过滤、重放 |
| `Tests/MyCard.ServerLogic.Tests` | xUnit + **CsCheck** | 账号与登录节流、会话凭据、匹配队列、连接监督器、日志存储、幂等去重 |
| `Assets/Tests/EditMode`（`MyCard.Client.Tests`） | **Unity Test Framework**（EditMode） | UI_Shell 流程、界面元素契约、筛选与分页视图模型、等待态与同步守卫、AI 本地会话装配 |

`MyCard.AI` 的属性测试挂在 `MyCard.Core.Tests` 下（该工程已引用 AI 程序集），避免为 AI 单独建一个测试工程。

### 基于属性的测试要求

- 使用 **CsCheck**，不自行实现属性测试框架。
- **每条 Correctness Property 对应恰好一个基于属性的测试**（共 44 个），不拆分、不重复实现。
- 每个属性测试**至少运行 100 次迭代**（CsCheck 通过 `iter:` 参数配置，默认基线设为 100，规则引擎类属性设为 1000）。
- 每个属性测试必须以注释标注其来源，格式为：

```csharp
// Feature: unity-tcg-card-game, Property 16: 被拒绝的操作使状态逐字段不变
[Fact]
public void Rejected_Action_Leaves_State_Field_Identical() =>
    Gen.Select(GameStateGen.Reachable, ActionGen.PossiblyIllegal)
       .Sample((state, action) =>
       {
           var before = state.Clone();
           var result = new RulesEngine(state).Apply(action);
           return result.Accepted || (state.StructuralEquals(before) && result.Events.Count == 0);
       }, iter: 1000);
```

### 生成器设计（`Tests/MyCard.Core.Tests/Generators`）

生成器质量决定属性测试的价值，因此把边界条件直接编进生成器，而不是另写一堆边界用例：

| 生成器 | 要点 |
| --- | --- |
| `CardDefinitionGen` | 覆盖各 Card_Type 与稀有度；字符串长度取值偏向边界（1、40、300 等）；含非 ASCII 与需转义字符 |
| `CardTextGen` | 在合法 JSONL 上施加「破坏算子」（删字段、改类型、越界、改枚举、复制行、注入空行与 `#` 注释行），并记录注入位置以便断言错误行号 |
| `DeckGen` | 分别生成合法、未完成（份数和 <30）与各类违规套牌；传说卡份数边界 1/2 |
| `DeckCodeCorruptionGen` | 对合法套牌码施加定向破坏，与失败类别一一对应 |
| `GameStateGen.Reachable` | **只生成可达状态**：从 `CreateMatch` 出发施加一串被接受的 MatchInput，避免用凭空构造的非法状态产生假失败 |
| `ActionGen` | 合法与非法操作混合，非法方向覆盖 `RejectReason` 的每个取值 |
| `EffectScriptGen` | 可构造深连锁（用于 Property 22）、自杀式亡语链（Property 23）与目标中途离场（Property 20） |
| `TimelineGen` | (时刻, 事件) 序列，用于登录节流、匹配队列与连接监督器的状态机属性；时钟全部注入，不读真实时间 |

### 示例测试（不适合属性化的验收标准）

- **统计性质**：先手 50%（4.3）以固定的 10000 个种子统计分布；Easy 自对局 100 局在 100 回合内结束（12.11）以固定种子批量运行。
- **构建期冒烟检查**：卡池规模 ≥120、中立 ≥40、各职业 ≥20（1.10）——对真实 `cards.jsonl` 的单次断言，随构建执行。
- **界面契约与时间预算**（2.2、2.5、2.7、5.11、8.6、8.9、9.2、11.3、11.7~11.10、12.1、12.4、12.5、12.14、14.1~14.4、14.7~14.13）：Unity EditMode 用例断言界面元素齐备、可点击区域不小于 44x44、无障碍名称非空、两种分辨率下无遮挡重叠、以及各阶段的展示时限。
- **异常路径**：注入抛异常的效果脚本，断言 Match_Log 被标记为异常终止且其他 Match 不受影响（15.8）。

### 集成与性能测试

- **服务端处理时延**（10.10）：以 100 个并发进行中 Match 的负载脚本采样服务端处理时长，断言 p95 ≤ 200ms、单次 ≤ 1000ms（不含网络传输）。属性测试用替身隔离 I/O，因此时延只在此处验证。
- **传输层加密**（13.12/13.13）：集成测试断言非 TLS 连接被拒绝，且请求体中的账号标识与凭据未被处理。
- **日志持久化**（15.4/15.5）：注入 I/O 失败的集成测试，断言重试次数不超过 3、间隔不超过 5 秒、失败不阻塞结算下发；保留期到期后删除。
- **会话资源释放**（8.5）：集成测试覆盖「收齐确认」与「30 秒超时」两条路径。

### 重放回归夹具

`ReplayRunner` 兼作回归工具：每当属性测试发现反例，CsCheck 收缩后的最小 MatchInput 序列会被序列化为一份 Match_Log 落入 `Tests/MyCard.Core.Tests/Fixtures/Replays/`，并加入一个遍历该目录、逐份重放并断言 `ReplayReport.Matches` 的示例测试。这样每个历史缺陷都变成一条永久的确定性回归用例，也顺带持续验证 Property 12。

