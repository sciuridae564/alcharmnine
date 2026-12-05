using UnityEngine;

namespace alcharmnine
{
    /// <summary>
    /// 神器：九世连结器（稀有）。
    /// 增加召唤出的九世球数量：0/1/2/3 级对应 +1 / +2 / +2 / +3。
    /// </summary>
    public class Charm_NineLivesLinker : Charm_Basic
    {
        private uint _registeredPlayerNetId;
        private bool _hasRegisteredBonus;

        protected override void OnEnabledEffect()
        {
            base.OnEnabledEffect();
            ApplyBonusForLevel(CurrentLevelToIdx());
        }

        protected override void OnUpdatedLevel(int oldLevel, int newLevel)
        {
            base.OnUpdatedLevel(oldLevel, newLevel);
            ApplyBonusForLevel(LevelToIdx(newLevel));
        }

        protected override void OnDisabledEffect()
        {
            ClearRegisteredBonus();
            base.OnDisabledEffect();
        }

        protected override void OnDisconnected()
        {
            ClearRegisteredBonus();
            base.OnDisconnected();
        }

        protected override void OnDestroy()
        {
            ClearRegisteredBonus();
            base.OnDestroy();
        }

        public override Loc.KeywordValue[] BuildKeywords(
            UnitAvatar avatar,
            int level,
            int virtualLevelOffset,
            bool showAllLevel,
            bool ignoreAvatarStatus)
        {
            int[] table = ModConstants.NineLivesLinkerBonusByLevel;
            string value;
            if (showAllLevel)
            {
                value = $"+{table[0]}{AllArrow}+{table[1]}{AllArrow}+{table[2]}{AllArrow}+{table[3]}";
            }
            else
            {
                int idx = Mathf.Clamp(LevelToIdx(level), 0, table.Length - 1);
                value = $"+{table[idx]}";
            }

            return new Loc.KeywordValue[]
            {
                new Loc.KeywordValue("COUNT", value, Charm_Basic.GetPositiveColor(virtualLevelOffset))
            };
        }

        private void ApplyBonusForLevel(int levelIdx)
        {
            if (NetworkAvatar == null)
            {
                return;
            }

            int[] table = ModConstants.NineLivesLinkerBonusByLevel;
            int idx = Mathf.Clamp(levelIdx, 0, table.Length - 1);
            int bonus = table[idx];

            _registeredPlayerNetId = NetworkAvatar.netId;
            _hasRegisteredBonus = true;
            OrbCombatManager.SetNineLivesLinkerBonus(_registeredPlayerNetId, GetInstanceID(), bonus);
        }

        private void ClearRegisteredBonus()
        {
            if (!_hasRegisteredBonus)
            {
                return;
            }

            _hasRegisteredBonus = false;
            OrbCombatManager.RemoveNineLivesLinkerBonus(_registeredPlayerNetId, GetInstanceID());
        }
    }

    /// <summary>
    /// 神器：重力吸引器（稀有）。
    /// 每个九世球被最近的怪物无损转向吸引（0/1/2/3 级加速度 8 / 12 / 16 / 22），
    /// 若在吸引状态下撞到怪物，则该球进入 2.0s 吸引冷却防止黏怪。
    /// </summary>
    public class Charm_GravityAttractor : Charm_Basic
    {
        private uint _registeredPlayerNetId;
        private bool _hasRegisteredGravity;

        protected override void OnEnabledEffect()
        {
            base.OnEnabledEffect();
            ApplyGravityForLevel(CurrentLevelToIdx());
        }

        protected override void OnUpdatedLevel(int oldLevel, int newLevel)
        {
            base.OnUpdatedLevel(oldLevel, newLevel);
            ApplyGravityForLevel(LevelToIdx(newLevel));
        }

        protected override void OnDisabledEffect()
        {
            ClearRegisteredGravity();
            base.OnDisabledEffect();
        }

        protected override void OnDisconnected()
        {
            ClearRegisteredGravity();
            base.OnDisconnected();
        }

        protected override void OnDestroy()
        {
            ClearRegisteredGravity();
            base.OnDestroy();
        }

        public override Loc.KeywordValue[] BuildKeywords(
            UnitAvatar avatar,
            int level,
            int virtualLevelOffset,
            bool showAllLevel,
            bool ignoreAvatarStatus)
        {
            string[] keys = ModConstants.GravityAttractorTierKeys;
            string strengthText;
            if (showAllLevel)
            {
                strengthText =
                    $"{ResolveTierLabel(keys, 0)}{AllArrow}{ResolveTierLabel(keys, 1)}{AllArrow}{ResolveTierLabel(keys, 2)}{AllArrow}{ResolveTierLabel(keys, 3)}";
            }
            else
            {
                int idx = Mathf.Clamp(LevelToIdx(level), 0, keys.Length - 1);
                strengthText = ResolveTierLabel(keys, idx);
            }

            return new Loc.KeywordValue[]
            {
                new Loc.KeywordValue("STRENGTH", strengthText, Charm_Basic.GetPositiveColor(virtualLevelOffset))
            };
        }

