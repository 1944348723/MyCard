# Requirements Document

## Introduction

本规格定义一款使用 Unity 从零构建的集换式卡牌对战游戏（TCG），玩法参考《炉石传说》的回合制单人/双人对战模式。玩家可以收集卡牌、构建套牌，并通过两种方式进行对战：在线匹配与真人玩家对战，或与本地 AI 对手对战。

系统采用服务端权威（server-authoritative）架构：所有对局规则判定在权威端执行，客户端只负责发送玩家意图与呈现结果，以防止作弊与状态分歧。对局核心规则引擎设计为不依赖 Unity 引擎 API 的纯 C# 模块，使其可以同时运行在专用服务器进程与客户端（用于 AI 对战与本地预演）。

本文档覆盖的范围包括：卡牌与套牌数据模型、卡牌收藏、套牌构建、回合制对局循环、法力资源系统、战斗规则、卡牌效果结算、在线匹配与权威联网对局、AI 对手行为与难度、断线重连处理、账号与进度持久化、以及界面流程。

本文档不覆盖：卡牌美术资源制作流程、内购与真实货币支付、天梯排名算法调优、跨平台商店发布流程、竞技场/酒馆战棋等衍生模式。

## Glossary

- **Card_Definition（卡牌定义）**：卡牌的静态模板数据，包含卡牌 ID、名称、费用、类型、稀有度、职业归属、基础属性与效果脚本引用。存储于卡牌数据文件中，运行期只读。
- **Card_Instance（卡牌实例）**：一次对局中由 Card_Definition 生成的运行期对象，拥有唯一实例 ID 与可变状态（当前攻击力、当前生命值、增益列表、所在区域）。
- **Card_Type（卡牌类型）**：卡牌的类别，取值为 Minion（随从）、Spell（法术）、Weapon（武器）、Hero_Power（英雄技能）之一。
- **Minion（随从）**：可放置在战场上、拥有攻击力与生命值、可进行攻击的 Card_Instance。
- **Spell（法术）**：打出后立即结算效果、不进入战场的 Card_Instance。
- **Hero（英雄）**：代表玩家本体的实体，拥有生命值、护甲值与一个 Hero_Power。
- **Deck（套牌）**：玩家构建的卡牌集合，由套牌名称、所属职业与卡牌条目列表组成。
- **Deck_Entry（套牌条目）**：套牌中的一条记录，由一个 Card_Definition ID 与该卡的份数组成。
- **Collection（收藏）**：某个账号已拥有的 Card_Definition ID 及其持有份数的集合。
- **Match（对局）**：两名对战方从开局到胜负判定结束的一次完整游戏过程。
- **Player_Side（对战方）**：Match 中的一方，可以是人类玩家或 AI_Opponent。
- **Turn（回合）**：单个 Player_Side 的行动周期，由回合开始阶段、行动阶段、回合结束阶段组成。
- **Mana（法力）**：打出卡牌所消耗的资源，包含当前可用法力值与法力水晶上限。
- **Board（战场）**：一个 Player_Side 拥有的随从放置区域。
- **Hand（手牌区）**：一个 Player_Side 当前持有、可打出的 Card_Instance 集合。
- **Draw_Pile（牌库区）**：一个 Player_Side 尚未抽取的 Card_Instance 有序序列。
- **Graveyard（墓地区）**：一个 Player_Side 已被摧毁或已结算完毕的 Card_Instance 集合。
- **Game_State（对局状态）**：完整描述一个 Match 在某一时刻的数据快照，包含双方英雄、各区域内容、法力状态、当前回合归属与回合计数。
- **Rules_Engine（规则引擎）**：接收一个 Game_State 与一个 Player_Action，判定合法性并产出新的 Game_State 与 Game_Event 序列的纯 C# 模块。
- **Player_Action（玩家操作）**：一个对战方提交的意图指令，取值为打出卡牌、随从攻击、使用英雄技能、结束回合、投降之一。
- **Game_Event（对局事件）**：Rules_Engine 产出的状态变更记录，用于驱动客户端表现与对局日志。
- **Effect_Resolver（效果结算器）**：按结算顺序处理卡牌效果、触发器与连锁反应的 Rules_Engine 子模块。
- **Trigger（触发器）**：绑定在 Card_Instance 上、在特定 Game_Event 发生时激活效果的规则单元。
- **Card_Parser（卡牌解析器）**：将卡牌数据文件文本解析为 Card_Definition 集合的模块。
- **Card_Serializer（卡牌序列化器）**：将 Card_Definition 集合格式化输出为卡牌数据文件文本的模块。
- **Deck_Code_Codec（套牌码编解码器）**：在 Deck 与可分享的套牌码字符串之间双向转换的模块。
- **Game_Server（对局服务器）**：运行 Rules_Engine 权威实例、管理已建立对局会话的服务端进程。
- **Matchmaking_Service（匹配服务）**：维护匹配队列并将等待中的玩家配对为 Match 的服务端模块。
- **Game_Client（游戏客户端）**：运行在玩家设备上的 Unity 应用，负责采集输入、发送 Player_Action、播放表现。
- **AI_Opponent（AI 对手）**：由本地程序控制的 Player_Side，通过与人类玩家相同的 Player_Action 接口参与 Match。
- **AI_Difficulty（AI 难度）**：AI_Opponent 的决策强度等级，取值为 Easy、Normal、Hard 之一。
- **Session_Token（会话凭据）**：账号登录后由服务端签发、用于标识玩家身份与恢复对局连接的凭据。
- **Account_Service（账号服务）**：管理账号注册、登录、Collection 与 Deck 持久化的服务端模块。
- **UI_Shell（界面外壳）**：Game_Client 中负责主菜单、收藏、套牌构建、匹配、对局与结算界面导航的模块。

## Requirements

### Requirement 1: 卡牌定义数据与解析

**User Story:** 作为游戏设计者，我希望以外部数据文件描述卡牌，以便在不修改代码的情况下新增和调整卡牌。

#### Acceptance Criteria

