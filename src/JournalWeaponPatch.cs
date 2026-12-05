using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace alcharmnine
{
    [HarmonyPatch(typeof(UI_JournalContent_Weapon), nameof(UI_JournalContent_Weapon.RefreshWeapons))]
    internal static class JournalWeaponPatch
    {
        public static void CleanupInjectedEntries()
        {
            try
            {
                UI_JournalContent_Weapon[] journals = UnityEngine.Object.FindObjectsByType<UI_JournalContent_Weapon>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < journals.Length; i++)
                {
                    List<UI_JournalContent_Weapon.BaseWeaponData> list = journals[i] != null ? journals[i].baseWeaponDatas : null;
                    if (list == null)
                    {
                        continue;
                    }

                    for (int j = list.Count - 1; j >= 0; j--)
                    {
                        if (list[j] != null && list[j].weaponEntity != null && ModConstants.IsCharmWeapon(list[j].weaponEntity.id))
                        {
                            list.RemoveAt(j);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{ModConstants.LogPrefix} 清理日志武器图鉴注入项警告: {ex.Message}");
            }
        }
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
                Debug.LogError($"{ModConstants.LogPrefix} 注入日志武器图鉴失败 (journal={(__instance != null ? __instance.name : "null")}): {ex}");
            }
        }
    }
}
