using UnityEngine;

namespace alcharmnine
{
    internal static class ModConstants
    {
        public const string ModId = "sciuridae564.alcharmnine";
        public const string LogPrefix = "[alcharmnine]";
        public static readonly bool EnableVerboseCombatLogs = false;

        public const int BaseWeaponId = 24574;

        public const string BaseWeaponNameKey = "sciuridae564.alcharmnine.charm_Base_Name";
        public const string BaseWeaponNameZhCn = "冈格尼尔";
        public const string BaseWeaponNameEnUs = "Gungnir";

        public const string BaseIconRelativePath = "Assets/WeaponIconM31502.png";

        // 阶段 5：线性进化链 24574(1球) -> 24575(2球) -> 24576(3球)
        public const int Tier2WeaponId = 24575;
        public const int Tier3WeaponId = 24576;

        public const string Tier2WeaponNameKey = "sciuridae564.alcharmnine.charm_Tier2_Name";
        public const string Tier2WeaponNameZhCn = "冈格尼尔·改";
        public const string Tier2WeaponNameEnUs = "Gungnir Kai";
        public const string Tier3WeaponNameKey = "sciuridae564.alcharmnine.charm_Tier3_Name";
        public const string Tier3WeaponNameZhCn = "双叉戟";
        public const string Tier3WeaponNameEnUs = "Bident";

        public const string Tier2IconRelativePath = "Assets/WeaponIconM31523.png";
        public const string Tier3IconRelativePath = "Assets/WeaponIconM30423.png";

        public static bool IsCharmWeapon(int weaponId)
        {
            return weaponId == BaseWeaponId || weaponId == Tier2WeaponId || weaponId == Tier3WeaponId;
        }

        // 返回 1/2/3，非 CHARM 返回 0
        public static int GetCharmTier(int weaponId)
        {
            if (weaponId == BaseWeaponId) return 1;
            if (weaponId == Tier2WeaponId) return 2;
            if (weaponId == Tier3WeaponId) return 3;
            return 0;
        }

        public static int GetTierWeaponId(int tier)
        {
            return tier == 2 ? Tier2WeaponId : (tier >= 3 ? Tier3WeaponId : BaseWeaponId);
        }

        // 各阶固定测试球数
        public static int GetBaseOrbCountForWeapon(int weaponId)
        {
            int tier = GetCharmTier(weaponId);
            return tier > 0 ? tier : 0;
        }

        public static readonly int[] CharmArtifactItemIds =
        {
            NineLivesLinkerItemId,
            GravityAttractorItemId,
            NineLivesWarpItemId
        };

        public static bool IsModArtifact(int itemId)
        {
            return itemId == NineLivesLinkerItemId
                || itemId == GravityAttractorItemId
                || itemId == NineLivesWarpItemId;
        }

        public const float CharmArtifactBonusRollChance = 0.03f;

        // [源码] resources.assets ItemCategoryEntity "Mystic" 的内部 id 为全大写 "MYSTIC"
        public const string ArtifactMysticCategoryId = "MYSTIC";

        // TODO: Miniscript 语法待后续确认，第一版默认解锁方便测试
        public const string DefaultUnlockMiniscript = "unlocked = true;";

        // 网络预制体稳定标识
        public const string OrbNetworkPrefabKey = "sciuridae564.alcharmnine:orb";
        public const string WeaponNetworkPrefabKey = "sciuridae564.alcharmnine:weapon";

        // 球体数量与生成参数（本体固定测试值 1）
        public const int BaseOrbCount = 1;
        public const float OrbSpawnScatterRadius = 1.25f;

        // 球体速度基准倍率（相对玩家基础移动速度 UnitAvatar.moveSpeed）
        public const float OrbInitialSpeedMultiplier = 1.00f;
        public const float OrbHitImpulseSpeedMultiplier = 1.00f;
        public const float OrbDashHitImpulseSpeedMultiplier = 1.50f;
        public const float OrbMinSpeedMultiplier = 0.50f;
        public const float OrbMaxSpeedMultiplier = 10.00f;
        public const float OrbSpeedDecayPerSecondRatio = 0.15f; // 原 0.10f 增加 50%
        public const float OrbHitstopDuration = 0.05f;
        public const float OrbHitRandomAngleMinDeg = 1.0f;
        public const float OrbHitRandomAngleMaxDeg = 2.0f;