1. THE Card_Definition SHALL 包含以下字段：卡牌 ID（1 至 64 个字符、在集合内唯一）、名称（1 至 40 个字符）、描述文本（0 至 300 个字符）、法力费用（0 至 30 的整数）、Card_Type（取值为 Minion、Spell、Weapon、Hero_Power 之一）、稀有度（取值为基础、普通、稀有、史诗、传说之一）、职业归属（取值为中立或第 10 条所述 4 个可选职业之一）与效果脚本引用（0 至 64 个字符），且卡牌 ID、名称、描述文本与效果脚本引用四个字符串字段均 SHALL 为良构 UTF-16 文本（不包含未配对的代理项字符）。
2. WHERE Card_Type 为 Minion，THE Card_Definition SHALL 额外包含基础攻击力（0 至 99 的整数）与基础生命值（1 至 99 的整数）字段。
3. WHERE Card_Type 为 Weapon，THE Card_Definition SHALL 额外包含基础攻击力（0 至 99 的整数）与耐久度（1 至 99 的整数）字段。
4. WHEN 一个符合卡牌数据格式且卡牌条目数量不超过 2000 的文本被提交，THE Card_Parser SHALL 输出条目数量与文本中卡牌条目数量相等、且每个字段值与文本中对应取值相等的 Card_Definition 集合，并将加载状态标记为已成功加载。
5. IF 提交的文本不符合卡牌数据格式，THEN THE Card_Parser SHALL 拒绝整份文本、返回列出全部格式错误的出错行号与出错字段名的错误信息、不产出部分加载结果，并保持上一次成功加载的 Card_Definition 集合不变。
6. IF 提交的文本中存在重复的卡牌 ID，THEN THE Card_Parser SHALL 拒绝整份文本并返回列出全部重复卡牌 ID 及其各次出现行号的错误信息。
7. IF 提交的文本中某个卡牌条目缺少第 1、2 或 3 条要求的字段，或其字段取值超出第 1、2 或 3 条规定的数值范围或枚举取值集合，或其效果脚本引用指向未注册的效果脚本，THEN THE Card_Parser SHALL 拒绝整份文本并返回逐条标识违规卡牌 ID 与违规字段名的错误信息。
8. THE Card_Serializer SHALL 将 Card_Definition 集合输出为符合卡牌数据格式、且可被 Card_Parser 无错误解析的文本。
9. WHEN Card_Serializer 对一个合法 Card_Definition 集合输出的文本被提交给 Card_Parser，THE Card_Parser SHALL 产出与原集合卡牌数量相等、且按卡牌 ID 一一对应的全部字段值均相等的集合（往返一致性）。
10. THE 卡牌数据集合 SHALL 至少包含 120 张 Card_Definition，其中职业归属为中立的卡牌不少于 40 张，且 4 个可选职业各自的职业归属卡牌均不少于 20 张。
11. IF 提交的文本被拒绝且此前不存在成功加载过的 Card_Definition 集合，THEN THE Card_Parser SHALL 输出空集合并将加载状态标记为未加载。
12. WHERE Card_Type 为 Spell 或 Hero_Power，THE Card_Definition SHALL 包含非空的效果脚本引用字段。

### Requirement 2: 卡牌收藏管理

**User Story:** 作为玩家，我希望查看自己拥有的卡牌，以便了解可用于构建套牌的资源。

#### Acceptance Criteria

1. WHEN 玩家首次完成账号注册，THE Account_Service SHALL 为该账号写入初始 Collection，该 Collection 包含稀有度为基础的全部 Card_Definition 各 2 份，且不包含稀有度非基础的 Card_Definition。
2. WHEN 玩家进入收藏界面，THE UI_Shell SHALL 在 2 秒内展示当前账号 Collection 中持有份数不低于 1 的每张卡牌的名称、法力费用、Card_Type、稀有度与持有份数，不展示持有份数为 0 的 Card_Definition，每页展示不超过 8 张卡牌并提供翻页入口。
3. WHEN 玩家在收藏界面提交筛选条件，THE UI_Shell SHALL 在 1 秒内仅展示同时满足全部已选筛选条件的卡牌，且名称关键字匹配不区分大小写。
4. THE UI_Shell SHALL 支持按法力费用（0 至 7 各一档，7 以上合并为一档）、稀有度、Card_Type、职业归属（4 个可选职业与中立）与名称关键字（长度 1 至 20 个字符）筛选 Collection，并支持多个筛选维度同时生效。
5. WHILE 收藏界面处于打开状态，THE UI_Shell SHALL 展示 Collection 中持有份数不低于 1 的 Card_Definition 种类数与卡牌数据集合中 Card_Definition 总种类数，形式为「已拥有种类数 / 总种类数」。
6. WHEN Account_Service 完成一次 Collection 写入，THE Account_Service SHALL 在返回成功响应前将变更持久化，使该账号下次登录读取到的 Collection 与写入后状态的卡牌 ID 与持有份数全部相等。
7. IF 玩家进入收藏界面时 Account_Service 读取 Collection 未成功返回，THEN THE UI_Shell SHALL 展示说明读取失败的提示文本与重试操作入口，且不展示任何卡牌条目。
8. IF 当前筛选条件下可展示的卡牌数量为 0，THEN THE UI_Shell SHALL 展示无匹配结果的提示文本、保留玩家已选筛选条件，并提供清除筛选条件的操作入口。
9. IF Account_Service 的一次 Collection 写入未持久化成功，THEN THE Account_Service SHALL 返回写入失败的响应，并使该账号的 Collection 保持写入前的卡牌 ID 与持有份数不变。

### Requirement 3: 套牌构建

**User Story:** 作为玩家，我希望创建和编辑套牌，以便用自己的策略参与对战。

#### Acceptance Criteria

1. THE Deck SHALL 由一个长度为 1 至 24 个字符的套牌名称、一个职业归属与一个至多包含 30 条记录的 Deck_Entry 列表组成，且每条 Deck_Entry 的份数取值为 1 或 2。
2. THE 合法 Deck SHALL 使其全部 Deck_Entry 的份数之和恰好等于 30，且同一 Card_Definition ID 在 Deck_Entry 列表中最多出现 1 次、份数不超过 2。
3. WHERE 卡牌稀有度为传说，THE 合法 Deck SHALL 限制该 Card_Definition ID 对应 Deck_Entry 的份数恰好为 1。
4. THE 合法 Deck SHALL 使每条 Deck_Entry 对应的 Card_Definition 的职业归属为中立或与该 Deck 的职业归属相同。
5. THE 合法 Deck SHALL 使每条 Deck_Entry 对应的 Card_Definition ID 在当前账号 Collection 中的持有份数不低于该 Deck_Entry 的份数。
6. IF 玩家向套牌添加一张会使该套牌违反第 2、3、4 或 5 条约束的卡牌，THEN THE UI_Shell SHALL 拒绝该次添加、保持 Deck_Entry 列表不变，并展示指明被违反约束类别的提示文本。
7. WHILE 套牌构建界面处于打开状态，THE UI_Shell SHALL 展示当前 Deck_Entry 份数之和、剩余可添加张数（等于 30 减去当前份数之和），以及按法力费用 0、1、2、3、4、5、6、7 与 7 以上共 9 个区间统计的卡牌张数分布。
8. WHEN 玩家保存一个合法 Deck，THE Account_Service SHALL 在 2 秒内持久化该 Deck，使玩家下次登录时读取到相同的套牌名称、职业归属与 Deck_Entry 列表，并将该 Deck 在匹配与 AI 对战的套牌选择列表中置为可选状态。
9. IF 玩家提交保存的 Deck 满足第 3、4、5 条约束但其 Deck_Entry 份数之和小于 30，THEN THE UI_Shell SHALL 允许保存该 Deck、将其标记为未完成状态，并在匹配与 AI 对战的套牌选择列表中将其置为不可选状态，使该 Deck 无法用于开始 Match。
10. THE Deck_Code_Codec SHALL 将 Deck 编码为长度不超过 256 个可见 ASCII 字符的套牌码字符串，并将套牌码字符串解码为包含职业归属与 Deck_Entry 列表的 Deck。
11. 对于任意合法 Deck，THE Deck_Code_Codec SHALL 在解码自身编码结果后产出与原 Deck 职业归属相同、且 Deck_Entry 列表中每个 Card_Definition ID 与其份数全部相等的 Deck（往返一致性）。
12. IF 玩家提交的套牌码字符串存在长度超过 256 个字符、包含非可见 ASCII 字符、职业归属不可识别、包含未注册的 Card_Definition ID，或解码结果违反第 2 或第 3 条约束中任一情形，THEN THE UI_Shell SHALL 拒绝该次导入、保留当前编辑内容不变，并展示指明失败原因类别的提示文本。
13. THE Account_Service SHALL 允许每个账号最多保存 9 个 Deck，其中包含处于未完成状态的 Deck。
14. IF 当前账号已保存 9 个 Deck 且玩家提交保存一个新建 Deck，THEN THE Account_Service SHALL 拒绝该次保存并保持已持久化的 Deck 列表不变，且 THE UI_Shell SHALL 展示说明套牌数量已达上限的提示文本并保留当前编辑内容。
15. IF 玩家提交保存的 Deck 的套牌名称为空、仅由空白字符组成或长度超过 24 个字符，THEN THE UI_Shell SHALL 拒绝该次保存、保留当前编辑内容，并展示指明名称长度要求的提示文本。
16. IF Account_Service 持久化 Deck 未在 2 秒内完成或返回失败，THEN THE UI_Shell SHALL 展示保存失败提示文本、保留当前编辑内容，并保持已持久化的 Deck 列表不变。

