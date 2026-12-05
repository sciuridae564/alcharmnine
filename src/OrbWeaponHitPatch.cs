using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mirror;
using UnityEngine;

namespace alcharmnine
{
    internal static class OrbWeaponHitPatch
    {
        private static AccessTools.FieldRef<MeleeCollision, List<CombatBehaviour>> _meleeSharedTargetRef;
        private static bool _meleeSharedTargetRefResolved;

        private static List<CombatBehaviour> TryGetSharedTarget(MeleeCollision melee)
        {
            if (!_meleeSharedTargetRefResolved)
            {
                _meleeSharedTargetRefResolved = true;
                try
                {
                    FieldInfo field = AccessTools.Field(typeof(MeleeCollision), "sharedTarget");
                    if (field != null && typeof(List<CombatBehaviour>).IsAssignableFrom(field.FieldType))
                    {
                        _meleeSharedTargetRef = AccessTools.FieldRefAccess<MeleeCollision, List<CombatBehaviour>>(field);
                    }
                    else
                    {
                        Debug.LogError($"{ModConstants.LogPrefix} MeleeCollision.sharedTarget 字段缺失或类型不匹配，将退化为按碰撞体实例去重。");
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"{ModConstants.LogPrefix} 解析 MeleeCollision.sharedTarget 反射字段失败: {ex}");
                }
            }

            return _meleeSharedTargetRef != null && melee != null ? _meleeSharedTargetRef(melee) : null;
        }

        private static readonly ConditionalWeakTable<object, HashSet<uint>> HitOrbsBySwingKey =
            new ConditionalWeakTable<object, HashSet<uint>>();

        private static readonly Dictionary<int, long> AttackSeqByInstanceId = new Dictionary<int, long>();
        private static readonly Dictionary<int, float> SavedPacmanMouthAngle = new Dictionary<int, float>();

        private static long _globalAttackSeq;

        public static long CurrentAttackSequence => _globalAttackSeq;

        public static void ClearAll()
        {
            AttackSeqByInstanceId.Clear();
            SavedPacmanMouthAngle.Clear();
            _globalAttackSeq = 0;
        }

        internal static void ResetSwingHitSet(object swingKey)
        {
            if (swingKey == null)
            {
                return;
            }

            if (HitOrbsBySwingKey.TryGetValue(swingKey, out HashSet<uint> hitSet) && hitSet != null)
            {
                hitSet.Clear();
            }
        }

        internal static void MarkAttackSpawned(UnityEngine.Object attackObj)
        {
            if (!NetworkServer.active || attackObj == null)
            {
                return;
            }

            _globalAttackSeq++;
            AttackSeqByInstanceId[attackObj.GetInstanceID()] = _globalAttackSeq;
            HitOrbsBySwingKey.Remove(attackObj);
        }

        internal static void MarkAttackDespawned(UnityEngine.Object attackObj)
        {
            if (attackObj == null)
            {
                return;
            }

            AttackSeqByInstanceId.Remove(attackObj.GetInstanceID());
            HitOrbsBySwingKey.Remove(attackObj);

            if (attackObj is MeleeCollision_Pacman pacman &&
                SavedPacmanMouthAngle.TryGetValue(attackObj.GetInstanceID(), out float origMouth))
            {
                pacman.mouthAngleDeg = origMouth;
                SavedPacmanMouthAngle.Remove(attackObj.GetInstanceID());
            }
        }

