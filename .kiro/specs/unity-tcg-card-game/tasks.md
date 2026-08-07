# Implementation Plan: unity-tcg-card-game

## Overview

按设计文档的程序集边界自内向外实现：先建立 `MyCard.Core`（纯 C#、无 Unity API）中的卡牌数据、套牌、对局状态、规则引擎与效果结算，再叠加事件投影与日志重放，然后是 AI、协议、服务端逻辑与宿主，最后是 Unity 客户端界面与本地 AI 会话装配。每个模块的实现子任务后紧跟其对应的属性测试子任务，使规则缺陷在最靠近实现的位置暴露。

实现语言：C#（`MyCard.Core` / `MyCard.Protocol` / `MyCard.AI` 以 `netstandard2.1` 语法为下限；服务端与测试工程为 `net8.0`；客户端为 Unity 2022.3 LTS）。属性测试统一使用 CsCheck（xUnit 宿主），客户端契约测试使用 Unity Test Framework（EditMode）。

## Tasks

- [x] 1. 建立程序集边界与确定性基础设施
  - [x] 1.1 创建 Unity 侧程序集与目录骨架
    - 按设计的目录结构创建 `Assets/Scripts/Core`、`Protocol`、`AI`、`Client` 及其子目录
    - 创建 4 个 asmdef：`MyCard.Core`、`MyCard.Protocol`、`MyCard.AI` 设置 `noEngineReferences: true`，`MyCard.Client` 引用前三者
    - 在 `Packages/manifest.json` 中加入 `com.unity.nuget.newtonsoft-json`
    - 创建 `Assets/Tests/EditMode` 与 `MyCard.Client.Tests.asmdef`
    - _Requirements: 10.1_

  - [x] 1.2 创建服务端与测试工程
    - 创建 `MyCard.Server.sln`、`Server/MyCard.ServerLogic`、`Server/MyCard.Server`、`Tests/MyCard.Core.Tests`、`Tests/MyCard.ServerLogic.Tests`
    - 各 csproj 以 `<Compile Include="../../Assets/Scripts/.../**/*.cs">` glob 引用共享源码，目标框架 `net8.0`
    - 测试工程引入 xUnit 与 CsCheck 包引用
    - _Requirements: 10.1_

  - [x] 1.3 实现确定性随机源
    - 在 `Core/Rng` 实现 PCG32 `MatchRandom`（含状态克隆）与 Fisher–Yates 洗牌
    - 禁止 `System.Random`/`UnityEngine.Random`/`DateTime.Now`/`Guid.NewGuid`，随机取值只来自 `MatchRandom`
    - _Requirements: 4.9_

- [ ] 2. 实现卡牌定义、解析与序列化
  - [x] 2.1 定义卡牌数据模型
    - 在 `Core/Cards` 实现 `CardType`、`Rarity`、`HeroClass` 枚举与 `CardDefinition`（含字段长度与数值范围约束常量）、`TargetRule`
    - 实现 `CardPool`（按 `CardId` 排序视图）、`CardIndexRegistry`（序号派生）与 `PoolFingerprint`（有序 ID 拼接的 FNV-1a 32 位摘要）
    - _Requirements: 1.1, 1.2, 1.3_

  - [x] 2.2 实现 Card_Parser
    - 解析 JSON Lines：忽略空行与 `#` 注释行但保留行号；未知字段视为 `UnknownField` 错误
    - 全量校验后一次性返回全部 `ParseError`（行号、卡牌 ID、字段名、错误类别），失败时不产出部分结果
    - 校验缺字段、数值越界、枚举非法、重复卡牌 ID（列出各次出现行号）、Spell/Hero_Power 效果脚本引用非空、效果脚本已注册
    - _Requirements: 1.4, 1.5, 1.6, 1.7, 1.12_

  - [x] 2.3 实现 Card_Serializer 规范化输出
    - 按 `cardId` 升序、固定键顺序输出；仅输出适用字段；数字无前导零、字符串最小转义
    - _Requirements: 1.8_

  - [ ] 2.4 实现 CardPoolStore 加载状态机
    - `Reload` 成功时替换集合；失败时保持上一次成功加载结果；从未成功加载时输出空集合且状态为未加载
    - _Requirements: 1.5, 1.11_

  - [ ] 2.5* 为卡牌数据往返一致性编写属性测试
    - **Property 1: 卡牌数据序列化往返一致性**
    - **Validates: Requirements 1.4, 1.8, 1.9**
    - 实现 `CardDefinitionGen`（覆盖各类型/稀有度、字符串长度边界、非 ASCII 与转义字符）

  - [ ] 2.6* 为解析拒绝语义编写属性测试
    - **Property 2: 卡牌解析的整份拒绝语义与错误报告完整性**
    - **Validates: Requirements 1.1, 1.2, 1.3, 1.5, 1.6, 1.7, 1.11, 1.12**
    - 实现 `CardTextGen` 破坏算子并记录注入位置，断言错误集合恰好相等

  - [ ] 2.7 实现效果脚本注册表
    - 在 `Core/Effects` 实现 `IEffectScriptRegistry` 与启动期注册流程，供 Card_Parser 校验引用
    - _Requirements: 1.7_

  - [ ] 2.8 编写卡池数据文件与构建期规模校验
    - 编写 `Assets/StreamingAssets/CardData/cards.jsonl`：≥120 张，中立 ≥40 张，4 个职业各 ≥20 张
    - 添加构建期校验脚本对真实卡池执行规模断言
    - _Requirements: 1.10_

  - [ ] 2.9* 编写卡池规模示例测试
    - 对真实 `cards.jsonl` 断言解析无错误、总数与各职业分布满足下限
    - _Requirements: 1.10_

