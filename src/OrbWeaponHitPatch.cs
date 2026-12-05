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

        private static bool IsAllowedWeaponBullet(Bullet bullet)
        {
            if (bullet == null)
            {
                return false;
            }

            // [源码] WeaponSimple.cs:1245/1312/1379 全系武器普攻/冲刺/特攻均传 EDamageFromType.DirectAttack；
            // 同时放行标准武器 damageId，兼容潜在法杖/魔法型普攻投射物，排除被动神器触发弹。
            if (bullet.FromType == EDamageFromType.DirectAttack)
            {
                return true;
            }

            string id = bullet.damageId;
            return string.Equals(id, "Weapon_BasicAttack", StringComparison.Ordinal) ||
                   string.Equals(id, "Weapon_DashAttack", StringComparison.Ordinal) ||
                   string.Equals(id, "Weapon_SpecialAttack", StringComparison.Ordinal);
        }

        internal static void TryProcessBulletHit(Bullet bullet, Transform hitTransform)
        {
            if (!NetworkServer.active || bullet == null || hitTransform == null)
            {
                return;
            }

            if (!IsAllowedWeaponBullet(bullet))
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

            ApplyBulletHitToOrb(bullet, player, orb);
        }

        /// <summary>
        /// [源码] Bullet.Start() 构造的 ContactFilter2D 未开启 useTriggers，且 ECollisionDemension.Ground 只查询
        /// TopdownSpatialHash（仅含 TopdownRigidbody），导致弩/弓等普通子弹的 AttackOnServer 永远不会命中作为触发器的九世球。
        /// 在 Bullet.Update 服务端帧末直接对归属玩家的活跃九世球做精确碰撞体与防穿隧线段检测，并复用同一去重集合。
        /// </summary>
        internal static void TryProcessBulletFrameOverlap(Bullet bullet)
        {
            if (!NetworkServer.active || bullet == null || !bullet.isCollisionEnabled)
            {
                return;
            }

            if (bullet.DestroyModule != null && bullet.DestroyModule.IsDestroyed)
            {
                return;
            }

            if (bullet.collosionType == Bullet.ECollisionTiming.None)
            {
                return;
            }

            if (!(bullet.NetworkOwner is PlayerAvatar player))
            {
                return;
            }

            if (!IsAllowedWeaponBullet(bullet))
            {
                return;
            }

            if (!OrbCombatManager.TryGetActiveOrbs(player.netId, out List<CharmOrbBehaviour> activeOrbs))
            {
                return;
            }

            for (int i = 0; i < activeOrbs.Count; i++)
            {
                CharmOrbBehaviour orb = activeOrbs[i];
                if (orb == null || orb.OwnerNetId != player.netId || orb.IsBusyInSpecial)
                {
                    continue;
                }

                if (IsBulletOverlappingOrb(bullet, orb))
                {
                    ApplyBulletHitToOrb(bullet, player, orb);
                }
            }
        }

        private static void ApplyBulletHitToOrb(Bullet bullet, PlayerAvatar player, CharmOrbBehaviour orb)
        {
            float speedMultiplier = string.Equals(bullet.damageId, "Weapon_DashAttack", StringComparison.Ordinal)
                ? ModConstants.OrbDashHitImpulseSpeedMultiplier
                : ModConstants.OrbHitImpulseSpeedMultiplier;
            Vector2 hitDir = ResolveBulletHitDirection(bullet, player);
            TryApplyHitToOrb(player, orb, bullet, bullet.SharedTarget, speedMultiplier, hitDir);
        }

        private static bool IsBulletOverlappingOrb(Bullet bullet, CharmOrbBehaviour orb)
        {
            Collider2D bulletCol = bullet.attackingCollider;
            CircleCollider2D orbCol = orb.OrbCollider;
            if (bulletCol != null && bulletCol.enabled && orbCol != null && orbCol.enabled)
            {
                ColliderDistance2D distance = bulletCol.Distance(orbCol);
                if (distance.isValid && distance.isOverlapped)
                {
                    return true;
                }
            }

            Vector2 bulletPos = bullet.transform.position;
            Vector2 orbPos = orb.transform.position;
            float hitRadius = orb.GetEffectiveWorldRadius() + ModConstants.BulletOrbHitPadding;
            float hitRadiusSq = hitRadius * hitRadius;
            if ((orbPos - bulletPos).sqrMagnitude <= hitRadiusSq)
            {
                return true;
            }

            // 防高速子弹单帧穿隧：沿飞行反方向回溯一小段（不超过已飞行距离）做点到线段距离检测
            BulletMoveModule moveModule = bullet.MoveModule;
            if (moveModule != null)
            {
                Vector3 rawDir = moveModule.CurMovingDirection;
                Vector2 moveDir = new Vector2(rawDir.x, rawDir.y);
                if (moveDir.sqrMagnitude > 0.0001f)
                {
                    moveDir.Normalize();
                    float traveled = Vector2.Distance(bulletPos, moveModule.BeginPosition);
                    float backStep = Mathf.Min(ModConstants.BulletOrbSweepMaxBackStep, traveled);
                    if (backStep > 0.02f)
                    {
                        Vector2 segStart = bulletPos - moveDir * backStep;
                        if (PointToSegmentDistanceSquared(orbPos, segStart, bulletPos) <= hitRadiusSq)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static float PointToSegmentDistanceSquared(Vector2 point, Vector2 segA, Vector2 segB)
        {
            Vector2 ab = segB - segA;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.000001f)
            {
                return (point - segA).sqrMagnitude;
            }

            float t = Mathf.Clamp01(Vector2.Dot(point - segA, ab) / lenSq);
            Vector2 closest = segA + ab * t;
            return (point - closest).sqrMagnitude;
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
            // [源码] BulletMoveModule_UniformVector2.cs:254-268 仅旋转 TopdownActor.body 而不旋转根节点 transform，
            // 不能使用 bullet.transform.right；应优先取 BulletMoveModule.CurMovingDirection（与 Bullet.AttackOnServer 一致）。
            if (bullet != null)
            {
                BulletMoveModule moveModule = bullet.MoveModule;
                if (moveModule != null)
                {
                    Vector3 moveDir = moveModule.CurMovingDirection;
                    Vector2 dir = new Vector2(moveDir.x, moveDir.y);
                    if (dir.sqrMagnitude > 0.0001f)
                    {
                        return dir.normalized;
                    }

                    Vector3 delta = moveModule.EndPosition - moveModule.BeginPosition;
                    Vector2 delta2 = new Vector2(delta.x, delta.y);
                    if (delta2.sqrMagnitude > 0.0001f)
                    {
                        return delta2.normalized;
                    }
                }

                if (bullet.TryGetComponent<Rigidbody2D>(out Rigidbody2D rb) &&
                    rb.linearVelocity.sqrMagnitude > 0.0001f)
                {
                    return rb.linearVelocity.normalized;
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

    // [源码] Bullet.cs:362 服务端 Update 推进移动并执行碰撞；因原版 ContactFilter2D 默认忽略触发器，在此补齐子弹与九世球的重叠判定。
    [HarmonyPatch(typeof(Bullet), "Update")]
    internal static class BulletUpdateOrbOverlapPatch
    {
        private static void Postfix(Bullet __instance)
        {
            try
            {
                OrbWeaponHitPatch.TryProcessBulletFrameOverlap(__instance);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} Bullet.Update 补丁异常 (bullet={(__instance != null ? __instance.name : "null")}): {ex}");
            }
        }
    }
}
