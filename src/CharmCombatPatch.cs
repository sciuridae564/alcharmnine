using System;
using HarmonyLib;
using UnityEngine;

namespace alcharmnine
{
    internal static class CharmCombatUtil
    {
        public static bool IsCharmController(WeaponControllerSimple controller)
        {
            return controller != null
                && controller.currentWeapon != null
                && ModConstants.IsCharmWeapon(controller.currentWeapon.entityId);
        }

        public static bool IsCharmUnit(UnitAvatar unit)
        {
            if (unit == null)
            {
                return false;
            }
            return IsCharmController(unit.GetComponent<WeaponControllerSimple>());
        }
    }

    // 仅保留系统边界补丁：抑制原版 MeleeCollision 的默认挥击特效，改由 WeaponSimple_Charm 自主生成纯白像素刀光。
    // 连段循环、冲刺攻击、360° 护盾、特殊攻击与手持姿态已全部收敛至独立的 WeaponSimple_Charm 子类，不再拦截原版剑盾。
    [HarmonyPatch(typeof(MeleeCollision), "UserCode_RpcSpawn__UnitAvatar__Boolean__Vector2__Vector2__Single__Single__Single")]
    internal static class CharmMeleeCollisionFxSuppressPatch
    {
        private static bool Prefix(UnitAvatar owner)
        {
            try
            {
                return !CharmCombatUtil.IsCharmUnit(owner);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} melee fx suppress error (owner={(owner != null ? owner.name : "null")}, netId={(owner != null ? owner.netId : 0u)}): {ex}");
                return true;
            }
        }
    }
}