- [ ] 3. 实现套牌模型、校验与套牌码
  - [ ] 3.1 实现 Deck 与 Deck_Validator
    - 在 `Core/Decks` 实现 `Deck`、`DeckEntry`、`Collection`
    - 实现 `IDeckValidator`：`IsLegal`/`IsIncomplete`/`IsPlayable` 与 `Violations` 类别集合
    - 实现费用曲线（9 区间）与剩余可添加张数统计
    - _Requirements: 3.1, 3.2, 3.3, 3.4, 3.5, 3.7, 3.9_

  - [ ] 3.2 实现 Deck_Code_Codec
    - 编码：版本 + 职业 varint + 卡池指纹 4 字节 + 条目数 + (序号差值, 份数) varint 对 → Base64Url（无填充）
    - 解码：返回 `TooLong`/`NonAsciiChar`/`BadBase64`/`BadVersion`/`UnknownHeroClass`/`PoolMismatch`/`UnknownCardOrdinal`/`ViolatesDeckRules` 失败类别
    - _Requirements: 3.10, 3.12_

  - [ ] 3.3* 为套牌合法性判定编写属性测试
    - **Property 6: 套牌合法性判定、添加拒绝与统计守恒**
    - **Validates: Requirements 3.1, 3.2, 3.3, 3.4, 3.5, 3.6, 3.7, 3.9**
    - 实现 `DeckGen`（合法/未完成/各类违规、传说份数边界）

  - [ ] 3.4* 为套牌码往返编写属性测试
    - **Property 7: 套牌码往返一致性与长度上限**
    - **Validates: Requirements 3.10, 3.11**

  - [ ] 3.5* 为套牌码导入失败分类编写属性测试
    - **Property 8: 套牌码导入失败分类与编辑内容保留**
    - **Validates: Requirements 3.12**
    - 实现 `DeckCodeCorruptionGen`，破坏类型与失败类别一一对应

- [ ] 4. 检查点 - 确认卡牌与套牌层测试通过
  - Ensure all tests pass, ask the user if questions arise.

- [ ] 5. 实现对局状态与开局流程
  - [ ] 5.1 实现 Game_State 数据结构
    - 在 `Core/Match` 实现 `CardInstance`、`HeroState`、`PlayerState`（含 `AvailableMana`/`BonusMana` 分离）、`GameState`
    - 实现 `Clone()`、`StructuralEquals()` 与 `StateInvariants.Check()`
    - _Requirements: 7.13_

  - [ ] 5.2 实现 CreateMatch 开局初始化
    - 创建双方 Hero（30/30/护甲 0、职业对应 Hero_Power）、法力上限与可用法力置 0
    - 展开 Deck 为 30 张带唯一实例 ID 的 Card_Instance，以 `MatchRandom` 洗牌生成 Draw_Pile
    - 50% 概率选先手方；先手抽 3 张、后手抽 4 张；向后手加入法力水晶补偿卡（不取自 Draw_Pile）
    - _Requirements: 4.1, 4.2, 4.3, 4.4, 4.5_

  - [ ] 5.3 实现替换阶段
    - 开启 30 秒倒计时（`PhaseDeadlineMs`）；校验替换提交合法性（属于本方 Hand、非补偿卡、无重复、未重复提交）
    - 合法提交：放回 Draw_Pile → 重洗 → 补抽等量卡；超时视为替换 0 张
    - 阶段结束条件（双方提交或倒计时到达）后设回合归属为先手方、回合计数为 1；阶段内拒绝除替换与投降外的操作
    - _Requirements: 4.6, 4.7, 4.8, 4.10, 4.11, 4.12_

  - [ ] 5.4* 为开局初始状态编写属性测试
    - **Property 10: 开局初始状态**
    - **Validates: Requirements 4.1, 4.2, 4.4, 4.5**

  - [ ] 5.5* 为替换阶段编写属性测试
    - **Property 11: 替换阶段的守恒与结束条件**
    - **Validates: Requirements 4.6, 4.7, 4.8, 4.10**

