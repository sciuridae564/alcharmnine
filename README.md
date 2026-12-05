# 传球弹弹弹（CHARM / Nine-Lives Bounce）

《Sephiria（赛菲莉娅）》创意工坊模组（`sciuridae564.alcharmnine`），新增 3 阶莉莉武器进化链、专属「九世传球」弹球机制、3 件「神秘」分类专属神器，以及跨武器联动玩法。

- **ModId**：`sciuridae564.alcharmnine`
- **作者**：`sciuridae564`
- **联机要求**：`everyone`（房主与客户端均需安装）
- **支持语言**：简体中文（`zh-CN`）、English（`en-US`）、日本語（`ja-JP`）、한국어（`ko-KR`）

---

## 核心玩法与内容

### 1. 武器进化链（3 阶单手武器）
| 阶数 | 名称（中 / 英 / 日 / 韩） | 武器 ID | 基础九世球数 | 图标文件 |
|---|---|---|---|---|
| 1 阶 | 冈格尼尔 / Gungnir / グングニル / 궁니르 | `24574` | 1 | `WeaponIconM31502.png` |
| 2 阶 | 冈格尼尔·改 / Gungnir Kai / グングニル・改 / 궁니르·개 | `24575` | 2 | `WeaponIconM31523.png` |
| 3 阶 | 双叉戟 / Bident / バイデント / 바이덴트 | `24576` | 3 | `WeaponIconM30423.png` |

- **普通攻击（左键 × 2）**：2 段连击无缝循环（第 2 下触发最后一击判定）；进入战斗后首次攻击召唤九世球，挥击命中球体触发顿帧、加速与方向反射。
- **冲刺攻击（冲刺后左键）**：落地触发 360° 大回环挥砍（2 倍普攻范围），给命中球体施加 +150% 基础移速加成。
- **360° 全方位护盾（右键）**：与原版剑盾对齐的扣蓝与破盾机制；举盾瞬间推开范围内球体，持续举盾可反弹飞来的球并叠加普攻级加速，满速球撞盾有概率穿盾。
- **特殊攻击：召回（右键 + 左键）**：消耗 10 MP 将场上所有九世球召回身前并沿路径造成伤害，随后依次朝瞄准方向高速射出；场上无球时可直接召唤球体。

### 2. 九世球机制
- **速度与衰减**：初始 100% 基础移速，速度范围 50%～1000% 基础移速，每秒线性衰减 15% 基础移速；按相对速度上限动态切换 0～3 束中心光束与高速拖尾。
- **碰撞与脱困**：仅与墙体、战斗围栏及玩家视野边界反弹，穿透怪物、靶子与宝箱/NPC 等交互物，具备屏外与狭缝防卡死穿墙回流机制。
- **伤害结算**：服务端权威判定，每球 × 每敌人独立 1 秒伤害冷却，脱离怪物碰撞箱后立即重置冷却。

### 3. 专属神器（均归属「神秘 / MYSTIC」分类）
| 神器名称 | 物品 ID | 稀有度 | 等级上限 | 效果 |
|---|---|---|---|---|
| **九世连结器** | `24580` | 稀有 | 3 级 | 召唤出的九世球数量 `+1 / +2 / +2 / +3` |
| **重力吸引器** | `24581` | 稀有 | 3 级 | 敌人按小/中/大/极大程度无损转向吸引九世球（命中后单球 2 秒吸引冷却防黏怪） |
| **九世跃迁装置** | `24582` | 稀有 | 4 级 | 提升九世球速度上限 `+10%～+30%`，球体伤害额外增加当前球速的 `1%～2%` |

- **跨武器联动**：装备任意其他武器（大剑、太刀、弩、弓、法杖等）时，只要背包持有「九世连结器」，进战攻击同样会召唤九世球，并可用对应武器的近战范围或射出的子弹击球加速。
- **掉落池规则**：装备本模组武器时屏蔽原版剑盾专属神器，且非石板塞菲莱特每个奖励槽位拥有 3% 独立概率额外刷出本模组专属神器（遵循原版满级/唯一去重与掉落权重校验）。

---

## 本地开发与构建

### 环境要求
- .NET SDK（目标框架 `netstandard2.1`，`LangVersion 9`）
- 已安装《Sephiria》（默认读取 `E:\SteamLibrary\steamapps\common\Sephiria\Sephiria_Data\Managed`，可通过 `-p:SephiriaManagedDir=...` 覆盖）

### 构建与部署
```powershell
dotnet build sciuridae564.alcharmnine.csproj -c Release --nologo --no-restore
```
构建产物自动输出到 `WorkshopLocal\alcharmnine\`，并自动同步 `package/metadata.json`、`package/preview.png` 与 `package/Assets/` 下的全部贴图。

### 当前源码结构
- `src/Core/`：模组入口、常量与基础工具
  - `Entry.cs`：模组入口、Harmony 逐类安全挂载、四语本地化注册、卸载全量清理
  - `ModConstants.cs`：全部 ID、数值平衡参数、多语言词条与资源路径的唯一出处
  - `SpriteLoader.cs`：像素贴图加载与裁剪工具
- `src/Weapons/`：武器本体、表现与界面适配
  - `WeaponRegistry.cs` / `WeaponSimple_Charm.cs` / `CharmSlashFx.cs` / `CharmCombatPatch.cs`：3 阶武器注册、独立武器控制器、程序化刀光与原版特效屏蔽
  - `TrainingRackPatch.cs` / `JournalWeaponPatch.cs` / `EnhancementPreviewPatch.cs`：训练场武器架、图鉴与铁匠强化预览
- `src/Artifacts/`：专属神器与掉落池
  - `CharmArtifacts.cs` / `ArtifactRegistry.cs` / `ArtifactDropPatch.cs`：3 件「神秘」神器行为、注册、剑盾神器屏蔽、3% 额外掉落与 `unlockedCharms` 解锁补丁
- `src/Orbs/`：九世球核心系统
  - `CharmOrbBehaviour.cs` / `OrbCombatManager.cs` / `OrbPrefabRegistry.cs` / `OrbVisualBuilder.cs`：球体物理/伤害/同步/渲染与战斗生命周期管理
  - `OrbWeaponHitPatch.cs` / `OrbGuardPatch.cs`：全武器近战/远程子弹击球与 360° 护盾补丁

---

## 开发与审查规范
详见仓库内 [CLAUDE.md](./CLAUDE.md) 与 [REVIEW.md](./REVIEW.md)。