        // 冲刺攻击 360° 大回环范围倍率（相对普攻长度）
        public const float CharmDashRangeScaleMultiplier = 2.0f;

        // 远程子弹击球判定余量与防高速穿隧最大回溯距离（世界单位）
        public const float BulletOrbHitPadding = 0.18f;
        public const float BulletOrbSweepMaxBackStep = 0.45f;

        // 阶段 6：右键 360° 护盾推球（原版护盾为 190° 扇形、无显式半径字段，范围为常量兜底）
        public const float OrbGuardPushSpeedMultiplier = 1.00f;
        public const float GuardFullAngle = 360f;
        public const float GuardOverrideMinAngle = 100f;
        public const float OrbGuardFallbackRadius = 2.5f;
        public const float OrbMaxSpeedGuardPierceChance = 0.50f;
        public const float OrbMaxSpeedEpsilon = 0.05f;

        // Special attack: spend MP to recall owned orbs in front of the player (flying back like FlameSwordReturn) and launch them forward
        public const int CharmSpecialAttackMpCost = 10;
        public const float OrbSpecialRecallSpeedBonusMultiplier = 0.50f;
        public const float OrbSpecialRecallForwardDistance = 1.6f;
        public const float OrbSpecialRecallSpacingRatio = 2.2f;
        public const float CharmSpecialAttackMinInterval = 0.25f;
        public const float OrbRecallApproachRate = 20.0f;
        public const float OrbRecallMinSpeed = 24.0f;
        public const float OrbRecallArriveDistance = 0.35f;
        public const float OrbSpecialLaunchStaggerSeconds = 0.05f;

        // Procedural slash FX (client only, native ~16 PPU white translucent pixel art, snappy vanilla-like duration)
        public const int SlashArcTextureSize = 48;
        public const int DashRingTextureSize = 64;
        public const float SlashArcHalfAngleDeg = 62f;
        public const float SlashArcOuterRadius = 2.0f;
        public const float SlashArcThicknessRatio = 0.56f; // inner radius ~0.44 * outer
        public const float SlashArcSweepDeg = 70f;
        public const float SlashArcDuration = 0.08f;
        public const float DashRingThicknessRatio = 0.42f; // inner radius ~0.58 * outer
        public const float DashRingRadiusRatio = 0.95f;
        public const float DashRingDuration = 0.14f;
        public const float DashRingFallbackRadius = 2.0f;
        public const float SlashFxPeakAlpha = 0.56f;
        public static readonly Color SlashFxOuterWhite = new Color(1.000f, 1.000f, 1.000f, 1.0f);
        public static readonly Color SlashFxMidIceBlue = new Color(0.950f, 0.960f, 0.985f, 1.0f);
        public static readonly Color SlashFxInnerDeepBlue = new Color(0.840f, 0.870f, 0.920f, 1.0f);
        public const float OrbMaxSpeedGuardPierceCooldownSeconds = 1.0f;
        public static readonly Color GuardRingLightBlueColor = new Color(0.55f, 0.88f, 1.00f, 0.90f);
        public static readonly Color GuardRingDeepBlueColor = new Color(0.14f, 0.45f, 1.00f, 0.90f);
        public const float GuardRingGradientSpeed = 2.6f;

        // 球体对敌伤害与独立冷却常量
        public const float OrbEnemyDamageCooldownSeconds = 1.0f;
        public const string OrbDamageId = "sciuridae564.alcharmnine.orb_hit";
        public const float OrbDamageMultiplier = 1.0f;
        public const float OrbFallbackDamage = 10f;
        public const int OrbDamageStaggeringLevel = 1;
        public const float OrbDamageExternalForcePower = 1.0f;
        public const float OrbElementalDebuffChancePercent = 35f;

        // 原生像素规格（与赛菲莉娅 16 PPU / FilterMode.Point 一致）
        public const float NativePixelPpu = 16f;
        public const float HandWeaponPivotY = 0.26f;
        public const float HandGuardCenterOffsetX = 0.14f;
        public const float HandGuardCenterOffsetY = 0.50f;

        // 球体视觉常量（全部提取便于后续整体替换为美术贴图）
        public const float OrbWorldRadius = 0.45f;
        public const float OrbTargetWorldDiameter = 1.344f; // 原 1.12f 扩大 20%（1.12 * 1.2）
        public const int OrbPixelTextureSize = 18;
        public const float OrbPixelInnerHollowRatio = 0.24f;