- [ ] 6. 实现规则引擎主循环与战斗规则
  - [ ] 6.1 实现引擎输入契约与 Apply 骨架
    - 在 `Core/Rules` 实现 `ActionKind`、`PlayerAction`、`TimerExpiry`、`MatchInput`、`ApplyResult`、`RejectReason`
    - 实现 `Apply`：在 `Clone()` 上试算 → 校验 → 变更 → 效果结算 → 死亡收敛 → 胜负判定 → 不变量断言 → 换入
    - _Requirements: 10.3_

  - [ ] 6.2 实现操作校验器
    - 校验提交方为当前回合方、阶段为行动阶段、时间戳未超 `PhaseDeadlineMs`、对局未结束
    - 校验法力充足、战场未满、位置索引范围、目标合法性、嘲讽优先、攻击方可攻击、非攻击己方、英雄技能未使用
    - _Requirements: 5.7, 5.8, 5.14, 6.2, 6.8, 6.9, 6.13, 6.14, 6.15, 7.3, 7.4_

  - [ ] 6.3 实现回合循环
    - 回合开始三步顺序：法力上限 +1（封顶 10）→ 可用法力重置为上限 → 抽 1 张
    - 回合开始重置：全部 Minion 可攻击、已攻击次数归零、Hero_Power 使用次数归零
    - 结束回合：先结算回合结束 Trigger → 清零未使用法力与 `BonusMana` → 切换归属 → 回合计数 +1
    - 处理 75 秒 `TimerExpiry`，走与手动结束回合相同的流程
    - _Requirements: 5.1, 5.2, 5.3, 5.6, 5.9, 5.10, 5.12, 5.13, 6.5_

  - [ ] 6.4 实现抽牌、疲劳与烧牌
    - Draw_Pile 非空且 Hand < 10：顶部卡移入 Hand
    - Draw_Pile 非空且 Hand = 10：移入 Graveyard 并产出卡牌被烧毁事件
    - Draw_Pile 为空：疲劳次数 +1，对本方 Hero 造成等量伤害
    - _Requirements: 5.4, 5.5_

  - [ ] 6.5 实现随从放置与攻击结算
    - 按位置索引插入 Minion 并保持其余相对顺序；进入 Board 时已攻击次数 0，冲锋标记可攻击、否则不可攻击
    - 攻击结算使用双方结算前攻击力快照同时交换伤害（伤害不小于 0）；完成后已攻击次数 +1 并标记不可攻击
    - Hero 受伤：护甲扣减 `min(N, A)`，溢出部分扣当前生命值
    - Hero_Power 使用后本回合次数置 1
    - _Requirements: 6.1, 6.3, 6.4, 6.6, 6.7, 6.11, 6.12_

  - [ ] 6.6 实现 Legal_Action_Enumerator
    - 以规范化排序枚举本方合法操作，支持 `GameState` 与 `PlayerView` 两种输入且结果等价
    - 作为 UI 高亮、AI 决策与测试判定的唯一来源
    - _Requirements: 12.2, 14.5_

  - [ ] 6.7* 为回合循环编写属性测试
    - **Property 13: 回合循环步骤顺序与法力不结转**
    - **Validates: Requirements 5.1, 5.2, 5.3, 5.6, 5.9, 5.12, 5.13**
    - 实现 `GameStateGen.Reachable`（只从 `CreateMatch` 出发施加被接受的输入）与 `ActionGen`

  - [ ] 6.8* 为抽牌分支编写属性测试
    - **Property 14: 抽牌三分支互斥与卡牌多重集守恒**
    - **Validates: Requirements 5.4, 5.5, 7.11**

  - [ ] 6.9* 为超时结束回合等价性编写属性测试
    - **Property 15: 超时结束回合与手动结束回合等价**
    - **Validates: Requirements 5.10**

  - [ ] 6.10* 为拒绝不变性编写属性测试
    - **Property 16: 被拒绝的操作使状态逐字段不变**
    - **Validates: Requirements 4.11, 4.12, 5.7, 5.8, 5.14, 6.2, 6.13, 6.14, 6.15, 7.4, 8.7, 10.3, 10.4**
    - 非法方向需覆盖 `RejectReason` 的每个取值，迭代次数设为 1000

  - [ ] 6.11* 为放置顺序与行动标记编写属性测试
    - **Property 17: 随从放置顺序与回合内行动次数标记**
    - **Validates: Requirements 6.1, 6.3, 6.4, 6.5, 6.7, 6.12**

  - [ ] 6.12* 为伤害结算编写属性测试
    - **Property 18: 伤害结算（同时交换与护甲吸收）**
    - **Validates: Requirements 6.6, 6.11**

  - [ ] 6.13* 为攻击合法性判定编写属性测试
    - **Property 19: 攻击合法性判定等价**
    - **Validates: Requirements 6.8, 6.9**

