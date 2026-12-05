# REVIEW.md

审查工具的指令文件。`CLAUDE.md` 说「这个项目是什么」，本文件说「查什么、别查什么、结果怎么报」。改这里的每一条之前先想清楚：这条会不会制造噪声，噪声比漏检更贵——每一条误报都要花时间处理。

## 一、输出格式（强制）

每次审查必须输出以下结构，缺任何一项都算不合格输出：

```
## 总结
- 结论：需要修改 / 可以合并 / 无问题
- 问题总数：N（Important: a，Nit: b，既有问题: c）
- 一句话说明这次改动做了什么、有没有解决它声称要解决的问题
```

如果没有任何问题，**必须逐字写出「无问题（no issues）」**，不许用「看起来不错」「大致没问题」这类模糊说法，也不许省略总结段。

每一条问题必须包含：

```
### [Important] 简短标题
- 位置：`src/CharmOrbBehaviour.cs:1234`
- 问题：具体发生了什么、什么条件下会出错
- 依据：违反 `CLAUDE.md` 第 N 条 / 依据本项目哪条既有约定
- 建议：改法（给方向即可，不必给完整代码）
```

硬规则：

- **行号必须真实可定位。** 不确定就先读文件确认。**不要猜测文件名或行号**，猜错了整条意见作废。
- 同一个问题只报一次。已经报过且未修复的问题不要在下一轮重复报，除非它在本次 diff 里被改动了。
- 报问题要归类：如果是同一类问题的多个实例，报一条并列出全部位置，不要刷出十条。

## 二、严重度定义

| 级别 | 含义 | 处理要求 |
|---|---|---|
| **Important** | 会导致崩溃、功能失效、联机不一致、数据错乱、性能明显退化 | 必须修，或写明理由后关闭讨论串 |
| **Nit** | 不影响正确性，但边界情况下可能出问题，或明显违反项目规范 | 可选择性处理，作者有权直接关闭 |
| **既有问题** | 本次改动之前就已存在的缺陷，不是这个 PR 引入的 | 记录下来即可，**不得因此阻塞合并** |

判定「既有问题」的方法：对怀疑的行执行 `git blame`，看它是否来自本次改动。如果不是，一律降级为既有问题。

## 三、项目级错误（本项目的核心检查清单）

按优先级排列。前四条命中即 Important，无例外。

### E1 补丁静默失效

本项目的 Harmony 补丁以**字符串方法名**挂载的有：

- `CharmCombatPatch.cs:28` — `MeleeCollision.UserCode_RpcSpawn__UnitAvatar__Boolean__Vector2__Vector2__Single__Single__Single`
- `OrbCombatManager.cs:765/842` — `WeaponSimple.OnCreateBasicAttackServerside` / `WeaponSimple.OnCreateDashAttackServerside`
- `OrbWeaponHitPatch.cs:437/453/485/501` — `MeleeCollision.OnSpawn` / `OnDespawn` / `Bullet.OnSpawn` / `OnDespawn`
- `OrbWeaponHitPatch.cs:469` — `MeleeCollision.Attack`
- `OrbWeaponHitPatch.cs:517/534` — `Bullet.AttackOnServer` / `Bullet.Update`
- `OrbGuardPatch.cs:77` — `UI_ShieldDefenseRange.LateUpdate`
- `TrainingRackPatch.cs:11` — `Interactable.Awake`
- 反射字段访问：`OrbWeaponHitPatch.cs` — `AccessTools.Field(typeof(MeleeCollision), "sharedTarget")`

**检查点**：新增或修改补丁时，目标方法名写错、参数类型数组写错、把 `Prefix`/`Postfix` 的返回值语义搞反，都不会报编译错误，**只会在运行期静默不生效**。要求作者说明「怎么确认这个补丁真的挂上了」（看日志、断点、或改完功能确实变了）。没有验证说明的，报 Important。

另外检查：`Prefix` 返回 `false` 是否会跳过必要的原版逻辑；`__result` 是否在某些分支没赋值就被返回。

### E2 生命周期不对称

`Entry.OnModLoaded` 里每一个 `+=` 都必须在 `OnModUnloaded` 里有对应的 `-=`；每一个 `Register` 都要有清理。

