using System;
using HarmonyLib;
using UnityEngine;

namespace alcharmnine
{
    internal sealed class CharmRackMarker : MonoBehaviour
    {
    }

    [HarmonyPatch(typeof(Interactable), "Awake")]
    internal static class TrainingRackPatch
    {
        private static readonly Vector3 LeftRackOffset = new Vector3(ModConstants.TrainingRackOffsetX, 0f, 0f);
        private static bool _isCloning;

        public static void CleanupSpawnedRacks()
        {
            try
            {
                CharmRackMarker[] markers = UnityEngine.Object.FindObjectsByType<CharmRackMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < markers.Length; i++)
                {
                    if (markers[i] != null)
                    {
                        UnityEngine.Object.Destroy(markers[i].gameObject);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{ModConstants.LogPrefix} 清理训练场 CHARM 武器架警告: {ex.Message}");
            }
        }

        private static void Postfix(Interactable __instance)
        {
            if (_isCloning || __instance == null)
            {
                return;
            }

            TownWeaponStand stand = __instance as TownWeaponStand;
            if (stand == null || stand.GetComponent<CharmRackMarker>() != null)
            {
                return;
            }

            try
            {
                if (stand.weapon == null || stand.weapon.id == ModConstants.BaseWeaponId)
                {
                    return;
                }

                if (!IsSwordAndShieldWeapon(stand.weapon))
                {
                    return;
                }

                WeaponEntity charmWeapon = WeaponDatabase.FindWeaponById(ModConstants.BaseWeaponId);
                if (charmWeapon == null)
                {
                    return;
                }

                Transform parent = stand.transform.parent;
                if (HasCharmRackUnder(parent))
                {
                    return;
                }

                Vector3 spawnPosition = stand.transform.position + LeftRackOffset;
                _isCloning = true;
                GameObject cloneObj;
                try
                {
                    cloneObj = UnityEngine.Object.Instantiate(
                        stand.gameObject,
                        spawnPosition,
                        stand.transform.rotation,
                        parent);
                }
                finally
                {
                    _isCloning = false;
                }

                cloneObj.name = "TownWeaponStand-CHARM";
                cloneObj.AddComponent<CharmRackMarker>();

                TownWeaponStand cloneStand = cloneObj.GetComponent<TownWeaponStand>();
                if (cloneStand == null)
                {
                    UnityEngine.Object.Destroy(cloneObj);
                    return;
                }

                Sprite templateIcon = stand.weapon.icon;
                cloneStand.weapon = charmWeapon;
                ReplaceStandIconSprite(cloneObj, templateIcon, charmWeapon.icon);

                Debug.Log(
                    $"{ModConstants.LogPrefix} 已在综合训练场生成 CHARM 武器架 (pos={spawnPosition}, ref={stand.name})。");
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 生成 TownWeaponStand-CHARM 失败 (stand={(stand != null ? stand.name : "null")}, weaponId={(stand != null && stand.weapon != null ? stand.weapon.id : -1)}): {ex}");
            }
        }

        private static void ReplaceStandIconSprite(GameObject standObj, Sprite templateIcon, Sprite charmIcon)
        {
            if (charmIcon == null)
            {
                return;
            }

            SpriteRenderer[] renderers = standObj.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                if (sr == null)
                {
                    continue;
                }

                string objName = sr.gameObject.name;
                if (string.Equals(objName, "Sword", StringComparison.OrdinalIgnoreCase))
                {
                    sr.sprite = charmIcon;
                    Vector3 pos = sr.transform.localPosition;
                    float liftY = charmIcon.bounds.size.y * ModConstants.TrainingRackSpriteLiftRatio;
                    sr.transform.localPosition = new Vector3(0f, pos.y + liftY, pos.z);
                }
                else if (string.Equals(objName, "Shield", StringComparison.OrdinalIgnoreCase))
                {
                    sr.gameObject.SetActive(false);
                }
            }
        }

        private static bool IsSwordAndShieldWeapon(WeaponEntity entity)
        {
            if (entity == null)
            {
                return false;
            }

            if (entity.id == WeaponRegistry.SwordAndShieldTemplateId)
            {
                return true;
            }

            if (entity.mainWeaponPrefab == null)
            {
                return false;
            }

            WeaponSimple simple = entity.mainWeaponPrefab.GetComponent<WeaponSimple>();
            return simple != null && simple.weaponType == EWeaponType.SwordAndShield;
        }

        private static bool HasCharmRackUnder(Transform parent)
        {
            if (parent != null)
            {
                return parent.GetComponentInChildren<CharmRackMarker>(true) != null;
            }

            return UnityEngine.Object.FindAnyObjectByType<CharmRackMarker>() != null;
        }
    }
}