### Requirement 4: 对局开局与初始状态

**User Story:** 作为玩家，我希望对局以公平且一致的方式开始，以便双方处于对等起点。

#### Acceptance Criteria

1. WHEN 一个 Match 开始，THE Rules_Engine SHALL 为每个 Player_Side 创建一个当前生命值为 30、生命值上限为 30、护甲值为 0 的 Hero，其 Hero_Power 为该方 Deck 职业归属对应的 Hero_Power，并将该方法力水晶上限与当前可用法力值均设为 0。
2. WHEN 一个 Match 开始，THE Rules_Engine SHALL 将每个 Player_Side 的 Deck 中的 30 张卡牌逐张转换为拥有唯一实例 ID 的 Card_Instance、以本局随机源产生的随机排序生成该方包含 30 张 Card_Instance 的 Draw_Pile，并将该方 Hand、Board 与 Graveyard 初始化为空。
3. WHEN 一个 Match 开始，THE Rules_Engine SHALL 随机选择恰好一个 Player_Side 作为先手方，且每个 Player_Side 被选为先手方的概率均为 50%，选择结果在相同随机种子下保持一致。
4. WHEN 先手方被确定，THE Rules_Engine SHALL 按 Draw_Pile 顶部顺序为先手方抽取 3 张 Card_Instance 至 Hand、为后手方抽取 4 张 Card_Instance 至 Hand，使抽取后先手方 Hand 为 3 张且 Draw_Pile 为 27 张、后手方 Hand 为 4 张且 Draw_Pile 为 26 张。
5. WHEN 开局抽牌完成，THE Rules_Engine SHALL 向后手方 Hand 加入 1 张法力费用为 0、打出后使该方当前可用法力值增加 1 且不改变该方法力水晶上限的法力水晶补偿 Card_Instance，该 Card_Instance 不取自 Draw_Pile 且不减少 Draw_Pile 张数，加入后后手方 Hand 为 5 张。
6. WHEN 开局抽牌完成，THE Rules_Engine SHALL 同时为双方开启替换阶段并启动一个 30 秒倒计时，在倒计时内为每个 Player_Side 接受最多一次生效的替换选择提交，其可选替换对象为该方开局抽牌获得的 Card_Instance（不含法力水晶补偿 Card_Instance），可提交张数范围为 0 张至该方开局抽牌张数。
7. IF 一个 Player_Side 在 30 秒替换倒计时到达时仍未提交替换选择，THEN THE Rules_Engine SHALL 视该方替换 0 张卡牌、保持该方 Hand 内容不变并继续对局。
8. WHEN 双方均已提交生效的替换选择或替换倒计时到达 30 秒（以先发生者为准），THE Rules_Engine SHALL 结束替换阶段、将回合归属设为先手方并将回合计数设为 1。
9. THE Rules_Engine SHALL 以 Match 初始化时传入的随机种子初始化本局唯一随机源，使本局全部随机排序与随机选择仅由该随机源决定，并在给定相同随机种子、相同双方 Deck 与相同 Player_Action 序列时产出逐字段相等的 Game_State 序列（可重放性）。
10. WHEN 一个 Player_Side 提交的替换选择被判定为合法，THE Rules_Engine SHALL 将被选中的 Card_Instance 放回该方 Draw_Pile、以本局随机源产生的随机排序重新排列该 Draw_Pile、按 Draw_Pile 顶部顺序补抽与被替换张数相等的 Card_Instance 至该方 Hand，并使该方 Hand 张数与提交前相同。
11. IF 一个 Player_Side 提交的替换选择包含不属于该方 Hand 的 Card_Instance、包含法力水晶补偿 Card_Instance、包含重复的 Card_Instance，或该方已有一次生效的替换选择提交，THEN THE Rules_Engine SHALL 拒绝该次提交、向提交方返回替换选择非法的拒绝原因，并保持该方 Hand 与 Draw_Pile 不变。
12. WHILE Match 处于替换阶段，THE Rules_Engine SHALL 拒绝替换选择提交与投降以外的全部 Player_Action，并向提交方返回对局尚未进入行动阶段的拒绝原因。

### Requirement 5: 回合循环与法力资源

**User Story:** 作为玩家，我希望回合与资源按固定规则推进，以便规划出牌节奏。

#### Acceptance Criteria

1. WHEN 一个 Turn 的回合开始阶段启动，THE Rules_Engine SHALL 作为该阶段第 1 步将当前回合方的法力水晶上限增加 1，且在该上限已达到 10 时保持为 10 不再增加。
2. WHEN 当前回合方的法力水晶上限完成第 1 步处理，THE Rules_Engine SHALL 作为回合开始阶段第 2 步将该方可用法力值设为该方当前法力水晶上限。
3. WHEN 当前回合方可用法力值完成第 2 步重置，THE Rules_Engine SHALL 作为回合开始阶段第 3 步为当前回合方从 Draw_Pile 序列首位抽取 1 张 Card_Instance 至 Hand。
4. IF 回合开始阶段第 3 步抽牌时当前回合方 Draw_Pile 为空，THEN THE Rules_Engine SHALL 先将该方本局已发生疲劳次数增加 1，再对该方 Hero 造成等于增加后疲劳次数的伤害，使该方首次疲劳伤害为 1 点、其后每次疲劳伤害较上次增加 1 点，且该方 Hand 内容保持不变。
5. IF 回合开始阶段第 3 步抽牌时当前回合方 Hand 已有 10 张 Card_Instance，THEN THE Rules_Engine SHALL 将抽到的 Card_Instance 从 Draw_Pile 移出、不加入 Hand、移入该方 Graveyard，并产出一个卡牌被烧毁的 Game_Event。
6. WHEN 一个 Card_Instance 被打出且该操作已通过操作方校验、法力值校验与目标合法性校验，THE Rules_Engine SHALL 先从当前回合方可用法力值中扣除该卡牌的法力费用，再结算该卡牌效果。
7. IF 当前回合方可用法力值低于所选 Card_Instance 的法力费用，THEN THE Rules_Engine SHALL 拒绝该 Player_Action、保持 Game_State 不变（不扣除法力值、不移动任何 Card_Instance），并产出法力不足的拒绝原因。
8. IF 打出卡牌、随从攻击或使用英雄技能操作的提交方不是当前回合方，THEN THE Rules_Engine SHALL 拒绝该 Player_Action、保持 Game_State 不变，并产出操作方非当前回合方的拒绝原因。
9. WHEN 当前回合方提交结束回合操作，THE Rules_Engine SHALL 作为回合结束阶段第 1 步结算该方全部回合结束 Trigger。
10. WHEN 一个 Turn 的行动阶段自回合开始阶段全部步骤完成时刻起持续达到 75 秒，THE Rules_Engine SHALL 自动执行与当前回合方提交结束回合操作相同的回合结束阶段流程。
11. WHILE 一个 Turn 处于行动阶段，THE Game_Client SHALL 展示该回合剩余秒数，其取值为 0 至 75 之间的整数，刷新间隔不超过 1 秒，且在剩余时长归零后展示 0。
12. WHEN 回合归属切换，THE Rules_Engine SHALL 将回合计数增加 1。
13. WHEN 当前回合方的回合结束 Trigger 结算完成，THE Rules_Engine SHALL 作为回合结束阶段第 2 步将该方未使用的可用法力值清零，使未使用法力值不结转至下一个 Turn，随后将回合归属切换给另一方。
14. IF 一个打出卡牌、随从攻击、使用英雄技能或结束回合操作在其所属 Turn 的行动阶段剩余秒数已归零后到达，THEN THE Rules_Engine SHALL 拒绝该 Player_Action、保持 Game_State 不变，并产出该回合已结束的拒绝原因。