当前已清理的静态注册表：`OrbWeaponHitPatch`、`OrbCombatManager`、`OrbPrefabRegistry`、`OrbVisualBuilder`、`CharmSlashFxBuilder`、`ArtifactRegistry`、`WeaponRegistry`、`SpriteLoader`。

**检查点**：本次改动如果新增了任何静态集合、静态缓存、Unity 对象持有、事件订阅，必须同时出现在 `OnModUnloaded`。漏了就报 Important——热重载后会出现重复球体、幽灵预制体、已销毁对象的空引用。

### E3 联机不一致

本项目 `metadata.json` 声明 `multiplayer.installation: "everyone"`，所以两端代码一定都在。**问题不在一端缺代码，而在于两端对同一件事的认知不同步。**

**检查点**：
- 权威状态（球是否存在、归属谁、命中判定、伤害数值、冷却状态）是否只在服务端写
- 客户端新增的表现是否依赖了服务端独有的数据（拿不到就会表现为「球看不见」或「球在原地」）
- 新增的 `Rpc` / `Command` / `SyncVar` 是否考虑迟到加入的玩家（中途进场的玩家能不能看到已有的球）
- 是否有客户端可以直接触发、但服务端没校验的路径（作弊面）

任何「只在 host 上测试过」的联机改动，报 Important 并指出需要双端验证。

### E4 热路径分配

`CharmOrbBehaviour.cs` 有 `FixedUpdate`（约 595 行）和 `Update`（约 1797 行），`WeaponSimple_Charm.cs` 有 `Update`/`LateUpdate`/`UpdateProceduralWeaponPose`，`CharmSlashFx.cs` 也有自己的 `Update`。球体数量最高到三球且高速运动，这些循环每帧都在跑。

**检查点**：以下出现在每帧路径里即报 Important：
- `new` 任何引用类型（数组、List、Color 以外的 class、委托、闭包、lambda 捕获）
- 字符串拼接或插值（包括日志）
- LINQ（`Where`/`Select`/`Any`/`FirstOrDefault`）
- 每帧 `GetComponent` / `FindObjectOfType` / `Camera.main`
- 无条件的 `Debug.Log`（当前全项目 `Debug.Log` 共 56 处，新增在热路径里的必须报）

不要求把已有代码全部改掉，只审本次 diff 里**新增**的热路径开销，其余记为既有问题。

### E5 无 pdb 下的可诊断性

发布产物 `DebugType=none`、`DebugSymbols=false`，**异常栈没有行号和源文件名**。

**检查点**：新增的 `catch` 块如果只写 `Debug.LogError(ex)` 而不带任何业务上下文，报 Important。必须能回答「哪个玩家、哪把武器、哪个 tier、哪个 ID 出的问题」。参照 `Entry.HandleLoadWeaponDatabase` 的写法——日志前缀 + 中文说明 + 异常对象。

同样，新增的 `catch` 不许静默吞掉（空 catch 或只 return），要么打日志，要么在返回值上体现失败。

### E6 数值硬编码

调节平衡用的数字（伤害、速度倍率、角度、半径、时长、概率、冷却、数量）出现在 `src/` 里除 `ModConstants.cs` 之外的任何文件中，报 Important。

例外（不算违规）：几何/数学常量如 `0f`、`1f`、`2f` 用于索引或半径折半；`0.5f` 用于中点位；数组长度；`Mathf.PI` 相关换算。判断标准是「改这个数会不会改变游戏手感」。

### E7 资源缺失的降级

`SpriteLoader` 对路径解析失败、文件不存在、解码失败都已经返回 `null` 并打日志。**检查点**：调用方拿到 `null` 之后是否继续走了正常流程。如果 `null` 会导致 `NullReferenceException` 或空白 UI，报 Important——玩家装错版本或资源没同步时，mod 应该降级而不是崩游戏。

`ModConstants` 里新增的资源路径，必须确认 `package/Assets/` 下真的存在对应文件。

### E8 本地化缺一边

`Entry.HandleLocalizationReady` 里每个键都要有 `zh-CN` 和 `en-US` 两行。新增键只加了一种语言的，报 Important（另一种语言的玩家会看到键名）。

