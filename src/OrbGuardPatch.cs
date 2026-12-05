using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mirror;
using UnityEngine;

namespace alcharmnine
{
    // 反编译核实：原版剑盾右键 -> 动画事件 WeaponControlAnimator.StartGuard -> WeaponControllerSimple.StartGuard
    // （isServer 内）-> UnitAvatar.ActivateGuard(190f, ...)。护盾为 190° 扇形，仅按伤害方向点积判定格挡，
    // 无显式作用半径。这里仅对装备 CHARM 的玩家把角度提升为 360°，并在护盾刚生效时推球（仅服务端）。
    [HarmonyPatch(typeof(UnitAvatar), nameof(UnitAvatar.ActivateGuard))]
    internal static class OrbGuardPatch
    {
        private static float _measuredVisualGuardRadius;
        private static bool _hasMeasuredVisualGuardRadius;

        internal static float GetEffectiveGuardRadius()
        {
            float baseRadius = _hasMeasuredVisualGuardRadius
                ? _measuredVisualGuardRadius
                : ModConstants.OrbGuardFallbackRadius;
            return baseRadius * ModConstants.OrbGuardRadiusScaleMultiplier;
        }

        internal static void TryRecordVisualGuardRadius(RectTransform ringRect)
        {
            if (_hasMeasuredVisualGuardRadius || ringRect == null)
            {
                return;
            }

            float worldDiameter = ringRect.rect.width * Mathf.Abs(ringRect.lossyScale.x);
            float worldRadius = worldDiameter * 0.5f;
            if (worldRadius >= ModConstants.OrbGuardMeasuredRadiusMin &&
                worldRadius <= ModConstants.OrbGuardMeasuredRadiusMax)
            {
                _measuredVisualGuardRadius = worldRadius;
                _hasMeasuredVisualGuardRadius = true;
            }
        }

        internal static void ClearMeasuredGuardRadius()
        {
            _measuredVisualGuardRadius = 0f;
            _hasMeasuredVisualGuardRadius = false;
        }

        private static bool IsCharmPlayer(UnitAvatar unit, out PlayerAvatar player)
        {
            player = unit as PlayerAvatar;
            if (player == null)
            {
                return false;
            }

            WeaponControllerSimple wcs = player.GetComponent<WeaponControllerSimple>();
            return wcs != null && wcs.currentWeapon != null && ModConstants.IsCharmWeapon(wcs.currentWeapon.entityId);
        }

        private static void Prefix(UnitAvatar __instance, ref float angle, out bool __state)
        {
            __state = __instance != null && __instance.isGuardEnabled;
            try
            {
                if (__instance == null || !NetworkServer.active || angle < ModConstants.GuardOverrideMinAngle)
                {
                    return;
                }

                if (IsCharmPlayer(__instance, out _))
                {
                    angle = ModConstants.GuardFullAngle;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 护盾 360° 覆盖异常 (unit={(__instance != null ? __instance.name : "null")}, netId={(__instance != null ? __instance.netId : 0u)}): {ex}");
            }
        }

        private static void Postfix(UnitAvatar __instance, float angle, bool __state)
        {
            try
            {
                if (__instance == null || !NetworkServer.active || __state || !__instance.isGuardEnabled)
                {
                    return;
                }

                if (angle < ModConstants.GuardOverrideMinAngle || !IsCharmPlayer(__instance, out PlayerAvatar player))
                {
                    return;
                }

                int pushed = OrbCombatManager.PushOrbsByGuardServerside(player, GetEffectiveGuardRadius());
                if (ModConstants.EnableVerboseCombatLogs)
                {
                    Debug.Log($"{ModConstants.LogPrefix} 360° 护盾生效 (owner={player.netId})：推动 {pushed} 个球。");
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 护盾推球异常 (unit={(__instance != null ? __instance.name : "null")}, netId={(__instance != null ? __instance.netId : 0u)}): {ex}");
            }
        }
    }

    // 为 CHARM 的 360° 防御环施加淡蓝 ↔ 蓝色互相渐变效果
    [HarmonyPatch(typeof(UI_ShieldDefenseRange), "LateUpdate")]
    internal static class CharmGuardRingColorPatch
    {
        private static AccessTools.FieldRef<UI_ShieldDefenseRange, UnitAvatar> _ownerRef;
        private static bool _ownerRefResolved;
        private static readonly ConditionalWeakTable<PlayerAvatar, WeaponControllerSimple> ControllerCache =
            new ConditionalWeakTable<PlayerAvatar, WeaponControllerSimple>();

        private static UnitAvatar TryGetOwner(UI_ShieldDefenseRange ui)
        {
            if (!_ownerRefResolved)
            {
                _ownerRefResolved = true;
                try
                {
                    FieldInfo field = AccessTools.Field(typeof(UI_ShieldDefenseRange), "owner");
                    if (field != null && typeof(UnitAvatar).IsAssignableFrom(field.FieldType))
                    {
                        _ownerRef = AccessTools.FieldRefAccess<UI_ShieldDefenseRange, UnitAvatar>(field);
                    }
                    else
                    {
                        Debug.LogError($"{ModConstants.LogPrefix} UI_ShieldDefenseRange.owner 字段缺失或类型不匹配，防御环渐变已降级跳过。");
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"{ModConstants.LogPrefix} 解析 UI_ShieldDefenseRange.owner 反射字段失败: {ex}");
                }
            }

            return _ownerRef != null ? _ownerRef(ui) : null;
        }

        private static WeaponControllerSimple GetCachedController(PlayerAvatar player)
        {
            if (ControllerCache.TryGetValue(player, out WeaponControllerSimple cached) && cached != null)
            {
                return cached;
            }

            WeaponControllerSimple wcs = player.GetComponent<WeaponControllerSimple>();
            if (wcs != null)
            {
                ControllerCache.Remove(player);
                ControllerCache.Add(player, wcs);
            }
            return wcs;
        }

        private static void Postfix(UI_ShieldDefenseRange __instance)
        {
            try
            {
                if (__instance == null)
                {
                    return;
                }

                UnitAvatar owner = TryGetOwner(__instance);
                PlayerAvatar player = owner as PlayerAvatar;
                bool isCharm = false;
                if (player != null)
                {
                    WeaponControllerSimple wcs = GetCachedController(player);
                    isCharm = wcs != null && wcs.currentWeapon != null && ModConstants.IsCharmWeapon(wcs.currentWeapon.entityId);
                }

                if (isCharm)
                {
                    if (__instance.l != null)
                    {
                        OrbGuardPatch.TryRecordVisualGuardRadius(__instance.l.rectTransform);
                    }

                    float phase = 0.5f + 0.5f * Mathf.Sin(Time.time * ModConstants.GuardRingGradientSpeed);
                    Color colorL = Color.Lerp(ModConstants.GuardRingLightBlueColor, ModConstants.GuardRingDeepBlueColor, phase);
                    Color colorR = Color.Lerp(ModConstants.GuardRingLightBlueColor, ModConstants.GuardRingDeepBlueColor, 1f - phase);
                    if (__instance.l != null)
                    {
                        __instance.l.color = colorL;
                    }
                    if (__instance.r != null)
                    {
                        __instance.r.color = colorR;
                    }
                }
                else
                {
                    if (__instance.l != null && __instance.l.color != Color.white)
                    {
                        __instance.l.color = Color.white;
                    }
                    if (__instance.r != null && __instance.r.color != Color.white)
                    {
                        __instance.r.color = Color.white;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 防御环渐变着色异常 (ui={(__instance != null ? __instance.name : "null")}): {ex}");
            }
        }
    }
}