### Requirement 6: 随从放置与战斗规则

**User Story:** 作为玩家，我希望通过随从进行攻防交换，以便争夺战场优势并击败对手。

#### Acceptance Criteria

1. WHEN 一个 Minion 被打出且该方 Board 上 Minion 数量小于 7，THE Rules_Engine SHALL 按 Player_Action 携带的位置索引（取值范围为 0 至该方 Board 当前 Minion 数量的整数）将该 Card_Instance 插入该方 Board，并保持该方 Board 上其余 Minion 的相对左右顺序不变。
2. IF 打出 Minion 时该方 Board 已有 7 个 Minion，THEN THE Rules_Engine SHALL 拒绝该 Player_Action、产出战场已满的拒绝原因，并保持 Game_State 不变且不扣除法力值。
3. WHEN 一个 Minion 进入 Board，THE Rules_Engine SHALL 将该 Minion 标记为本回合不可攻击并将其本回合已攻击次数设为 0。
4. WHERE Minion 具有冲锋属性，WHEN 该 Minion 进入 Board，THE Rules_Engine SHALL 将该 Minion 标记为可攻击，使其在进入 Board 的同一回合内最多发起 1 次攻击。
5. WHEN 一个 Turn 开始，THE Rules_Engine SHALL 将当前回合方 Board 上全部 Minion 标记为可攻击、将其本回合已攻击次数重置为 0，并将该方本回合已使用 Hero_Power 次数重置为 0。
6. WHEN 一个 Minion 以对方 Board 上的一个 Minion 为目标发起攻击，THE Rules_Engine SHALL 在同一次结算中使目标受到等于攻击方结算前当前攻击力的伤害，并使攻击方受到等于目标结算前当前攻击力的伤害，且两侧伤害值均不小于 0。
7. WHEN 一个 Minion 完成一次攻击，THE Rules_Engine SHALL 将该 Minion 本回合已攻击次数增加 1，并在该次数达到 1 时将该 Minion 标记为本回合不可攻击。
8. IF 防守方 Board 上存在至少一个具有嘲讽属性的 Minion 且攻击操作的目标不是该类 Minion 之一，THEN THE Rules_Engine SHALL 拒绝该 Player_Action、产出必须优先攻击嘲讽随从的拒绝原因，并保持 Game_State 不变。
9. IF 攻击操作的攻击方当前攻击力小于等于 0、已被标记为本回合不可攻击、或本回合已攻击次数不小于 1，THEN THE Rules_Engine SHALL 拒绝该 Player_Action、产出该攻击方不可攻击的拒绝原因，并保持 Game_State 不变。
10. WHEN 一次伤害或效果结算完成后存在当前生命值小于等于 0 的 Minion，THE Rules_Engine SHALL 将该类 Minion 全部从 Board 移入 Graveyard，并按其进入 Board 的先后顺序依次结算各自的亡语效果。
11. WHEN 一个 Hero 受到 N 点伤害且该 Hero 护甲值大于 0，THE Rules_Engine SHALL 从护甲值中扣除 N 与护甲值之间的较小值并使护甲值不低于 0，再将 N 超出原护甲值的部分从该 Hero 当前生命值中扣除。
12. WHEN 当前回合方提交使用 Hero_Power 操作且该方本回合已使用 Hero_Power 次数为 0，THE Rules_Engine SHALL 结算该 Hero_Power 效果并将该方本回合已使用 Hero_Power 次数设为 1。
13. IF 打出 Minion 的 Player_Action 携带的位置索引小于 0 或大于该方 Board 当前 Minion 数量，THEN THE Rules_Engine SHALL 拒绝该 Player_Action、产出位置索引非法的拒绝原因，并保持 Game_State 不变且不扣除法力值。
14. IF 攻击操作的目标是攻击方所属 Player_Side 的 Minion 或 Hero，THEN THE Rules_Engine SHALL 拒绝该 Player_Action、产出攻击目标非法的拒绝原因，并保持 Game_State 不变。
15. IF 一个 Player_Side 在其 Turn 内本回合已使用 Hero_Power 次数不小于 1 时再次提交使用 Hero_Power 操作，THEN THE Rules_Engine SHALL 拒绝该 Player_Action、产出本回合英雄技能已使用的拒绝原因，并保持 Game_State 不变且不扣除法力值。

### Requirement 7: 卡牌效果结算

**User Story:** 作为玩家，我希望卡牌效果按可预期的顺序结算，以便理解复杂连锁的结果。

#### Acceptance Criteria

