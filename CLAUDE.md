# CLAUDE.md

本文件是本项目的上下文与硬性规范，每次代码审查都会自动加载。保持简短，细节写进 `REVIEW.md` 和代码注释，不要往这里堆。

## 项目是什么

《Sephiria（赛菲莉娅）》的创意工坊 mod「传球弹弹弹（Nine-Lives Bounce）」，给莉莉加一把武器「冈格尼尔」（代号 CHARM）和专属机制「九世传球」——挥击把球打飞、球撞击敌人造成伤害、可回收再发射；另配三件神器（九世连结器、重力吸引器、九世跃迁装置），并支持全武器跨武器召唤与近战/远程子弹击球联动。

- ModId：`sciuridae564.alcharmnine`，作者 sciuridae564，单人开发
- 联机要求：`everyone`（所有玩家都必须装）
- 目标平台：Windows / Steam，游戏本体是 Unity + Mirror 联机

## 技术栈约束

- **C# / .NET Standard 2.1，LangVersion 9**。C# 10 及以上语法一律不可用：文件级 namespace、`record`、`required`、全局 using、`DateOnly` 等。用了就编译不过。
- Unity 引擎 API 走 `Sephiria_Data/Managed` 下的 dll，通过 `HintPath` 引用，`Private=false`（不打进产物）。
- **Harmony（0Harmony）运行时补丁**，全部补丁点在 `src/` 内以 `[HarmonyPatch]` 声明，当前共 19 处。
- **Mirror 网络框架**，服务端权威（`Serverside`）与客户端表现要严格分开。
- mod 框架：`HorayModAPI` + `WorkshopModBase` 生命周期回调，入口 `alcharmnine.Entry`。退出单局重进世界时本体会重建数据库并重新触发加载事件；游戏内取消加载 mod 强制要求重启游戏（不存在不重启热卸载后继续游玩的路径）。
- 发布产物无 pdb（`DebugType=none`），**线上异常栈没有行号和文件名**。

## 构建与验证

```
dotnet build sciuridae564.alcharmnine.csproj
```