- [ ] 7. 实现效果结算与胜负判定
  - [ ] 7.1 实现效果原语与 Trigger 模型
    - 在 `Core/Effects` 实现 8 类 `EffectKind`（含取值范围约束）与 5 类 `TriggerKind`
    - 实现 `IEffectScript`、`EffectPrimitive`、`TriggerDefinition` 与数据驱动的脚本加载
    - _Requirements: 7.1, 7.2_

  - [ ] 7.2 实现 Target_Selector
    - 依据 `TargetRule` 计算合法目标集合与单目标校验
    - _Requirements: 7.3, 7.4_

  - [ ] 7.3 实现 Effect_Resolver 队列与截断
    - 原语队列 + Trigger 队列：Trigger 不在原语结算中途递归，按 `(ZoneEntrySeq, ZoneIndex)` 升序结算，同一事件最多激活一次
    - 跳过语义：合法目标集合为空则仅结算无目标原语、目标已离开原区域则跳过、Board 满则跳过召唤、Hand 满则烧牌
    - 连锁深度达 20 时停止未开始的 Trigger、保留已完成变更并产出截断事件
    - _Requirements: 7.5, 7.6, 7.7, 7.8, 7.9, 7.10, 7.11_

  - [ ] 7.4 实现死亡结算不动点
    - 反复将生命值 ≤0 的 Card_Instance 移入 Graveyard 并按入场顺序结算亡语，直至收敛
    - _Requirements: 6.10, 7.12_

  - [ ] 7.5 实现胜负判定
    - 一方生命值 ≤0 判负、双方同时 ≤0 判平局、投降即判负（不论是否当前回合方）
    - 判定至多产出一次且此后不再变更；对已结束 Match 的操作返回对局已结束
    - _Requirements: 8.1, 8.2, 8.3, 8.7, 8.8_

  - [ ] 7.6* 为跳过语义编写属性测试
    - **Property 20: 效果原语的跳过语义**
    - **Validates: Requirements 7.5, 7.6, 7.10**
    - 实现 `EffectScriptGen`（目标中途离场构造）

  - [ ] 7.7* 为 Trigger 时机与顺序编写属性测试
    - **Property 21: Trigger 结算时机与顺序**
    - **Validates: Requirements 7.2, 7.7, 7.8**

  - [ ] 7.8* 为连锁截断编写属性测试
    - **Property 22: 连锁截断保留已完成的状态变更**
    - **Validates: Requirements 7.9**

  - [ ] 7.9* 为死亡结算不动点编写属性测试
    - **Property 23: 死亡结算不动点**
    - **Validates: Requirements 6.10, 7.12**

  - [ ] 7.10* 为胜负判定编写属性测试
    - **Property 25: 胜负判定唯一且不可变**
    - **Validates: Requirements 8.1, 8.2, 8.3, 8.8**

  - [ ] 7.11* 为状态不变量编写属性测试
    - **Property 24: Game_State 不变量集合**
    - **Validates: Requirements 7.13**

- [ ] 8. 检查点 - 确认规则引擎与效果结算测试通过
  - Ensure all tests pass, ask the user if questions arise.

- [ ] 9. 实现事件、投影与对局日志重放
  - [ ] 9.1 实现 Game_Event 模型与序号分配
    - 在 `Core/Events` 实现 `GameEventKind`、`GameEvent`（`Sequence` 自 1 起连续递增、`CausedByActionSeq`）与各事件 payload
    - _Requirements: 10.5_

  - [ ] 9.2 实现状态投影与事件过滤
    - `PlayerView`、`StateProjector.Project`、`EventFilter.Filter`：隐去对方 Hand 与双方 Draw_Pile 的卡牌身份，保留张数
    - _Requirements: 10.6_

  - [ ] 9.3 实现 Client_State_Reducer
    - 按事件逐条归约 `PlayerView`，使归约结果收敛于权威投影
    - _Requirements: 10.7_

  - [ ] 9.4 实现 Match_Log 与 Replay_Runner
    - 在 `Core/Log` 实现 `MatchLog`（Header + 已接受输入 + 未过滤事件 + 状态）与 `ReplayRunner`/`ReplayReport`
    - 重放依据种子、双方 Deck、先后手与输入顺序重执行；差异时终止并返回首个差异事件序号与值对照
    - _Requirements: 15.1, 15.2, 15.3, 15.6, 15.7_

  - [ ] 9.5* 为确定性重放编写属性测试
    - **Property 12: 确定性重放与差异定位**
    - **Validates: Requirements 4.9, 15.6, 15.7**
    - 同时搭建 `Fixtures/Replays/` 目录与遍历重放的回归夹具测试

  - [ ] 9.6* 为隐藏信息过滤编写属性测试
    - **Property 32: 隐藏信息过滤**
    - **Validates: Requirements 10.6**

  - [ ] 9.7* 为客户端归约收敛编写属性测试
    - **Property 33: 客户端归约收敛于权威投影**
    - **Validates: Requirements 10.7**

