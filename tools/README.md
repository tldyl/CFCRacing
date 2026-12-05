# 赛后随机轨迹比对

`compare-race-trace.ps1` 用来回答竞速判定里最实际的一个问题：

> 两名选手在同一决策点上，随机序列是不是真的相同？

mod 会在每局游戏里把每个关键随机派生点记下来（`purpose` + `scope` + `ordinals` → `seed`），
本脚本把两份轨迹按决策点配对，直接告诉你有没有分叉、分叉从哪一条开始。

---

## 一、前置条件

比对有意义的前提是「同种子、同环境」。缺任何一项，结果都不可比：

| 条件 | 怎么保证 |
|---|---|
| 同一个种子 | 开局输入同一个种子字符串 |
| 同一个游戏版本 | 两份轨迹文件头里的 `build` 必须一致 |
| 同一套 mod | 同上（`build` 里带 mod 版本；环境快照里还有 mod 列表） |
| 都开了「记录随机轨迹」 | mod 设置页 → 通用 → 记录随机轨迹（默认开） |
| 建议开「本局开放全部内容」 | 否则两人解锁进度不同，内容池不同，同种子也会出不同结果 |

> 第二条和第四条在 mod 里已经有校验：开局会写环境快照，读档时若环境变了会在日志里
> 报 `运行环境与开局时不一致`。看到这条就别拿这局的结果去和对手比。

## 二、轨迹文件在哪

启用记录的单人局在开局、保存、结束和离开时写入同一个文件：

```
race_trace_<开局时间戳>_<GUID>.json
```

它和 `race_mod_sl_save.json` 在同一个 profile 目录。不确定位置时，直接在资源管理器里
搜 `race_trace_*.json`，或者看游戏日志里的这一行：

```
[CFCRacingMod] 随机轨迹已写入 race_trace_20260101_120000_123_0123456789abcdef0123456789abcdef.json
```

读档使用存档里的轨迹标识，重新从磁盘校验 key、种子、版本、连续序号和 20000 条上限后才继续记录。缺失或无效的文件不会被创建、覆盖或改名。多人和回放不记录。

开局关闭记录不会生成文件，中途开启只对下一局生效。中途关闭或关闭状态下读档，会把已验证的轨迹 JSON 标为 `truncated: true`，保留已有前缀并停止追加。即使载入关闭前的旧存档，也不能继续拼接。只交付 JSON 文件就能保留不完整标记，比对脚本会将它判为 `INCONCLUSIVE_TRUNCATED`。对局结束时立即解绑，结算界面修改设置不会改动已完成的轨迹。轨迹直接保存到本机 profile 目录，不注册为 RitsuLib 的云同步槽。

中断标记写入失败会记录警告，并在后续保存、离开或读档时重试。等待重试期间不能继续追加该轨迹。若写入成功前关闭进程，中断标记可能尚未落盘。

文件结构（供排查用）：

```jsonc
{
  "seed": "ABCDEF",              // run 种子
  "startTime": "20260101_120000_123_0123456789abcdef0123456789abcdef",
  "build": "<游戏程序集SHA256>/<mod版本>",
  "truncated": false,            // true 表示超过 20000 条或中途关闭记录，只有不完整前缀
  "entries": [
    {
      "seq": 0,
      "act": 0, "floor": 6, "room": "Monster",
      "purpose": "card.reward",  // 哪个随机用途
      "scope": "Monster|1",      // 第几场普通战斗（作用域）
      "ordinals": "0",           // 该作用域内第几次
      "seed": "0x0123456789ABCDEF"
    }
  ]
}
```

`seed` 是由 `(run seed, purpose, scope, ordinals)` 确定性派生出来的。
所以只要决策点相同，`seed` 必然相同；**seed 不同就一定有问题**。

## 三、快速开始

```powershell
# 1) 明确指定两份
.\tools\compare-race-trace.ps1 .\race_trace_A.json .\race_trace_B.json

# 2) 给一个目录，自动取最新的两份（赛场最常用）
.\tools\compare-race-trace.ps1 'C:\path\to\profile'

# 3) 只看某个随机用途（例如卡牌奖励）
.\tools\compare-race-trace.ps1 A.json B.json -Purpose card.reward

# 4) 严格模式：只在一方出现的条目也算失败
.\tools\compare-race-trace.ps1 A.json B.json -Strict

# 5) 机器可读输出（便于批量/二次处理）
.\tools\compare-race-trace.ps1 A.json B.json -Json
```

脚本只读文件、不联网、不改存档。退出码：

| 退出码 | 含义 |
|---|---|
| `0` | 通过（`PASS` 或 `PASS_WITH_ROUTE_DIFF`） |
| `1` | 不通过，包括输入无效、不可比、证据不足或条目不一致 |

## 四、输出怎么读

脚本给出以下判定：