        private static string ResolveTierLabel(string[] keys, int idx)
        {
            string localized = new LocalizedString(keys[idx]).ToString();
            if (!string.IsNullOrEmpty(localized) && !string.Equals(localized, keys[idx], System.StringComparison.Ordinal))
            {
                return localized;
            }

            return ModConstants.GravityAttractorTierLabelsZhCn[idx];
        }

        private void ApplyGravityForLevel(int levelIdx)
        {
            if (NetworkAvatar == null)
            {
                return;
            }

            float[] table = ModConstants.GravityAttractorAccelByLevel;
            int idx = Mathf.Clamp(levelIdx, 0, table.Length - 1);
            float accel = table[idx];

            _registeredPlayerNetId = NetworkAvatar.netId;
            _hasRegisteredGravity = true;
            OrbCombatManager.SetGravityAttractorAccel(_registeredPlayerNetId, GetInstanceID(), accel);
        }

        private void ClearRegisteredGravity()
        {
            if (!_hasRegisteredGravity)
            {
                return;
            }

            _hasRegisteredGravity = false;
            OrbCombatManager.RemoveGravityAttractorAccel(_registeredPlayerNetId, GetInstanceID());
        }
    }

    /// <summary>
    /// 神器：九世跃迁装置（稀有，5 档 0~4 级）。
    /// 提升 {10%/15%/20%/25%/30%} 九世球速度上限，九世球伤害额外增加当前九世球速度的 {1%/1%/1%/1%/2%}。
    /// </summary>
    public class Charm_NineLivesWarp : Charm_Basic
    {
        private uint _registeredPlayerNetId;
        private bool _hasRegisteredWarp;

        protected override void OnEnabledEffect()
        {
            base.OnEnabledEffect();
            ApplyWarpForLevel(CurrentLevelToIdx());
        }

        protected override void OnUpdatedLevel(int oldLevel, int newLevel)
        {
            base.OnUpdatedLevel(oldLevel, newLevel);
            ApplyWarpForLevel(LevelToIdx(newLevel));
        }

        protected override void OnDisabledEffect()
        {
            ClearRegisteredWarp();
            base.OnDisabledEffect();
        }

        protected override void OnDisconnected()
        {
            ClearRegisteredWarp();
            base.OnDisconnected();
        }

        protected override void OnDestroy()
        {
            ClearRegisteredWarp();
            base.OnDestroy();
        }

        public override Loc.KeywordValue[] BuildKeywords(
            UnitAvatar avatar,
            int level,
            int virtualLevelOffset,
            bool showAllLevel,
            bool ignoreAvatarStatus)
        {
            float[] maxSpdTable = ModConstants.NineLivesWarpMaxSpeedBonusByLevel;
            float[] spdDmgTable = ModConstants.NineLivesWarpSpeedDamageRatioByLevel;
            string maxSpdText;
            string spdDmgText;
            if (showAllLevel)
            {
                maxSpdText = $"{maxSpdTable[0] * 100f:0}%{AllArrow}{maxSpdTable[1] * 100f:0}%{AllArrow}{maxSpdTable[2] * 100f:0}%{AllArrow}{maxSpdTable[3] * 100f:0}%{AllArrow}{maxSpdTable[4] * 100f:0}%";
                spdDmgText = $"{spdDmgTable[0] * 100f:0}%{AllArrow}{spdDmgTable[1] * 100f:0}%{AllArrow}{spdDmgTable[2] * 100f:0}%{AllArrow}{spdDmgTable[3] * 100f:0}%{AllArrow}{spdDmgTable[4] * 100f:0}%";
            }
            else
            {
                int idx = Mathf.Clamp(LevelToIdx(level), 0, maxSpdTable.Length - 1);
                maxSpdText = $"{maxSpdTable[idx] * 100f:0}%";
                spdDmgText = $"{spdDmgTable[idx] * 100f:0}%";
            }

            return new Loc.KeywordValue[]
            {
                new Loc.KeywordValue("MAXSPD", maxSpdText, Charm_Basic.GetPositiveColor(virtualLevelOffset)),
                new Loc.KeywordValue("SPDDMG", spdDmgText, Charm_Basic.GetPositiveColor(virtualLevelOffset))
            };
        }

        private void ApplyWarpForLevel(int levelIdx)
        {
            if (NetworkAvatar == null)
            {
                return;
            }

            float[] maxSpdTable = ModConstants.NineLivesWarpMaxSpeedBonusByLevel;
            float[] spdDmgTable = ModConstants.NineLivesWarpSpeedDamageRatioByLevel;
            int idx = Mathf.Clamp(levelIdx, 0, maxSpdTable.Length - 1);

            _registeredPlayerNetId = NetworkAvatar.netId;
            _hasRegisteredWarp = true;
            OrbCombatManager.SetNineLivesWarpBonus(_registeredPlayerNetId, GetInstanceID(), maxSpdTable[idx], spdDmgTable[idx]);
        }

        private void ClearRegisteredWarp()
        {
            if (!_hasRegisteredWarp)
            {
                return;
            }

            _hasRegisteredWarp = false;
            OrbCombatManager.RemoveNineLivesWarpBonus(_registeredPlayerNetId, GetInstanceID());
        }
    }
}