        public static readonly Color OrbPixelOutlineColor = new Color(0.106f, 0.227f, 0.541f, 1.00f);
        public static readonly Color OrbOuterBlueColor = new Color(0.161f, 0.475f, 1.00f, 1.00f);
        public static readonly Color OrbWhiteRingColor = new Color(1.00f, 1.00f, 1.00f, 1.00f);
        public static readonly Color OrbGradientLightBlueColor = new Color(0.549f, 0.878f, 1.00f, 1.00f);
        public static readonly Color OrbGradientMidWhiteColor = new Color(0.910f, 0.973f, 1.00f, 1.00f);

        // 中心光束常量（像素风加宽微发散光束，长度固定为球半径 R 的 120%，按相对速度上限分档）
        public const int OrbMaxBeamCount = 3;
        public const float OrbBeamLengthRatio = 1.20f;
        public const float OrbBeamWidthRatio = 0.34f;
        public const int OrbBeamTextureWidth = 12;
        public const int OrbBeamTextureHeight = 5;
        public const float OrbBeamTier1Ratio = 0.20f;
        public const float OrbBeamTier2Ratio = 0.50f;
        public const float OrbBeamTier3Ratio = 0.70f;
        public const float OrbBeamHysteresis = 0.015f;
        public const float OrbBeamFadeSpeed = 5.0f;
        public const float OrbBeamRotateSpeedDeg = 75.0f;
        public static readonly Color OrbBeamColor = new Color(1.00f, 1.00f, 1.00f, 0.96f);
        public static readonly Color OrbBeamEdgeColor = new Color(0.749f, 0.910f, 1.00f, 0.80f);

        // 高速拖尾常量（衔接高速帧间步距，消除视觉跳帧/闪现感）
        public const float OrbTrailMinSpeedRatio = 0.12f;
        public const float OrbTrailMinTime = 0.03f;
        public const float OrbTrailMaxTime = 0.11f;
        public const float OrbTrailWidthRatio = 1.56f;
        public const float OrbTrailMinVertexDistance = 0.04f;
        public static readonly Color OrbTrailHeadColor = new Color(0.55f, 0.85f, 1.00f, 0.55f);
        public static readonly Color OrbTrailTailColor = new Color(0.15f, 0.45f, 1.00f, 0.00f);

        // 武器技能提示框文案（普通攻击 / 全方位格挡 / 特殊攻击）
        public const string WeaponActionBasicNameKey = ModId + ".weapon_charm_action_basic_name";
        public const string WeaponActionBasicDescKey = ModId + ".weapon_charm_action_basic_desc";
        public const string WeaponActionBasicCmdKey = ModId + ".weapon_charm_action_basic_cmd";
        public const string WeaponActionBasicNameZhCn = "普通攻击";
        public const string WeaponActionBasicNameEnUs = "Basic Attack";
        public const string WeaponActionBasicDescZhCn = "挥动武器进行二段连击。进战首次攻击召唤九世球，挥击命中球体可将其击飞并加速，冲刺攻击可触发 360° 大回环击球。";
        public const string WeaponActionBasicDescEnUs = "Perform a 2-hit combo. First attack in battle summons Nine-Lives Orbs; striking an orb launches and accelerates it, and dash attacks trigger a 360° sweep.";
        public const string WeaponActionBasicCmd = "L";

        public const string WeaponActionGuardNameKey = ModId + ".weapon_charm_action_guard_name";
        public const string WeaponActionGuardDescKey = ModId + ".weapon_charm_action_guard_desc";
        public const string WeaponActionGuardCmdKey = ModId + ".weapon_charm_action_guard_cmd";
        public const string WeaponActionGuardNameZhCn = "全方位格挡";
        public const string WeaponActionGuardNameEnUs = "360° Guard";
        public const string WeaponActionGuardDescZhCn = "消耗魔力值展开 360° 全方位护盾格挡攻击，并将靠近的九世球朝面对方向弹飞加速。";
        public const string WeaponActionGuardDescEnUs = "Spend MP to raise a 360° guard that blocks attacks and rebounds nearby Nine-Lives Orbs toward your facing direction.";
        public const string WeaponActionGuardCmd = "R";