| 判定 | 含义 | 处置 |
|---|---|---|
| `PASS` | 参与比较的已记录条目全部配对，且 `seed` 一致 | 仅说明这些记录一致，不证明完整对局相同 |
| `PASS_WITH_ROUTE_DIFF` | 至少有一条配对记录，配对条目的 seed 一致，但有单侧条目 | 另行确认是路线还是记录差异 |
| `FAIL_SEED_MISMATCH` | `(scope, ordinals)` 相同，但 `seed` 不同 | **需要排查**，见下 |
| `FAIL_STRICT_MISSING` | 只在 `-Strict` 下出现，等价于把"只在一方"当失败 | 你主动要求的严格口径 |
| `INVALID_TRACE` | JSON、必需元数据或条目字段无效 | 查看 `reason`，重新获取有效轨迹 |
| `INCOMPATIBLE_TRACE` | 文件头的 run seed 或 build 不同 | 统一种子和环境后再比较 |
| `INCONCLUSIVE_TRUNCATED` | `truncated=true`，或含旧版裁短的 Seedline 地址 | 证据不完整，不能判定通过 |
| `INCONCLUSIVE_NO_COMPARABLE_ENTRIES` | 没有可配对条目，包括空轨迹或 purpose 过滤后无交集 | 获取有交集的记录后再比较 |

输入无效或不可比时，JSON 只输出 `verdict` 和 `reason`，不可比时列出不同的字段及双方值。
截断判定优先于条目差异，`reason` 说明是轨迹不完整还是旧版地址截断，仍输出已记录的差异供排查。
配对和 `-Purpose` 过滤区分大小写；重复键按该键在各自文件中的出现顺序配对。
`-Purpose` 不会绕过整份文件的元数据和完整性检查。
Seedline 的部分高频用途只保留样本，即使 `truncated=false` 也不代表记录了完整对局。

典型输出：

```
=== 结果 ===
一致条目      : 5
seed 不一致   : 1
仅左侧有      : 0
仅右侧有      : 0

--- SEED_MISMATCH（同一决策点种子不同，需要排查）---
[card.reward] scope=Monster|1 ordinals=0
     左 0xFFFFFFFFFFFFFFFF   右 0x1234567890ABCDEF
```

读法：第 2 场普通战斗（`Monster|1`）的**第 1 组**卡牌奖励（`ordinals=0`）种子就不同了。
`scope=Monster|1` 里的 1 是「第几场普通战斗」（战斗结束后计数器 +1），与楼层、路线无关。

### 不通过时的排查顺序

1. **`INCOMPATIBLE_TRACE`**：按 `reason` 中的双方值检查 run seed 和 build，先统一种子和环境。
2. **`INCONCLUSIVE_TRUNCATED`**：条目达到上限、记录中途关闭，或含旧版裁短地址，需要重新获取完整记录。
3. **`FAIL_SEED_MISMATCH`**：文件头一致不代表所有环境都相同，结合 mod 列表和第一个分叉点的 purpose 排查：
   - `card.reward` / `card.event` / `relic.rarity` / `potion.*` → 奖励生成路径。
   - `combat.*`（`Shuffle`、`MonsterAi`、`CombatTargets`…）→ 战斗作用域或战斗内通道。
   - `encounter.monsters` → 遭遇战怪物构成。

## 五、常见误判

| 现象 | 是不是问题 |
|---|---|
| 两份文件条目数不同 | 可能是路线差异，也可能是记录不完整，需核实 |
| `floor` 不同 | 不是。脚本不比较 `floor`，它只用来人工定位 |
| 某个 purpose 只在一方出现 | 可能是路线或记录差异，需核实；要求所有条目配对请用 `-Strict` |
| `card.event` 只有一方有 | 可能只有一方进了事件，也可能是记录不完整，需核实 |
| `card.reward` 的 `ordinals` 是 0/1/2… | 正常。这是"同一房间内第几组奖励"（转经轮这类额外掉牌会占一个序号） |
| 两人都拿了同一遗物，但 `ordinals` 序列不同 | 不是。遗物带来的额外掉牌次数不同，序号自然不同 |

## 六、作为赛事流程使用

建议的赛后流程：

1. 两名选手各自把 profile 目录里的 `race_trace_*.json` 交上来（文件名含开局时间和 GUID，不会因同种子而共用）。
2. 组织者跑：
   ```powershell
   .\tools\compare-race-trace.ps1 选手A.json 选手B.json -Json > result.json
   ```
3. `verdict` 为 `PASS` / `PASS_WITH_ROUTE_DIFF` 表示参与配对的记录一致，单侧条目需另行确认；
   `FAIL_SEED_MISMATCH` 时把 `seedMismatch` 列表贴进申诉记录，里面已经是精确到
   `purpose + scope + ordinals` 的定位信息。

## 七、说明

- 脚本不随 mod 打包发布，仅在仓库里供赛事使用。
- 轨迹文件含种子和楼层信息，属于对局数据，外发前请自行确认。
- 如果一局中途换过 mod / 改过解锁 / 用不同账号继续，环境校验会告警，这局的轨迹不应参与比对。
