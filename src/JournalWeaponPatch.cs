using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace alcharmnine
{
    [HarmonyPatch(typeof(UI_JournalContent_Weapon), nameof(UI_JournalContent_Weapon.RefreshWeapons))]
    internal static class JournalWeaponPatch
    {
        private static void Prefix(UI_JournalContent_Weapon __instance)
        {
            try
            {
                if (__instance == null || __instance.baseWeaponDatas == null)
                {
                    return;
                }

                WeaponEntity charmWeapon = WeaponDatabase.FindWeaponById(ModConstants.BaseWeaponId);
                if (charmWeapon == null)
                {
                    return;
                }

                List<UI_JournalContent_Weapon.BaseWeaponData> list = __instance.baseWeaponDatas;
                for (int i = 0; i < list.Count; i++)
                {
                    UI_JournalContent_Weapon.BaseWeaponData existing = list[i];
                    if (existing != null && existing.weaponEntity != null && existing.weaponEntity.id == ModConstants.BaseWeaponId)
                    {
                        existing.weaponEntity = charmWeapon;
                        existing.unlockKey = string.Empty;
                        return;
                    }
                }

                list.Add(new UI_JournalContent_Weapon.BaseWeaponData
                {
                    weaponEntity = charmWeapon,
                    unlockKey = string.Empty
                });

                Debug.Log($"{ModConstants.LogPrefix} 已将 CHARM 加入日志武器图鉴。");
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 注入日志武器图鉴失败: {ex}");
            }
        }
    }
}