        public const string WeaponActionSpecialNameKey = ModId + ".weapon_charm_action_special_name";
        public const string WeaponActionSpecialDescKey = ModId + ".weapon_charm_action_special_desc";
        public const string WeaponActionSpecialCmdKey = ModId + ".weapon_charm_action_special_cmd";
        public const string WeaponActionSpecialNameZhCn = "特殊攻击：九世回收";
        public const string WeaponActionSpecialNameEnUs = "Special Attack: Nine-Lives Recall";
        public const string WeaponActionSpecialDescZhCn = "消耗 10 点魔力值将场上所有九世球召回身前并沿路径造成伤害，随后依次朝瞄准方向高速射出。";
        public const string WeaponActionSpecialDescEnUs = "Spend 10 MP to recall all active Nine-Lives Orbs in front of you, damaging enemies along their path before launching them forward in sequence.";
        public const string WeaponActionSpecialCmd = "R&+&L";

        // 神器：九世连结器 & 重力吸引器
        public const int NineLivesLinkerItemId = 24580;
        public const int GravityAttractorItemId = 24581;
        public const string NineLivesLinkerPrefabKey = ModId + ":charm_nineliveslinker";
        public const string GravityAttractorPrefabKey = ModId + ":charm_gravityattractor";
        public const string NineLivesLinkerIconPath = "Assets/CharmIconNineLivesLinker.png";
        public const string GravityAttractorIconPath = "Assets/CharmIconGravityAttractor.png";

        public const string NineLivesLinkerNameKey = ModId + ".charm_NineLivesLinker_Name";
        public const string NineLivesLinkerFlavorKey = ModId + ".charm_NineLivesLinker_Flavor";
        public const string NineLivesLinkerEffectKey = ModId + ".charm_NineLivesLinker_Effect";
        public const string NineLivesLinkerNameZhCn = "九世连结器";
        public const string NineLivesLinkerNameEnUs = "Nine-Lives Linker";
        public const string NineLivesLinkerFlavorZhCn = "将多重星轨连结于一体，使更多九世球响应召唤。";
        public const string NineLivesLinkerFlavorEnUs = "Links multiple starlight orbits to summon additional Nine-Lives Orbs.";
        public const string NineLivesLinkerEffectZhCn = "召唤出的九世球数量 {COUNT}";
        public const string NineLivesLinkerEffectEnUs = "Summoned Nine-Lives Orbs {COUNT}";

        public const string GravityAttractorNameKey = ModId + ".charm_GravityAttractor_Name";
        public const string GravityAttractorFlavorKey = ModId + ".charm_GravityAttractor_Flavor";
        public const string GravityAttractorEffectKey = ModId + ".charm_GravityAttractor_Effect";
        public const string GravityAttractorNameZhCn = "重力吸引器";
        public const string GravityAttractorNameEnUs = "Gravity Attractor";
        public const string GravityAttractorFlavorZhCn = "星芒力场牵引着飞行中的九世球转向附近的敌人。";
        public const string GravityAttractorFlavorEnUs = "A stellar gravity field steers flying Nine-Lives Orbs toward nearby enemies.";
        public const string GravityAttractorEffectZhCn = "敌人会{STRENGTH}地吸引九世球";
        public const string GravityAttractorEffectEnUs = "Enemies {STRENGTH} attract Nine-Lives Orbs";

        public static readonly int[] NineLivesLinkerBonusByLevel = { 1, 2, 2, 3 };
        public const EItemRarity NineLivesLinkerRarity = EItemRarity.Rare;
        public const int NineLivesLinkerMaxLevel = 3;
        public const int NineLivesLinkerCost = 150;
        public const int NineLivesLinkerSapphirePrice = 5;

        public static readonly float[] GravityAttractorAccelByLevel = { 16f, 24f, 44.8f, 74.8f };
        public const EItemRarity GravityAttractorRarity = EItemRarity.Rare;
        public const int GravityAttractorMaxLevel = 3;
        public const int GravityAttractorCost = 150;
        public const int GravityAttractorSapphirePrice = 5;
        public static readonly string[] GravityAttractorTierKeys =
        {
            ModId + ".charm_GravityAttractor_Tier0",
            ModId + ".charm_GravityAttractor_Tier1",
            ModId + ".charm_GravityAttractor_Tier2",
            ModId + ".charm_GravityAttractor_Tier3"
        };
        public static readonly string[] GravityAttractorTierLabelsZhCn = { "小程度", "中程度", "大程度", "极大程度" };
        public static readonly string[] GravityAttractorTierLabelsEnUs = { "slightly", "moderately", "strongly", "intensely" };
        public const float OrbGravityHitCooldownSeconds = 2.0f;
        public const float OrbGravitySearchRadius = 18.0f;
        public const float ArtifactIconPpu = 16f;