产物自动拷到 `E:\SteamLibrary\...\Sephiria\WorkshopLocal\alcharmnine\`，`package/` 下的静态文件和资源由 `SyncModPackageFiles` 目标同步。如果游戏没装在这个路径，构建会失败，这属于环境问题不是代码问题。

**铁律：不许说「改好了」，必须给运行证据。** 按改动范围选择验证项：

| 改动类型 | 必须给出的证据 |
|---|---|
| 任何代码改动 | `dotnet build` 无 error，无新增 warning |
| 逻辑 / 表现 | 进游戏实操一遍，说明按了哪些键、看到了什么 |
| 涉及球体 | 有敌人的场景连续跑 30 秒以上，报帧率与是否卡顿 |
| 涉及 Harmony 补丁 | `Player.log` 里 `[alcharmnine]` 前缀日志无异常、无 NullReference |
| 涉及联机 | host + client 两端都验，说明两端各自看到什么 |
| 涉及美术资源 | 截图对比，说明图标/贴图是否正常显示、是否错位 |

## 代码地图

| 文件 | 职责 |
|---|---|
| `Core/Entry.cs` | mod 入口，注册/反注册全部回调，卸载时清理所有静态注册表 |
| `Core/ModConstants.cs` | 全部数值、ID、本地化键与文案的唯一出处 |
| `Core/SpriteLoader.cs` | 贴图加载与释放 |
| `Weapons/WeaponRegistry.cs` | 3 阶武器数据库注册、独立预制体构建与清理 |
| `Weapons/WeaponSimple_Charm.cs` | 武器控制器子类：连段、冲刺攻击、右键护盾、特殊攻击、手持姿态 |
| `Weapons/CharmSlashFx.cs` / `Weapons/CharmCombatPatch.cs` | 程序化像素刀光、抑制原版挥击特效的系统边界补丁 |
| `Weapons/TrainingRackPatch.cs` / `Weapons/JournalWeaponPatch.cs` / `Weapons/EnhancementPreviewPatch.cs` | 训练场武器架、图鉴与铁匠强化预览适配 |
| `Artifacts/CharmArtifacts.cs` / `Artifacts/ArtifactRegistry.cs` / `Artifacts/ArtifactDropPatch.cs` | 神器行为逻辑、注册（MYSTIC 分类）、剑盾原版神器屏蔽、塞菲莱特 3% 额外掉落与 `unlockedCharms` 注入补丁 |
| `Orbs/CharmOrbBehaviour.cs` | 球体行为主体（2200+ 行），物理、命中、视觉、同步 |
| `Orbs/OrbCombatManager.cs` | 服务端球体生命周期管理、玩家与球的归属 |
| `Orbs/OrbPrefabRegistry.cs` / `Orbs/OrbVisualBuilder.cs` | 球体网络预制体注册与程序化外观构建 |
| `Orbs/OrbWeaponHitPatch.cs` | 球体与全武器近战/远程子弹的碰撞、防穿隧与击球加速补丁 |
| `Orbs/OrbGuardPatch.cs` | 360° 护盾角度、实测半径与渐变环补丁 |

## 硬性规范（违反即打回）

1. **数值只能写在 `ModConstants.cs`。** 逻辑代码里出现调节平衡用的裸数字（伤害、速度、角度、半径、时长、概率、冷却）即违规。临时调试值也必须先进常量再引用。
2. **静态状态必须成对注册和清理。** 任何 `Register` 都要有对应的 `Unregister` / `ClearAll` / `DisposeAll`，并挂进 `Entry.OnModUnloaded`。漏了会导致退出单局重进世界时重复订阅、残留旧状态或空引用。
3. **Harmony 补丁必须能失败降级。** 补丁目标方法签名漂移是本项目最常见的静默故障源：补丁挂不上不报错，功能直接消失。补丁体要 try/catch 并打日志；访问 `Assembly-CSharp` 的字段前先判空。
4. **服务端 / 客户端边界不能混。** 权威状态（球的存活、归属、伤害结算）只在服务端决定；客户端只做表现。跨端的任何状态都要问一句：另一端凭什么知道这件事。归属查找严禁兜底到 `CombatManager.Instance.CurrentPlayer`；`SyncVar` 初始值必须在 `NetworkServer.Spawn` 前写入。
5. **本地化必须四语同步。** 全部多语言文案维护在 `package/Localization/` 下的 `zh-CN.json`、`en-US.json`、`ja-JP.json`、`ko-KR.json`（由 `metadata.json` 的 `localization` 模块自动合并），新增词条键时四份 JSON 必须同步补齐。
6. **热路径零分配。** `Update` / `FixedUpdate` / `LateUpdate` 及其调用链里不许出现：`new` 引用类型、字符串拼接、LINQ、装箱、`GetComponent` 每帧调用、`Debug.Log` 无条件打印。`CharmOrbBehaviour` 的更新循环是首要嫌疑。
7. **ID 分配要避开冲突。** 当前占用：武器 `24574/24575/24576`，神器 `24580/24581/24582`。新增前确认区间内没被本体或其他 mod 用掉，并记进 `ModConstants`。
8. **发布前同步版本号。** `package/metadata.json` 的 `version` 必须随发布递增，否则订阅者收不到更新。

## 非目标

- 不重写原版武器/战斗系统，只做继承与边界拦截。
- 不修改 `Assembly-CSharp.dll` 本体，不做运行时反射改字段绕过原版逻辑。
- 不引入新的第三方依赖库（`metadata.json` 的 `libraries` 保持为空）。
- 不为了「更干净」而大规模重构正在工作的文件，尤其是 `CharmOrbBehaviour.cs`；重构要单独一次改动、单独验证。
- 不追求代码风格统一到某种模板，风格分歧不算问题。

## 已知遗留与流程约定

- `ModConstants.DefaultUnlockMiniscript` 的 Miniscript 语法未经确认，当前默认解锁是为了方便测试。
- **Git 提交约定**：所有改动仅做本地 `git commit`，**禁止自动 `git push`**，由作者手动推送至 GitHub。
- **原版引擎关键机制备忘（`[源码]` 已核实）**：
  - `PlayerSpawner.OnStartServer()` 通过 `Resources.LoadAll<ItemEntity>("Item")` 初始化 `unlockedCharms`，不会收录动态注册的模组神器，需由 `CharmUnlockModArtifactsPatch` 补写（否则日志显示 `?` 且进不了常规掉落池）。
  - `Bullet.Start()` 的 `ContactFilter2D` 未开 `useTriggers`，`ECollisionDemension.Ground` 仅查 `TopdownSpatialHash`，故远程子弹击球需在 `Bullet.Update` 服务端主动判定；飞行方向取 `Bullet.MoveModule.CurMovingDirection`，不可用 `transform.right`。
  - `UI_WeaponTooltip` 读取 `WeaponSimple.actions`（`MicroActionInformation[]`），为空则显示红字 `EMPTY`；按键公式 `commandFormula` 用 `&` 分隔，`L`/`R` 渲染为左/右键图标。
  - 「神秘」分类的内部 `ItemCategoryEntity.id` 为全大写 `"MYSTIC"`。