- [ ] 10. 实现 AI 对手
  - [ ] 10.1 实现评分函数与 Easy/Normal 选择器
    - 在 `AI/` 实现 `Evaluation.Score`（英雄有效生命差、场面攻血和差、剩余可用法力）
    - `RandomSelector`（Easy，独立随机源均匀选择）与 `GreedySelector`（Normal，最高分、平局取最小下标）
    - 选择器只接收 `PlayerView`
    - _Requirements: 12.6, 12.7_

  - [ ] 10.2 实现 Hard 难度搜索选择器
    - 本方回合操作序列搜索，复用 Normal 评分函数，预算 3 秒，超时返回 best-so-far 序列首个操作
    - 未知牌以无信息占位卡填充，模拟抽牌只减张数
    - _Requirements: 12.8, 12.12_

  - [ ] 10.3 实现 AI_Opponent 决策外壳
    - 通过与人类相同的 Player_Action 接口提交；非法重选上限 10 次；仅结束回合可选或 8 秒未被接受时兜底结束回合
    - _Requirements: 12.2, 12.9, 12.10, 12.13_

  - [ ] 10.4* 为 AI 信息闭包编写属性测试
    - **Property 38: AI 决策的可见信息闭包**
    - **Validates: Requirements 12.3**

  - [ ] 10.5* 为合法操作枚举等价编写属性测试
    - **Property 39: 合法操作枚举与引擎判定等价**
    - **Validates: Requirements 12.2, 14.5, 14.6**

  - [ ] 10.6* 为 AI 难度语义编写属性测试
    - **Property 40: AI 难度决策语义**
    - **Validates: Requirements 12.6, 12.7, 12.8, 12.12**

  - [ ] 10.7* 为 AI 兜底路径编写属性测试
    - **Property 41: AI 非法重选上限与结束回合兜底**
    - **Validates: Requirements 12.9, 12.10, 12.13**

  - [ ] 10.8* 编写 AI 自对局与先手分布示例测试
    - 固定种子运行 100 局 Easy 自对局，断言 ≥95 局在回合计数 100 前结束、无未处理异常与决策超时
    - 以固定的 10000 个种子统计先手方分布接近 50%
    - _Requirements: 4.3, 12.11_

- [ ] 11. 实现网络消息协议
  - [ ] 11.1 实现消息信封与 DTO
    - 在 `Protocol/` 实现信封（`type`/`requestId`/`sessionToken`/`payload`）与 C→S、S→C 全部消息 DTO
    - 实现 `EventBatch`、`Snapshot`、`MatchResultPayload` 的 Newtonsoft.Json 编解码
    - _Requirements: 8.4, 10.5, 13.10_

  - [ ] 11.2* 编写协议编解码单元测试
    - 断言各消息类型编解码往返一致、未知消息类型被拒绝
    - _Requirements: 10.5_

- [ ] 12. 实现账号服务与凭据管理
  - [ ] 12.1 实现账号注册与登录
    - 在 `ServerLogic/Accounts` 实现 `AccountService.Register`/`Login`：PBKDF2-HMAC-SHA256（100k 迭代、16 字节盐）
    - 长度约束校验（账号 3..16、凭据 8..64）与账号标识占用检查；失败响应不区分账号错误与凭据错误
    - _Requirements: 13.1, 13.2, 13.3, 13.5_

  - [ ] 12.2 实现登录节流
    - `LoginThrottle`：5 分钟内 10 次失败触发 5 分钟锁定（正确凭据也不签发），返回剩余锁定秒数；锁定结束与成功登录均重置计数
    - _Requirements: 13.6, 13.7_

  - [ ] 12.3 实现会话凭据服务
    - `SessionTokenService`：24 小时有效期，签发新凭据即使旧凭据失效，每账号至多 1 个有效凭据；校验失败返回需重新登录
    - _Requirements: 13.4, 13.8, 13.11_

  - [ ] 12.4 实现 Collection 与 Deck 持久化
    - 注册时写入全部 Basic 卡各 2 份的初始 Collection
    - `WriteCollection`/`SaveDeck` 采用写临时文件 + 原子替换；失败时旧内容完整保留
    - 每账号至多 9 个 Deck（含未完成状态）；套牌名称长度校验；登录成功时下发 Collection 与全部 Deck
    - _Requirements: 2.1, 2.6, 2.9, 3.8, 3.13, 3.14, 3.15, 3.16, 13.9_

  - [ ] 12.5* 为初始 Collection 编写属性测试
    - **Property 3: 注册写入的初始 Collection**
    - **Validates: Requirements 2.1**

  - [ ] 12.6* 为账号数据写入语义编写属性测试
    - **Property 5: 账号数据写入的全有或全无与读回一致性**
    - **Validates: Requirements 2.6, 2.9, 3.8, 13.9**

  - [ ] 12.7* 为套牌保存拒绝语义编写属性测试
    - **Property 9: 套牌保存的拒绝语义**
    - **Validates: Requirements 3.13, 3.14, 3.15, 3.16**

  - [ ] 12.8* 为注册与凭据校验编写属性测试
    - **Property 42: 注册与凭据校验**
    - **Validates: Requirements 13.1, 13.2, 13.3**

  - [ ] 12.9* 为会话凭据唯一性编写属性测试
    - **Property 43: 会话凭据的唯一性与校验**
    - **Validates: Requirements 13.4, 13.8, 13.10, 13.11**

  - [ ] 12.10* 为登录节流状态机编写属性测试
    - **Property 44: 登录节流状态机与统一失败响应**
    - **Validates: Requirements 13.5, 13.6, 13.7**
    - 实现 `TimelineGen`（时钟注入的 (时刻, 事件) 序列）