        internal static void TryUpgradeDashAttackTo360Sweep(MeleeCollision melee)
        {
            if (!NetworkServer.active || melee == null || melee.owner == null)
            {
                return;
            }

            if (!string.Equals(melee.damageId, "Weapon_DashAttack", StringComparison.Ordinal))
            {
                return;
            }

            PlayerAvatar player = melee.owner as PlayerAvatar;
            if (player == null)
            {
                return;
            }

            WeaponControllerSimple wcs = player.GetComponent<WeaponControllerSimple>();
            if (wcs == null || wcs.currentWeapon == null || !ModConstants.IsCharmWeapon(wcs.currentWeapon.entityId))
            {
                return;
            }

            // 360° 大回环：移除扇形缺口，居中于玩家，并将范围扩展至普攻 2 倍长度
            if (melee is MeleeCollision_Pacman pacman)
            {
                int instId = melee.GetInstanceID();
                if (!SavedPacmanMouthAngle.ContainsKey(instId))
                {
                    SavedPacmanMouthAngle[instId] = pacman.mouthAngleDeg;
                }
                pacman.mouthAngleDeg = 0f;
            }

            melee.rangeBonus = (1f + melee.rangeBonus) * ModConstants.CharmDashRangeScaleMultiplier - 1f;
            melee.transform.position = player.transform.position;
        }

        internal static void TryProcessMeleeHit(MeleeCollision melee, Transform hitTransform)
        {
            if (!NetworkServer.active || melee == null || hitTransform == null)
            {
                return;
            }

            if (melee.fromType != EDamageFromType.DirectAttack)
            {
                return;
            }

            if (!(melee.owner is PlayerAvatar player))
            {
                return;
            }

            CharmOrbBehaviour orb = hitTransform.GetComponentInParent<CharmOrbBehaviour>();
            if (orb == null)
            {
                return;
            }

            List<CombatBehaviour> sharedTarget = TryGetSharedTarget(melee);
            float speedMultiplier = string.Equals(melee.damageId, "Weapon_DashAttack", StringComparison.Ordinal)
                ? ModConstants.OrbDashHitImpulseSpeedMultiplier
                : ModConstants.OrbHitImpulseSpeedMultiplier;
            TryApplyHitToOrb(player, orb, melee, sharedTarget, speedMultiplier);
        }

        internal static void TryProcessBulletHit(Bullet bullet, Transform hitTransform)
        {
            if (!NetworkServer.active || bullet == null || hitTransform == null)
            {
                return;
            }

            if (bullet.FromType != EDamageFromType.DirectAttack)
            {
                return;
            }

            if (!(bullet.NetworkOwner is PlayerAvatar player))
            {
                return;
            }

            CharmOrbBehaviour orb = hitTransform.GetComponentInParent<CharmOrbBehaviour>();
            if (orb == null)
            {
                return;
            }

            float speedMultiplier = string.Equals(bullet.damageId, "Weapon_DashAttack", StringComparison.Ordinal)
                ? ModConstants.OrbDashHitImpulseSpeedMultiplier
                : ModConstants.OrbHitImpulseSpeedMultiplier;
            Vector2 hitDir = ResolveBulletHitDirection(bullet, player);
            TryApplyHitToOrb(player, orb, bullet, bullet.SharedTarget, speedMultiplier, hitDir);
        }

        private static void TryApplyHitToOrb(
            PlayerAvatar player,
            CharmOrbBehaviour orb,
            UnityEngine.Object attackObj,
            List<CombatBehaviour> sharedTarget,
            float speedMultiplier,
            Vector2? overrideFacingDir = null)
        {
            if (orb.OwnerNetId != player.netId || orb.IsBusyInSpecial)
            {
                return;
            }

            if (AttackSeqByInstanceId.TryGetValue(attackObj.GetInstanceID(), out long attackSeq) &&
                attackSeq <= orb.ServerSpawnAttackSeq)
            {
                // 忽略生成球的那一次挥击，防止首击刚生成球就立刻被同一刀再打一次
                return;
            }

            object swingKey = (object)sharedTarget ?? attackObj;
            HashSet<uint> hitSet = HitOrbsBySwingKey.GetOrCreateValue(swingKey);
            if (!hitSet.Add(orb.netId))
            {
                return;
            }

            Vector2 facingDir = overrideFacingDir.HasValue && overrideFacingDir.Value.sqrMagnitude > 0.0001f
                ? overrideFacingDir.Value.normalized
                : ResolvePlayerFacingDirection(player);
            orb.ApplyWeaponHitOnServer(player, facingDir, speedMultiplier);
        }