1. THE Effect_Resolver SHALL 支持造成伤害、恢复生命、抽牌、召唤随从、修改属性、摧毁目标、施加状态属性与生成卡牌八类效果原语，其中造成伤害值与恢复生命值取 1 至 99 的整数、抽牌数量与召唤随从数量取 1 至 10 的整数、修改属性的作用对象为当前攻击力与当前生命值且修改量取 -99 至 99 的整数、可施加的状态属性取嘲讽与冲锋之一。
2. THE Effect_Resolver SHALL 支持战吼、亡语、回合开始、回合结束与受到伤害五类 Trigger 时机，且每个 Trigger 在同一个 Game_Event 上最多激活一次。
3. WHEN 一个需要指定目标的 Card_Instance 被打出，THE Rules_Engine SHALL 在扣除法力值与结算任何效果原语之前，校验所选目标属于该 Card_Definition 声明的合法目标集合。
4. IF 所选目标不属于该 Card_Definition 声明的合法目标集合，THEN THE Rules_Engine SHALL 拒绝该 Player_Action、产出目标非法的拒绝原因、不扣除法力值、将该 Card_Instance 保留在 Hand 中，并保持 Game_State 与该操作提交前完全一致。
5. IF 一个需要指定目标的 Card_Instance 被打出时其合法目标集合为空，THEN THE Rules_Engine SHALL 接受该 Player_Action、扣除该卡牌的法力费用、仅结算该卡牌中不需要指定目标的效果原语，并产出一个目标效果因无合法目标而被跳过的 Game_Event。
6. IF 一个效果原语开始结算时其所选目标已不在该目标被选定时所处的区域中，THEN THE Effect_Resolver SHALL 跳过该效果原语对该目标的结算，继续结算该卡牌的其余效果原语，并产出一个目标已失效的 Game_Event。
7. WHEN 一个效果原语的结算过程中激活了 Trigger，THE Effect_Resolver SHALL 在当前效果原语结算完成后，再按被激活 Trigger 的激活先后顺序逐个结算。
8. WHEN 多个 Trigger 在同一 Game_Event 上被激活，THE Effect_Resolver SHALL 按各 Trigger 所属 Card_Instance 进入其当前所在区域的先后顺序结算，并对在同一次结算中进入同一区域的多个 Card_Instance 按其在该区域中的位置索引由小到大结算。
9. WHEN Trigger 连锁的结算深度达到 20 层，THE Effect_Resolver SHALL 停止结算该连锁中尚未开始结算的 Trigger、保留已完成结算的效果所产生的全部状态变更、产出一个标识该连锁被截断的 Game_Event，并将控制权交回 Rules_Engine。
10. IF 一个召唤随从效果原语开始结算时该 Player_Side 的 Board 已有 7 个 Minion，THEN THE Effect_Resolver SHALL 跳过该次召唤并产出一个召唤因战场已满被跳过的 Game_Event。
11. IF 一个抽牌效果原语开始结算时该 Player_Side 的 Hand 已有 10 张卡牌，THEN THE Effect_Resolver SHALL 将抽到的 Card_Instance 移入该方 Graveyard 并产出一个卡牌被烧毁的 Game_Event。
12. WHEN Effect_Resolver 完成一次结算，THE Rules_Engine SHALL 反复执行「将当前生命值小于等于 0 的 Card_Instance 从 Board 移入 Graveyard 并结算其亡语效果」，直至 Game_State 中不存在当前生命值小于等于 0 的 Card_Instance，然后才接受下一个 Player_Action。
13. THE Rules_Engine SHALL 使每个对外产出的 Game_State 满足以下不变量：双方 Board 的 Minion 数量各不超过 7、双方 Hand 的卡牌数量各不超过 10、双方可用法力值不超过各自法力水晶上限、每个 Card_Instance 恰好存在于 Hand、Board、Draw_Pile、Graveyard 四个区域中的一个，且不存在当前生命值小于等于 0 的 Card_Instance。

### Requirement 8: 胜负判定与对局结束

**User Story:** 作为玩家，我希望对局在满足条件时明确结束，以便得到结果反馈。

#### Acceptance Criteria

1. WHEN Effect_Resolver 完成一次结算且该结算完成时恰好一个 Player_Side 的 Hero 当前生命值降至 0 或以下，THE Rules_Engine SHALL 将该 Player_Side 判定为败方、将另一个 Player_Side 判定为胜方，并将该 Match 状态置为已结束。
2. IF Effect_Resolver 完成一次结算且该结算完成时双方 Player_Side 的 Hero 当前生命值均降至 0 或以下，THEN THE Rules_Engine SHALL 将该 Match 判定为平局且双方均不判定为胜方，并将该 Match 状态置为已结束。
3. WHEN 一个 Player_Side 在该 Match 状态为进行中时提交投降操作，THE Rules_Engine SHALL 接受该操作而不论该方是否为当前回合方，将该方判定为败方、将另一方判定为胜方，并将该 Match 状态置为已结束。
4. WHEN 一个 Match 状态被置为已结束，THE Game_Server SHALL 在 3 秒内向双方 Game_Client 各发送一份结算数据，该结算数据包含接收方的对局结果（胜、负、平局之一）、结束原因（一方 Hero 生命值降至 0 或以下、双方 Hero 生命值同时降至 0 或以下、投降、断线重连计时结束未重连之一）、Match 结束时的回合计数，以及从 Match 开始到结束的对局时长（以秒为单位，取整到 1 秒）。
5. WHEN Game_Server 收齐双方 Game_Client 对结算数据的接收确认，或发送结算数据后经过 30 秒仍未收齐双方接收确认，THE Game_Server SHALL 释放该 Match 占用的会话资源。
6. WHEN Game_Client 收到结算数据，THE UI_Shell SHALL 在 2 秒内展示结算界面，该界面展示本方对局结果、结束原因、回合计数与对局时长，并提供返回主菜单与再来一局两个操作入口。
7. IF Game_Server 在一个 Match 状态被置为已结束之后收到针对该 Match 的 Player_Action，THEN THE Game_Server SHALL 拒绝该操作、向提交方返回对局已结束的拒绝原因，并保持该 Match 的胜负结果与结算数据不变。
8. THE Rules_Engine SHALL 对每个 Match 最多产出一次对局结束判定，且在该判定产出后不再变更该 Match 的胜负结果。
9. WHEN 玩家在结算界面提交再来一局操作，THE UI_Shell SHALL 以上一局所用 Deck 与上一局的对战方式（在线匹配或与 AI_Opponent 对战）发起新的 Match 流程。

### Requirement 9: 在线匹配

**User Story:** 作为玩家，我希望快速匹配到真人对手，以便进行联网对战。

#### Acceptance Criteria

1. WHEN 玩家选择一个满足 Requirement 3 合法性约束且非未完成状态的 Deck 并提交开始匹配操作，THE Matchmaking_Service SHALL 创建一个记录该账号、所选 Deck 与加入时刻的匹配队列条目，并在 2 秒内向该玩家 Game_Client 返回已入队确认。
2. WHILE 玩家处于匹配队列中，THE UI_Shell SHALL 以 1 秒为刷新间隔展示已等待秒数（与服务端记录的加入时刻之差不超过 1 秒）并持续提供取消匹配操作入口。
3. WHEN 匹配队列中同时存在两个及以上未被配对的队列条目，THE Matchmaking_Service SHALL 在 2 秒内将加入时刻最早的两个条目配对为一个 Match；若两个条目的加入时刻相同，则以条目创建顺序在前者优先。
4. WHEN 两名玩家被配对，THE Game_Server SHALL 创建该 Match 的权威 Rules_Engine 实例，并在配对发生后 5 秒内向双方 Game_Client 下发同一个对局会话标识。
5. WHEN 处于匹配队列中的玩家提交取消匹配操作或转为 AI 对战操作，THE Matchmaking_Service SHALL 删除该玩家的匹配队列条目、使其不再参与后续配对，并在 2 秒内向该玩家 Game_Client 返回已取消确认。
6. IF 玩家在匹配队列中等待达到 60 秒仍未被配对，THEN THE UI_Shell SHALL 展示继续等待与转为 AI 对战两个操作入口，且在玩家作出选择前保留该玩家的匹配队列条目及其已等待秒数。
7. IF 一名已被配对的玩家在收到对局会话标识后 15 秒内未提交确认进入 Match，THEN THE Matchmaking_Service SHALL 取消该次配对、删除未确认玩家的匹配队列条目并向其 Game_Client 返回配对超时提示，同时以原加入时刻将另一名玩家重新置于匹配队列队首。
8. THE Matchmaking_Service SHALL 使同一账号在任意时刻最多存在于一个匹配队列条目中。
9. IF 玩家提交开始匹配操作时所选 Deck 不满足 Requirement 3 的合法性约束或处于未完成状态，THEN THE Matchmaking_Service SHALL 拒绝该请求、不创建匹配队列条目，并向该玩家 Game_Client 返回说明该套牌不可用于匹配的失败响应。
10. IF 一个已存在匹配队列条目的账号再次提交开始匹配操作，THEN THE Matchmaking_Service SHALL 拒绝该请求、保留原有匹配队列条目及其已等待秒数，并返回说明该账号已在匹配队列中的失败响应。
11. IF Game_Server 未能在配对发生后 5 秒内创建该 Match 的权威 Rules_Engine 实例，THEN THE Matchmaking_Service SHALL 取消该次配对、向双方 Game_Client 返回对局创建失败提示，并以各自原加入时刻将双方重新加入匹配队列。