- [ ] 13. 实现匹配服务与连接监督
  - [ ] 13.1 实现 Matchmaking_Queue
    - 入队（记录账号、Deck、加入时刻、创建顺序）、按 `(joinedAtMs, creationSeq)` 取最早两条配对、取消、按原加入时刻重新入队
    - 拒绝不合法或未完成 Deck 的入队与同账号重复入队；60 秒未配对时保留条目
    - _Requirements: 9.1, 9.3, 9.5, 9.6, 9.7, 9.8, 9.9, 9.10, 9.11_

  - [ ] 13.2 实现 Connection_Supervisor
    - 心跳 10 秒未达 → 标记断线并启动 90 秒重连计时（每次断线重新计时）
    - 断线方成为当前回合方后自动结束回合并拒绝其原连接操作；有效凭据重连则清除标记、停止计时并下发过滤后快照
    - 单方计时结束判负、双方计时均结束则结束 Match 且无胜方
    - _Requirements: 11.1, 11.2, 11.4, 11.5, 11.6, 11.11_

  - [ ] 13.3* 为队列 FIFO 配对编写属性测试
    - **Property 27: 匹配队列的 FIFO 配对**
    - **Validates: Requirements 9.1, 9.3**

  - [ ] 13.4* 为队列状态机不变量编写属性测试
    - **Property 28: 匹配队列状态机不变量**
    - **Validates: Requirements 9.5, 9.6, 9.8, 9.9, 9.10**

  - [ ] 13.5* 为重新入队保留加入时刻编写属性测试
    - **Property 29: 配对失败重新入队保留原加入时刻**
    - **Validates: Requirements 9.7, 9.11**

  - [ ] 13.6* 为断线计时与无效重连编写属性测试
    - **Property 36: 断线计时重启与无效重连的不变性**
    - **Validates: Requirements 11.1, 11.6**

  - [ ] 13.7* 为连接监督状态机编写属性测试
    - **Property 37: 连接监督器状态机**
    - **Validates: Requirements 8.5, 11.2, 11.4, 11.5, 11.11**

- [ ] 14. 实现服务端宿主与对局会话
  - [ ] 14.1 实现 Match_Actor 与幂等去重
    - 每个 Match 一个单线程 actor，按到达顺序串行 `Apply`，本次更新完成后才处理下一个操作
    - `ActionDeduplicator` 按 `(side, actionSeq)` 缓存首次结果并返回相同结果
    - 交由引擎前拒绝非当前回合方与失效凭据的操作；捕获未预期异常并按异常终止路径处理
    - _Requirements: 10.1, 10.2, 10.3, 10.4, 10.12, 15.8_

  - [ ] 14.2 实现 Match_Log_Store
    - 落盘持久化（Match 结束后 10 秒内）、间隔不超过 5 秒最多重试 3 次、失败写错误记录且不阻塞结算下发、保留 7 天后删除
    - _Requirements: 15.4, 15.5_

  - [ ] 14.3 实现 WebSocket 端点与请求路由
    - Kestrel + wss（TLS）承载全部账号、匹配与对局消息；非 TLS 连接被拒绝且不处理其中凭据
    - 配对后 5 秒内创建权威引擎实例并下发对局会话标识；15 秒未确认则取消配对
    - _Requirements: 9.2, 9.4, 9.7, 10.5, 13.10, 13.11, 13.12, 13.13_

  - [ ] 14.4 实现结算数据下发与会话资源释放
    - Match 结束后 3 秒内向双方下发含结果、结束原因、回合计数与对局时长的结算数据
    - 收齐双方接收确认或 30 秒超时后释放会话资源
    - _Requirements: 8.4, 8.5_

  - [ ] 14.5* 为结算数据一致性编写属性测试
    - **Property 26: 结算数据与终局状态一致**
    - **Validates: Requirements 8.4**

  - [ ] 14.6* 为权威串行处理编写属性测试
    - **Property 30: 权威串行处理等价性**
    - **Validates: Requirements 10.1, 10.2**

  - [ ] 14.7* 为事件序号与日志完整性编写属性测试
    - **Property 31: 事件序号连续单调且日志完整未过滤**
    - **Validates: Requirements 10.5, 15.1, 15.2, 15.3**

  - [ ] 14.8* 为操作幂等性编写属性测试
    - **Property 35: 操作幂等性**
    - **Validates: Requirements 10.12**

  - [ ] 14.9* 编写引擎异常隔离示例测试
    - 注入抛异常的效果脚本，断言日志标记为异常终止、双方收到服务端错误响应、同进程其他 Match 不受影响
    - _Requirements: 15.8_

  - [ ] 14.10* 编写日志持久化集成测试
    - 注入 I/O 失败，断言重试次数 ≤3、间隔 ≤5 秒、不阻塞结算下发；保留期到期后删除
    - _Requirements: 15.4, 15.5_

  - [ ] 14.11* 编写传输层加密集成测试
    - 断言非 TLS 连接被拒绝且请求体中的账号标识与凭据未被处理
    - _Requirements: 13.12, 13.13_

  - [ ] 14.12* 编写服务端处理时延性能测试
    - 以 100 个并发进行中 Match 采样处理时长，断言 p95 ≤ 200ms、单次 ≤ 1000ms（不含网络传输）
    - _Requirements: 10.10_