同时检查：`Effect` 文案里的占位符（如 `{COUNT}`、`{MAXSPD}`、`{SPDDMG}`、`{STRENGTH}`）是否在代码里真的被替换了。占位符没被替换会原样显示给玩家。

### E9 编译期陷阱

- C# 10+ 语法（本项目是 LangVersion 9）：文件级 namespace、`record`、`required`、`file` 修饰符、全局 using、常量插值字符串，出现即 Important，因为直接编译失败。
- 新增对 `Assembly-CSharp` 类型的引用，必须确认该类型在当前游戏版本中存在且为 public。引用不存在的类型会在加载时抛 `TypeLoadException`，整个 mod 起不来。
- `netstandard2.1` 下不可用的 API（如部分 `System.Text.Json`、`Span` 相关重载）要核实。

### E10 发布配套

改了玩家可见的内容（武器数值、文案、图标）却没改 `package/metadata.json` 的 `version`，报 Important——订阅者收不到更新。

## 四、不要报的东西（噪声清单）

以下一律不报，报了会被直接忽略：

- 命名风格：字段前缀、`_camelCase` vs `camelCase`、缩写用法
- 注释缺失或注释语言不统一（本项目注释中英混用是既成事实）
- `using` 顺序、空行数量、花括号换行、行宽
- `var` 还是显式类型
- 「建议把 this 文件拆成多个小文件」这类结构性建议（`CharmOrbBehaviour.cs` 2200 行是已知现状，不是本次改动引入的）
- 「建议加单元测试」——本项目是游戏 mod，没有测试工程，验证方式就是进游戏跑，不要提这个
- 「建议加 XML 文档注释」
- 只为「更优雅」的重写建议，除非原写法确实有 bug 或性能问题
- 三目运算符嵌套、`if` 嵌套层数这类纯风格偏好
- 已知遗留项：`CharmHandVisualPatch.cs` 是空壳文件、`DefaultUnlockMiniscript` 是临时值，都不要报

判断标准就一句：**这条意见如果作者照做了，玩家能感知到什么变化吗？** 感知不到就别写。

## 五、审查强度分级

| 级别 | 适用 | 做法 |
|---|---|---|
| **Quick** | 只改文案、图标、`ModConstants` 里的数值微调 | 只看编译能否通过、E8 本地化、E10 版本号 |
| **Standard**（默认） | 绝大多数改动 | 完整走三节的 E1–E10 |
| **Deep** | 动 `CharmOrbBehaviour.cs`、`OrbCombatManager.cs`、任何 `Rpc`/`Command`/`SyncVar`、任何新 Harmony 补丁、护盾/伤害结算逻辑 | 完整 E1–E10，外加逐段追一遍调用链，明确写出「哪些路径我检查过、哪些没覆盖」，并主动去找反例：极端球速、空目标、玩家死亡瞬间、中途加入、mod 卸载重载 |

不确定该用哪一级时，往上取一级。

## 六、收敛规则（防止无限对线）

这几条是为了防止审查者和作者互相挑刺停不下来。历史上出现过一晚上循环五十多轮的情况，代价极高。

1. **第一轮之后，只审新增 diff。** 已经通过审查的代码不再重新检查，除非它被本次改动触及。
2. **不重复报告已知问题。** 上一轮报过、作者明确拒绝或说明是有意为之的，不再提第二次。
3. **第三轮仍未通过，停止逐条挑错**，改为输出一段整体判断：这个实现方案本身是否有问题，建议作者重新评估方案而不是继续修细节。
4. **同类问题合并成一条**，按类别给，让作者一次改完，而不是逐行点。
5. **每次审查的结论必须明确**：可以合并 / 需要修改 / 建议重新评估方案。不要用「还有一些小问题可以后续处理」这种模糊收尾。

## 七、关于「做好之后」

如果连续对同一个模块报出同类问题，说明问题在规范层而不在这个 PR。此时除了报问题，还要额外说明一句：应该把这条规则补进 `CLAUDE.md`、还是加进本文件、还是改成 `ModConstants` 的一条常量。这是让审查质量随使用次数上升的唯一途径。