### Requirement 10: 服务端权威联网对局

**User Story:** 作为玩家，我希望对局结果由服务端裁定，以便对局公平且不受作弊影响。

#### Acceptance Criteria

1. THE Game_Server SHALL 为每个进行中的 Match 维护唯一权威 Game_State，并以该权威 Game_State 作为该 Match 全部规则判定与胜负判定的唯一依据，忽略 Game_Client 提交的任何 Game_State 字段值与规则判定结果。
2. WHEN Game_Server 收到一个 Player_Action，THE Game_Server SHALL 按同一 Match 内的到达顺序逐个交由权威 Rules_Engine 判定该操作合法性，仅在判定为合法时更新权威 Game_State，并在本次更新完成后才处理该 Match 的下一个 Player_Action。
3. IF Game_Server 收到的 Player_Action 被判定为非法，THEN THE Game_Server SHALL 拒绝该操作、向提交方返回标识被违反规则的拒绝原因，并使权威 Game_State 的全部字段值（含双方可用法力值、各区域内容、Minion 可攻击标记与本回合 Hero_Power 已使用次数）保持与判定前完全相同。
4. IF Game_Server 收到的 Player_Action 的提交方不是权威 Game_State 中记录的当前回合方，THEN THE Game_Server SHALL 在交由 Rules_Engine 判定前拒绝该操作、向提交方返回非当前回合方的拒绝原因，并保持权威 Game_State 不变。
5. WHEN 权威 Game_State 发生变更，THE Game_Server SHALL 向双方 Game_Client 下发对应的 Game_Event 序列，且该序列中每个 Game_Event 携带在该 Match 内从 1 开始、单调递增且连续的序号，序号顺序与权威 Rules_Engine 的产出顺序一致。
6. THE Game_Server SHALL 在下发给某个 Player_Side 的 Game_Event 中隐去对方 Hand 与双方 Draw_Pile 中 Card_Instance 的卡牌身份信息（卡牌 ID、名称、法力费用与属性值），并保留对方 Hand 的卡牌张数与双方 Draw_Pile 的剩余张数。
7. WHEN Game_Client 收到序号等于本地已应用最大序号加 1 的 Game_Event 序列，THE Game_Client SHALL 按序号升序播放表现，并在播放完成后使本地 Game_State 副本的全部可见字段值与该序列应用后的权威 Game_State 相等。
8. IF Game_Client 收到的 Game_Event 序号不等于本地已应用最大序号加 1，或应用该 Game_Event 后本地 Game_State 副本与该事件描述的结果不一致，THEN THE Game_Client SHALL 暂停播放表现、向 Game_Server 请求完整 Game_State 快照，并在以该快照覆盖本地副本后恢复播放。
9. WHEN 玩家在客户端提交一次操作，THE Game_Client SHALL 将该操作对应的界面元素置为等待状态，并在收到 Game_Server 对该操作的确认或拒绝前拒绝该界面元素上的重复提交。
10. THE Game_Server SHALL 在同时承载 100 个进行中 Match 的条件下，使从收到 Player_Action 到发出对应 Game_Event 的服务端处理时长在第 95 百分位不超过 200 毫秒且单次不超过 1000 毫秒，该时长不含网络传输时长。
11. IF Game_Client 在提交一次操作后 5 秒内未收到 Game_Server 对该操作的确认或拒绝，THEN THE Game_Client SHALL 解除该操作对应界面元素的等待状态、展示该操作未被服务端确认的提示，并允许玩家重新提交该操作。
12. IF Game_Server 收到与已处理过的 Player_Action 具有相同提交方与相同操作序号的重复提交，THEN THE Game_Server SHALL 不再次更新权威 Game_State，并向提交方返回与首次处理该操作相同的结果。
13. IF Game_Client 连续 3 次请求完整 Game_State 快照均在 5 秒内未收到响应，THEN THE Game_Client SHALL 停止播放表现并展示与服务端状态同步失败的提示。

### Requirement 11: 断线与重连处理

**User Story:** 作为玩家，我希望在网络中断后能回到进行中的对局，以便不因短暂断网而失去对局。

#### Acceptance Criteria

1. WHEN Game_Server 连续 10 秒未收到某个 Player_Side 的 Game_Client 心跳消息，THE Game_Server SHALL 将该 Player_Side 标记为断线状态、保持该 Match 的权威 Game_State 不变，并为该 Player_Side 启动一个 90 秒的重连计时；同一 Player_Side 在同一 Match 内每次进入断线状态均重新启动一个 90 秒的重连计时。
2. WHILE 一个 Player_Side 处于断线状态且其重连计时未结束，THE Game_Server SHALL 在该方成为当前回合方后 3 秒内自动为该方执行结束回合操作，并拒绝来自该 Player_Side 原连接的任何 Player_Action。
3. WHILE 一个 Player_Side 处于断线状态且其重连计时未结束，THE UI_Shell SHALL 向在线的另一方展示对手断线提示与重连剩余秒数，该剩余秒数以 1 秒为刷新间隔从 90 递减至 0。
4. WHEN Game_Server 收到某个断线 Player_Side 携带有效 Session_Token 且指向同一 Match 的重连请求，THE Game_Server SHALL 停止该方重连计时、清除该方断线标记、在 3 秒内向该 Game_Client 下发遵循 Requirement 10 隐藏信息规则的完整 Game_State 快照，并恢复该玩家对该 Match 的操作权限。
5. IF 一个 Player_Side 的 90 秒重连计时结束且该方仍未完成重连，THEN THE Game_Server SHALL 将该方判定为败方、将另一方判定为胜方、结束该 Match，并向在线一方下发对局结束结果。
6. IF 重连请求携带的 Session_Token 已失效或与该 Match 的任一 Player_Side 不匹配，THEN THE Game_Server SHALL 拒绝该次重连、保持该方重连计时继续运行且权威 Game_State 不变，并向 Game_Client 返回指示需要重新登录的响应。
7. WHEN Game_Client 检测到与 Game_Server 的连接中断，THE Game_Client SHALL 展示重连中提示与已重试次数，并在中断后 90 秒内重复发起重连尝试，首次尝试立即发起，后续两次尝试的间隔不超过 5 秒。
8. IF Game_Client 在断线后 90 秒内的全部重连尝试均未成功，THEN THE Game_Client SHALL 停止重连尝试、丢弃本地 Game_State 副本，并展示对局已结束提示与返回主界面入口。
9. WHEN 玩家重新登录成功且 Game_Server 报告该账号存在进行中 Match，THE UI_Shell SHALL 在主界面展示返回对局入口并展示该 Match 的重连剩余秒数。
10. WHEN 玩家提交返回对局操作，THE Game_Client SHALL 携带当前 Session_Token 向 Game_Server 发起重连请求，并在收到完整 Game_State 快照后进入对局界面。
11. IF 同一 Match 的两个 Player_Side 均处于断线状态且两方重连计时均已结束，THEN THE Game_Server SHALL 结束该 Match、判定该 Match 无胜方，并释放该 Match 的权威 Game_State。