- [ ] 15. 检查点 - 确认服务端逻辑与宿主测试通过
  - Ensure all tests pass, ask the user if questions arise.

- [ ] 16. 实现客户端网络与同步层
  - [ ] 16.1 实现 Network_Client
    - `ClientWebSocket` over wss，全部请求携带当前有效 Session_Token；心跳发送
    - 连接中断后立即首次重连，后续两次间隔不超过 5 秒，90 秒内全部失败则丢弃本地副本
    - _Requirements: 11.7, 11.8, 13.10_

  - [ ] 16.2 实现 Interaction_Gate
    - 提交后置界面元素为等待态并拒绝重复提交；5 秒未确认则解除等待态、提示未确认并允许沿用同一操作序号重新提交
    - _Requirements: 10.9, 10.11_

  - [ ] 16.3 实现 Sync_Guard
    - 序号缺口或应用后状态不一致时暂停播放并请求完整快照，以快照覆盖本地副本后恢复；连续 3 次快照请求超时进入同步失败态
    - _Requirements: 10.8, 10.13_

  - [ ] 16.4 实现 Event_Player
    - 按 `Sequence` 升序播放并驱动 `PlayerView` 归约；播放中锁定本方操作提交元素并展示播放指示
    - _Requirements: 10.7, 14.11_

  - [ ] 16.5* 为快照恢复与同步失败编写属性测试
    - **Property 34: 快照恢复与同步失败判定**
    - **Validates: Requirements 10.8, 10.13**

- [ ] 17. 实现客户端界面流程
  - [ ] 17.1 实现 UI_Shell 导航与登录界面
    - 界面栈 Login → MainMenu → Collection / DeckBuilder / DeckSelect → Match → Result
    - 登录界面三元素；登录被拒时保留账号标识、清空凭据并展示失败提示；主菜单五个入口
    - _Requirements: 14.1, 14.2, 14.13_

  - [ ] 17.2 实现 Collection_ViewModel 与收藏界面
    - 展示名称、费用、类型、稀有度、持有份数；每页 ≤8 并提供翻页；「已拥有种类数 / 总种类数」
    - 多维筛选（费用档、稀有度、类型、职业、名称关键字不区分大小写）合取生效；无结果时保留筛选并提供清除入口；读取失败时只展示提示与重试入口
    - _Requirements: 2.2, 2.3, 2.4, 2.5, 2.7, 2.8_

  - [ ] 17.3 实现 Deck_Builder_ViewModel 与套牌构建界面
    - 增删卡时按 Deck_Validator 拒绝违规添加并展示被违反的约束类别；展示份数之和、剩余张数与 9 区间费用曲线
    - 套牌码导入导出；导入失败时保留编辑内容并展示失败原因类别；保存失败保留编辑内容
    - _Requirements: 3.6, 3.7, 3.10, 3.12, 3.14, 3.15, 3.16_

  - [ ] 17.4 实现套牌选择与匹配界面
    - 逐条列出全部已保存 Deck，仅合法且非未完成的可选，不可选项展示原因；无合法 Deck 时禁用开始入口并提供前往构建入口
    - 匹配中以 1 秒间隔展示已等待秒数并提供取消入口；等待 60 秒后展示继续等待与转为 AI 对战入口
    - _Requirements: 9.2, 9.6, 14.3, 14.12_

  - [ ] 17.5 实现 Match_Presenter 对局界面
    - 展示双方英雄生命/护甲、场上随从攻血、本方手牌、对方手牌张数、双方牌库剩余、本方法力与上限、回合剩余秒数（≥1 次/秒刷新）
    - 选中手牌时 100 毫秒内高亮与引擎判定完全一致的合法目标与放置位置；费用不足的卡置为不可打出并拒绝提交
    - 事件播放结束且为本方回合时 200 毫秒内恢复可交互；投降需二次确认
    - _Requirements: 5.11, 14.4, 14.5, 14.6, 14.7, 14.8_

  - [ ] 17.6 实现结算界面
    - 2 秒内展示本方结果、结束原因、回合计数与对局时长，提供返回主菜单与再来一局入口
    - 再来一局以上一局 Deck 与对战方式发起新 Match
    - _Requirements: 8.6, 8.9_

  - [ ] 17.7 实现断线与重连界面
    - 对手断线时展示提示与从 90 递减的重连剩余秒数；本方重连中展示提示与已重试次数
    - 重新登录后主界面展示返回对局入口与重连剩余秒数；返回对局携带凭据重连并在收到快照后进入对局界面
    - 重连全部失败时展示对局已结束提示与返回主界面入口
    - _Requirements: 11.3, 11.7, 11.8, 11.9, 11.10_

  - [ ] 17.8* 为收藏筛选与分页编写属性测试
    - **Property 4: 收藏筛选的合取语义与分页完备性**
    - **Validates: Requirements 2.3, 2.4, 2.8**

  - [ ] 17.9* 编写界面契约 EditMode 示例测试
    - 断言各界面元素齐备与展示时限、1920x1080 与 1280x720 下无遮挡重叠且元素完整可见、可点击区域 ≥44x44、无障碍名称非空
    - _Requirements: 14.1, 14.2, 14.3, 14.4, 14.9, 14.10, 14.11_