        private static Vector2 ResolveBulletHitDirection(Bullet bullet, PlayerAvatar player)
        {
            if (bullet != null)
            {
                Vector3 right = bullet.transform.right;
                Vector2 dir = new Vector2(right.x, right.y);
                if (dir.sqrMagnitude > 0.0001f)
                {
                    return dir.normalized;
                }
            }

            return ResolvePlayerFacingDirection(player);
        }

        private static Vector2 ResolvePlayerFacingDirection(PlayerAvatar player)
        {
            Vector2 dir = player.CurrentLookingPosition - (Vector2)player.transform.position;
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = player.currentLookingLocalPosition_Server;
            }
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = Vector2.right;
            }
            return dir.normalized;
        }
    }

    [HarmonyPatch(typeof(MeleeCollision), nameof(MeleeCollision.Initialize))]
    internal static class MeleeCollisionDashUpgradePatch
    {
        private static void Postfix(MeleeCollision __instance)
        {
            try
            {
                OrbWeaponHitPatch.TryUpgradeDashAttackTo360Sweep(__instance);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 冲刺 360° 大回环升级异常 (melee={(__instance != null ? __instance.name : "null")}, owner={(__instance != null && __instance.owner != null ? __instance.owner.netId : 0u)}): {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(MeleeCollision), "OnSpawn")]
    internal static class MeleeCollisionSpawnPatch
    {
        private static void Postfix(MeleeCollision __instance)
        {
            try
            {
                OrbWeaponHitPatch.MarkAttackSpawned(__instance);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} MeleeCollision.OnSpawn 补丁异常 (melee={(__instance != null ? __instance.name : "null")}): {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(MeleeCollision), "OnDespawn")]
    internal static class MeleeCollisionDespawnPatch
    {
        private static void Postfix(MeleeCollision __instance)
        {
            try
            {
                OrbWeaponHitPatch.MarkAttackDespawned(__instance);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} MeleeCollision.OnDespawn 补丁异常 (melee={(__instance != null ? __instance.name : "null")}): {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(MeleeCollision), "Attack", new[] { typeof(int), typeof(Vector3), typeof(Transform) })]
    internal static class MeleeCollisionAttackPatch
    {
        private static void Postfix(MeleeCollision __instance, Transform hitTransform)
        {
            try
            {
                OrbWeaponHitPatch.TryProcessMeleeHit(__instance, hitTransform);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} MeleeCollision.Attack 补丁异常 (melee={(__instance != null ? __instance.name : "null")}, hit={(hitTransform != null ? hitTransform.name : "null")}): {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(Bullet), "OnSpawn")]
    internal static class BulletSpawnPatch
    {
        private static void Postfix(Bullet __instance)
        {
            try
            {
                OrbWeaponHitPatch.MarkAttackSpawned(__instance);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} Bullet.OnSpawn 补丁异常 (bullet={(__instance != null ? __instance.name : "null")}): {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(Bullet), "OnDespawn")]
    internal static class BulletDespawnPatch
    {
        private static void Postfix(Bullet __instance)
        {
            try
            {
                OrbWeaponHitPatch.MarkAttackDespawned(__instance);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} Bullet.OnDespawn 补丁异常 (bullet={(__instance != null ? __instance.name : "null")}): {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(Bullet), "AttackOnServer", new[] { typeof(Transform) })]
    internal static class BulletAttackPatch
    {
        private static void Postfix(Bullet __instance, Transform hit)
        {
            try
            {
                OrbWeaponHitPatch.TryProcessBulletHit(__instance, hit);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} Bullet.AttackOnServer 补丁异常 (bullet={(__instance != null ? __instance.name : "null")}, hit={(hit != null ? hit.name : "null")}): {ex}");
            }
        }
    }
}