### Requirement 12: AI 对手

**User Story:** 作为玩家，我希望与 AI 对手对战，以便在离线或匹配等待时练习。

#### Acceptance Criteria

1. WHEN 玩家在套牌选择界面选择一个合法 Deck 与一个 AI_Difficulty 并提交开始 AI 对战操作，THE Game_Client SHALL 在 3 秒内创建一个本地 Rules_Engine 实例，并以所选 Deck 作为玩家 Player_Side 的 Deck、以持有一个合法 Deck 的 AI_Opponent 作为另一个 Player_Side 开始 Match。
2. THE AI_Opponent SHALL 仅通过与人类玩家相同的 Player_Action 接口提交打出卡牌、随从攻击、使用英雄技能与结束回合四种操作，且每个操作由同一 Rules_Engine 实例按与人类玩家相同的规则判定合法性。
3. THE AI_Opponent SHALL 仅依据下发给自身 Player_Side 的可见信息进行决策，可见信息限于自身 Hand、双方 Hero 生命值与护甲值、双方 Board、双方 Draw_Pile 剩余张数、双方 Graveyard、双方法力状态与回合计数，并 SHALL 将人类玩家 Hand 中卡牌的身份与双方 Draw_Pile 的卡牌顺序排除在决策输入之外。
4. WHEN AI_Opponent 的回合进入行动阶段，THE AI_Opponent SHALL 在 8 秒内提交至少一个 Player_Action，该 8 秒不计入第 5 条规定的表现延迟。
5. WHEN AI_Opponent 提交一个 Player_Action，THE Game_Client SHALL 在该操作提交前与提交后各插入一段 0.5 秒至 1.5 秒的表现延迟，且该延迟不计入第 4 条的 8 秒决策时限与第 8 条的 3 秒计算时限。
6. WHERE AI_Difficulty 为 Easy，THE AI_Opponent SHALL 从 Rules_Engine 判定的当前合法操作集合中按均匀分布随机选择一个操作。
7. WHERE AI_Difficulty 为 Normal，THE AI_Opponent SHALL 依据单步评分函数选择评分最高的操作，评分函数计入双方 Hero 生命值、双方 Board 随从攻击力与生命值总和、以及本方剩余可用法力值，并在存在多个最高评分操作时选择合法操作集合中序号最小的操作，使相同 Game_State 下的决策结果可复现。
8. WHERE AI_Difficulty 为 Hard，THE AI_Opponent SHALL 依据对本方回合内操作序列的搜索结果选择评分最高的操作序列，搜索采用与 Normal 相同的评分函数，且单回合决策计算时长不超过 3 秒。
9. IF AI_Opponent 提交的 Player_Action 被 Rules_Engine 判定为非法，THEN THE AI_Opponent SHALL 将该操作从当前合法操作集合中移除后重新选择一个操作，同一回合内重新选择次数上限为 10 次，且当前 Game_State 保持不变。
10. IF AI_Opponent 的当前合法操作集合中除结束回合外不存在其他可选操作，THEN THE AI_Opponent SHALL 提交结束回合操作。
11. THE AI_Opponent SHALL 使 100 局 Easy 难度 AI_Opponent 自对局中不少于 95 局在回合计数达到 100 之前由 Rules_Engine 判定出胜方、败方或平局而结束，且过程中不出现未处理异常与决策超时。
12. WHERE AI_Difficulty 为 Hard，IF 3 秒计算时长耗尽时操作序列搜索尚未完成，THEN THE AI_Opponent SHALL 提交已搜索完成部分中评分最高的操作序列的首个操作。
13. IF AI_Opponent 在其回合行动阶段开始后 8 秒内未提交任何被 Rules_Engine 接受的 Player_Action，THEN THE Game_Client SHALL 代表 AI_Opponent 提交结束回合操作，并保留提交前的 Game_State 不做其他变更。
14. WHILE Game_Client 与 Game_Server 的连接不可用，THE Game_Client SHALL 允许玩家使用本地已缓存的合法 Deck 开始并完成 AI 对战 Match。

### Requirement 13: 账号与登录

**User Story:** 作为玩家，我希望使用账号登录，以便我的收藏与套牌在不同设备上保持一致。

#### Acceptance Criteria

1. WHEN 玩家提交长度为 3 至 16 个字符的账号标识与长度为 8 至 64 个字符的凭据进行注册，且该账号标识未被占用，THE Account_Service SHALL 创建账号记录、以加盐哈希形式存储凭据，并在 3 秒内返回注册成功的响应。
2. IF 提交注册的账号标识已存在，THEN THE Account_Service SHALL 拒绝该次注册、不创建新账号记录、不修改已存在账号的任何数据，并返回账号标识已被占用的响应。
3. IF 提交注册的账号标识长度不在 3 至 16 个字符范围内，或凭据长度不在 8 至 64 个字符范围内，THEN THE Account_Service SHALL 拒绝该次注册、不创建账号记录，并返回指明未通过的长度约束项的响应。
4. WHEN 玩家提交与已存储加盐哈希匹配的账号标识与凭据进行登录，THE Account_Service SHALL 在 3 秒内签发一个自签发时刻起有效期为 24 小时的 Session_Token，并将该账号标识的连续登录失败计数重置为 0。
5. IF 玩家提交的账号标识不存在或凭据与已存储加盐哈希不匹配，THEN THE Account_Service SHALL 拒绝该次登录、不签发 Session_Token，并返回不区分账号标识错误与凭据错误的统一失败响应。
6. IF 同一账号标识在 5 分钟内累计出现 10 次登录失败，THEN THE Account_Service SHALL 在首次触发后的 5 分钟内拒绝该账号标识的全部登录请求、即使凭据正确也不签发 Session_Token，并返回指示账号已被临时锁定及剩余锁定秒数的响应。
7. WHEN 账号标识的 5 分钟锁定时长结束，THE Account_Service SHALL 将该账号标识的连续登录失败计数重置为 0 并重新受理其登录请求。
8. WHEN Account_Service 为某账号签发新的 Session_Token，THE Account_Service SHALL 立即使该账号此前签发且尚未过期的全部 Session_Token 失效，使每个账号在任一时刻最多存在 1 个有效 Session_Token。
9. WHEN 玩家登录成功，THE Account_Service SHALL 向 Game_Client 下发该账号服务端已持久化的 Collection 与全部已保存 Deck，且下发内容与该账号上一次成功持久化的结果完全一致。
10. WHEN Game_Client 向 Game_Server 或 Matchmaking_Service 发起任一请求，THE Game_Client SHALL 在该请求中携带当前有效的 Session_Token。
11. IF 请求携带的 Session_Token 已超过 24 小时有效期、已被后续登录使其失效或无法通过服务端校验，THEN THE Game_Server 与 THE Matchmaking_Service SHALL 拒绝该请求、不执行该请求所述的任何状态变更，并返回需要重新登录的响应。
12. THE Account_Service SHALL 对注册请求、登录请求与 Session_Token 校验请求的全部客户端与服务端通信使用传输层加密。
13. IF 注册请求、登录请求或 Session_Token 校验请求未经过传输层加密到达，THEN THE Account_Service SHALL 拒绝该请求且不处理其中携带的账号标识与凭据。