- [ ] 18. 实现本地 AI 对战会话
  - [ ] 18.1 实现 Local_Ai_Session
    - 3 秒内创建本地 Rules_Engine 实例，装配玩家 Deck 与 AI_Opponent 的合法 Deck 开始 Match
    - AI 操作前后各插入 0.5~1.5 秒表现延迟（不计入 8 秒决策与 3 秒计算预算）；8 秒未提交被接受操作则代为结束回合
    - 连接不可用时允许使用本地缓存的合法 Deck 开始并完成 AI 对战
    - _Requirements: 12.1, 12.4, 12.5, 12.13, 12.14_

  - [ ] 18.2* 编写本地 AI 会话 EditMode 示例测试
    - 断言创建时限、表现延迟区间、决策时限兜底与离线可用路径
    - _Requirements: 12.1, 12.4, 12.5, 12.14_

- [ ] 19. 整体装配与端到端验证
  - [ ] 19.1 装配客户端启动流程
    - 启动时加载 `cards.jsonl` 并注册效果脚本；加载失败时展示数据损坏提示并阻止进入对局流程
    - 将 UI_Shell、Network_Client、Sync_Guard、Interaction_Gate、Event_Player、Local_Ai_Session 接入场景与依赖注入
    - _Requirements: 1.5, 1.11, 14.1, 14.2_

  - [ ] 19.2* 编写端到端集成测试
    - 覆盖「登录 → 保存套牌 → 匹配 → 联网对局 → 结算」与「登录 → AI 对战 → 结算」两条完整链路
    - _Requirements: 8.4, 9.4, 10.7, 12.1, 14.4_

- [ ] 20. 最终检查点 - 确认全部测试通过
  - Ensure all tests pass, ask the user if questions arise.

## Notes

- 带 `*` 的子任务为可选项，可为快速 MVP 跳过；核心实现子任务不可跳过
- 设计文档的 44 条 Correctness Property 各对应恰好一个属性测试子任务，属性编号与需求条款在子任务中显式标注
- 属性测试默认迭代 100 次，规则引擎类属性设为 1000 次
- 检查点任务（4、8、15、20）用于分阶段验证，不产出新代码
- 时钟一律注入，测试不读真实时间；引擎内禁止 `System.Random`、`DateTime.Now`、`Guid.NewGuid`

## Task Dependency Graph

```json
{
  "waves": [
    { "id": 0, "tasks": ["1.1", "1.2"] },
    { "id": 1, "tasks": ["1.3", "2.1"] },
    { "id": 2, "tasks": ["2.2", "2.3", "2.7"] },
    { "id": 3, "tasks": ["2.4", "2.8", "3.1"] },
    { "id": 4, "tasks": ["2.5", "2.6", "2.9", "3.2"] },
    { "id": 5, "tasks": ["3.3", "3.4", "3.5", "5.1"] },
    { "id": 6, "tasks": ["5.2"] },
    { "id": 7, "tasks": ["5.3", "6.1"] },
    { "id": 8, "tasks": ["5.4", "5.5", "6.2", "6.3"] },
    { "id": 9, "tasks": ["6.4", "6.5", "7.1"] },
    { "id": 10, "tasks": ["6.6", "7.2", "7.3"] },
    { "id": 11, "tasks": ["7.4", "7.5", "9.1"] },
    { "id": 12, "tasks": ["6.7", "6.8", "6.9", "6.10", "6.11", "6.12", "6.13"] },
    { "id": 13, "tasks": ["7.6", "7.7", "7.8", "7.9", "7.10", "7.11"] },
    { "id": 14, "tasks": ["9.2", "9.3", "9.4", "11.1"] },
    { "id": 15, "tasks": ["9.5", "9.6", "9.7", "10.1", "11.2"] },
    { "id": 16, "tasks": ["10.2", "10.3", "12.1", "13.1"] },
    { "id": 17, "tasks": ["10.4", "10.5", "10.6", "10.7", "10.8", "12.2", "12.3", "12.4", "13.2"] },
    { "id": 18, "tasks": ["12.5", "12.6", "12.7", "12.8", "12.9", "12.10", "13.3", "13.4", "13.5", "13.6", "13.7", "14.1"] },
    { "id": 19, "tasks": ["14.2", "14.3", "14.4"] },
    { "id": 20, "tasks": ["14.5", "14.6", "14.7", "14.8", "14.9", "14.10", "14.11", "14.12", "16.1"] },
    { "id": 21, "tasks": ["16.2", "16.3", "16.4", "17.1"] },
    { "id": 22, "tasks": ["16.5", "17.2", "17.3", "17.4", "17.5", "17.6", "17.7"] },
    { "id": 23, "tasks": ["17.8", "17.9", "18.1"] },
    { "id": 24, "tasks": ["18.2", "19.1"] },
    { "id": 25, "tasks": ["19.2"] }
  ]
}
```