        // 神器：九世跃迁装置（5 档：0/1/2/3/4 级）
        public const int NineLivesWarpItemId = 24582;
        public const EItemRarity NineLivesWarpRarity = EItemRarity.Rare;
        public const int NineLivesWarpMaxLevel = 4;
        public const int NineLivesWarpCost = 150;
        public const int NineLivesWarpSapphirePrice = 5;
        public const string NineLivesWarpPrefabKey = ModId + ":charm_nineliveswarp";
        public const string NineLivesWarpIconPath = "Assets/CharmIconNineLivesWarp.png";
        public const string NineLivesWarpNameKey = ModId + ".charm_NineLivesWarp_Name";
        public const string NineLivesWarpFlavorKey = ModId + ".charm_NineLivesWarp_Flavor";
        public const string NineLivesWarpEffectKey = ModId + ".charm_NineLivesWarp_Effect";
        public const string NineLivesWarpNameZhCn = "九世跃迁装置";
        public const string NineLivesWarpNameEnUs = "Nine-Lives Warp Device";
        public const string NineLivesWarpFlavorZhCn = "突破速度阈值的跃迁核心，将高速动能转化为额外打击力。";
        public const string NineLivesWarpFlavorEnUs = "A warp core that raises orb speed limits and converts speed into extra damage.";
        public const string NineLivesWarpEffectZhCn = "提升 {MAXSPD} 九世球速度上限，九世球伤害额外增加当前九世球速度的 {SPDDMG}";
        public const string NineLivesWarpEffectEnUs = "Increases Nine-Lives Orb max speed by {MAXSPD}, and orb damage gains {SPDDMG} of current orb speed";

        public static readonly float[] NineLivesWarpMaxSpeedBonusByLevel = { 0.10f, 0.15f, 0.20f, 0.25f, 0.30f };
        public static readonly float[] NineLivesWarpSpeedDamageRatioByLevel = { 0.01f, 0.01f, 0.01f, 0.01f, 0.02f };

        // 武器挥击时序与手感常量（对齐原版剑盾第 1、2 段）
        public const float WeaponBasic1Duration = 0.2833f;
        public const float WeaponBasic1HitDelay = 0.1167f;
        public const float WeaponBasic1SwingStartNorm = 0.294f;
        public const float WeaponBasic1SwingEndNorm = 0.494f;
        public const float WeaponBasic2Duration = 0.3333f;
        public const float WeaponBasic2HitDelay = 0.1458f;
        public const float WeaponBasic2SwingStartNorm = 0.375f;
        public const float WeaponBasic2SwingEndNorm = 0.525f;
        public const float WeaponDashSwingDuration = 0.28f;
        public const float WeaponDashHitDelay = 0.03f;
        public const float WeaponDashSpinEndNorm = 0.58f;
        public const float WeaponComboBufferThreshold = 0.06f;
        public const float WeaponComboResetIdleSeconds = 0.55f;
        public const float WeaponAttackSpeedMin = 0.25f;
        public const float WeaponAttackSpeedMax = 5.0f;

        // 球体插值、脱困、范围缩放与联机基准视口常量
        public const float OrbClientPositionLerpRate = 18f;
        public const float OrbPhaseExitMovedDist = 1.1f;
        public const float OrbPhaseExitNearOwnerDist = 1.8f;
        public const float OrbPhaseExitAtOwnerDist = 0.6f;
        public const float OrbStuckMoveThreshold = 0.40f;
        public const float OrbStuckDurationThreshold = 0.45f;
        public const float OrbRangeScaleMin = 0.25f;
        public const float OrbRangeScaleMax = 4.0f;
        public const float OrbRemoteViewportHalfHeight = 7.0f;
        public const float OrbRemoteViewportAspect = 16f / 9f;
        public const float OrbOrphanDespawnSeconds = 1.5f;

        // 场景与界面常量
        public const float TrainingRackOffsetX = -2.0f;
        public const float TrainingRackSpriteLiftRatio = 0.20f;
        public const float EnhancementPreviewMaxSize = 36f;
    }
}