### Requirement 14: 界面流程

**User Story:** 作为玩家，我希望界面流程清晰，以便顺畅地从启动进入对战。

#### Acceptance Criteria

1. WHEN Game_Client 启动，THE UI_Shell SHALL 在 5 秒内展示登录界面，且该界面包含账号标识输入框、凭据输入框与提交登录入口三个元素。
2. WHEN 玩家登录成功，THE UI_Shell SHALL 在 2 秒内展示主菜单界面，且该界面包含在线匹配、AI 对战、收藏、套牌构建与设置五个可点击入口。
3. WHEN 玩家选择在线匹配或 AI 对战入口，THE UI_Shell SHALL 展示套牌选择界面，将当前账号全部已保存 Deck 逐条列出，仅将合法 Deck 置为可选状态，并将未完成状态 Deck 与不满足合法性约束的 Deck 置为不可选状态且对每个不可选 Deck 展示说明不可选原因的提示文本。
4. WHEN 一个 Match 开始，THE UI_Shell SHALL 在 3 秒内展示对局界面，且该界面同时包含以下全部元素：双方 Hero 的当前生命值与护甲值、双方 Board 上每个 Minion 的当前攻击力与当前生命值、本方 Hand 中全部 Card_Instance、对方 Hand 的卡牌张数、双方 Draw_Pile 各自的剩余张数、本方可用法力值与法力水晶上限、以及当前回合剩余秒数，其中回合剩余秒数以向下取整的整秒显示且刷新频率不低于每秒 1 次。
5. WHEN 玩家在对局界面选中一张 Hand 中的 Card_Instance，THE UI_Shell SHALL 在 100 毫秒内高亮该卡牌的合法目标与合法放置位置，且被高亮的集合与 Rules_Engine 判定的合法目标与合法放置位置集合完全相等，非合法目标与非合法放置位置均不被高亮。
6. IF 玩家选中的 Card_Instance 的法力费用高于本方可用法力值，THEN THE UI_Shell SHALL 将该卡牌置为与可打出卡牌在视觉上可区分的不可打出状态、不高亮任何目标或放置位置，并拒绝就该卡牌提交打出卡牌 Player_Action。
7. WHEN 一个 Game_Event 序列被播放完毕且当前回合归属为本方，THE UI_Shell SHALL 在 200 毫秒内将本方当前合法操作对应的界面元素恢复为可交互状态。
8. WHEN 玩家在对局界面提交投降操作，THE UI_Shell SHALL 展示包含确认与取消两个操作入口的二次确认对话框，仅在玩家选择确认后提交投降 Player_Action，并在玩家选择取消后关闭该对话框、不提交任何 Player_Action 且保持对局界面处于操作前的可交互状态。
9. THE UI_Shell SHALL 在 1920x1080 与 1280x720 两种分辨率下使全部交互元素完整位于屏幕可见区域内、相互之间无遮挡重叠，且每个交互元素的可点击区域不小于 44x44 逻辑像素。
10. THE UI_Shell SHALL 为每个可交互元素提供长度为 1 至 60 个字符的非空文本标签或非空无障碍名称。
11. WHILE 一个 Game_Event 序列处于播放中，THE UI_Shell SHALL 将本方全部操作提交元素置为不可交互状态并展示播放进行中的指示元素。
12. IF 玩家进入套牌选择界面时当前账号不存在任何合法 Deck，THEN THE UI_Shell SHALL 将开始匹配与开始 AI 对战两个操作入口置为不可交互状态、展示说明缺少合法 Deck 原因的提示文本，并提供前往套牌构建界面的入口。
13. IF 玩家提交的登录请求被拒绝，THEN THE UI_Shell SHALL 保持展示登录界面、展示说明登录失败的提示文本、保留已输入的账号标识内容并清空凭据输入框内容。

### Requirement 15: 对局日志与问题排查

**User Story:** 作为开发者，我希望获得可复现的对局记录，以便定位规则与同步问题。

#### Acceptance Criteria

1. WHEN 一个 Match 开始，THE Game_Server SHALL 为该 Match 创建一条对局日志，并在其中记录该 Match 的唯一标识、开始时间、随机种子、双方 Player_Side 标识、双方 Deck 的完整卡牌列表与先后手归属。
2. WHEN Game_Server 判定一个 Player_Action 为合法操作，THE Game_Server SHALL 将该操作的类型、操作参数、提交方 Player_Side 与自 1 起单调递增的操作序号追加到该 Match 的对局日志中。
3. WHEN Rules_Engine 产出 Game_Event，THE Game_Server SHALL 在 1 秒内将该事件按产出顺序追加到该 Match 的对局日志中，追加内容包含自 1 起单调递增的事件序号、事件类型、事件数据与触发该事件的操作序号，且不隐去任一 Player_Side 的隐藏信息。
4. WHEN 一个 Match 结束，THE Game_Server SHALL 在 10 秒内将该 Match 的对局日志持久化，并自持久化完成时刻起保留 7 天，保留期结束后删除该日志。
5. IF 对局日志持久化失败，THEN THE Game_Server SHALL 以每次间隔不超过 5 秒的方式最多重试 3 次，且在 3 次重试后仍失败时记录一条包含该 Match 唯一标识与失败原因的错误记录，并不阻塞该 Match 结算数据向双方 Game_Client 的下发。
6. WHEN 一个对局日志被提交给 Rules_Engine 进行重放，THE Rules_Engine SHALL 依据该日志记录的随机种子、双方 Deck、先后手归属与操作序号顺序重新执行全部 Player_Action，并产出与该日志记录逐条一致的 Game_State 序列与 Game_Event 序列。
7. IF 重放产出的 Game_State 序列或 Game_Event 序列与对局日志记录存在差异，THEN THE Rules_Engine SHALL 终止本次重放并返回首个出现差异的事件序号，以及该序号处日志记录值与重放产出值的对照。
8. IF Rules_Engine 在处理 Player_Action 时抛出未预期异常，THEN THE Game_Server SHALL 将该异常信息、该 Match 当前 Game_State 快照与最后一个已记录的事件序号写入该 Match 的对局日志，将该日志标记为异常终止并按第 4 条持久化，结束该 Match 且不影响同一 Game_Server 上其他 Match 的进行，并在 3 秒内向双方 Game_Client 返回指示对局因服务端错误终止的响应。
