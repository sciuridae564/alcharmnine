using System;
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
                Debug.LogError($"{ModConstants.LogPrefix} 护盾 360° 覆盖异常: {ex}");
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

                int pushed = OrbCombatManager.PushOrbsByGuardServerside(player, ModConstants.OrbGuardFallbackRadius);
                Debug.Log($"{ModConstants.LogPrefix} 360° 护盾生效：推动 {pushed} 个球。");
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 护盾推球异常: {ex}");
            }
        }
    }

    // 为 CHARM 的 360° 防御环施加淡蓝 ↔ 蓝色互相渐变效果
    [HarmonyPatch(typeof(UI_ShieldDefenseRange), "LateUpdate")]
    internal static class CharmGuardRingColorPatch
    {
        private static readonly AccessTools.FieldRef<UI_ShieldDefenseRange, UnitAvatar> OwnerRef =
            AccessTools.FieldRefAccess<UI_ShieldDefenseRange, UnitAvatar>("owner");

        private static void Postfix(UI_ShieldDefenseRange __instance)
        {
            try
            {
                if (__instance == null)
                {
                    return;
                }

                UnitAvatar owner = OwnerRef(__instance);
                PlayerAvatar player = owner as PlayerAvatar;
                bool isCharm = false;
                if (player != null)
                {
                    WeaponControllerSimple wcs = player.GetComponent<WeaponControllerSimple>();
                    isCharm = wcs != null && wcs.currentWeapon != null && ModConstants.IsCharmWeapon(wcs.currentWeapon.entityId);
                }

                if (isCharm)
                {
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
                Debug.LogError($"{ModConstants.LogPrefix} 防御环渐变着色异常: {ex}");
            }
        }
    }
}
