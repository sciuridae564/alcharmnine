using System;
using System.Collections.Generic;
using HarmonyLib;
using Mirror;
using UnityEngine;

namespace alcharmnine
{
    /// <summary>
    /// 装备 CHARM 武器时，屏蔽原版剑盾专属神器（如还击剑碎片等）进入掉落权重池。
    /// </summary>
    [HarmonyPatch(typeof(GridInventory), nameof(GridInventory.GetItemDropWeight))]
    internal static class CharmBlockVanillaSwordShieldArtifactPatch
    {
        private static void Postfix(GridInventory __instance, ItemEntity entity, ref int __result)
        {
            try
            {
                if (__result <= 0 || __instance == null || entity == null || entity.resourcePrefab == null)
                {
                    return;
                }

                if (ModConstants.IsModArtifact(entity.id))
                {
                    return;
                }

                WeaponControllerSimple wcs = __instance.GetComponentInParent<WeaponControllerSimple>();
                if (wcs == null || wcs.currentWeapon == null || !ModConstants.IsCharmWeapon(wcs.currentWeapon.entityId))
                {
                    return;
                }

                if (entity.resourcePrefab.TryGetComponent<Charm_Basic>(out Charm_Basic charm) &&
                    charm.isWeaponRelatedCharm &&
                    charm.relatedWeapon == EWeaponType.SwordAndShield)
                {
                    __result = 0;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 屏蔽剑盾专属神器掉落权重异常 (item={(entity != null ? entity.name : "null")}): {ex}");
            }
        }
    }

    /// <summary>
    /// 装备 CHARM 武器时，非石板塞菲莱特的每个奖励槽位额外有 3% 独立概率替换为 3 件 CHARM 专属神器之一。
    /// [源码] Sephirite.cs:31, 443, 450：rewards 为 Mirror SyncList&lt;SephiriteRewardMetadata&gt;，
    /// GenerateItems 内仅生成随机 instanceID 并写入 rewards 后置 NetworkisGenerated = true，未预绑定实体对象或发额外 RPC；
    /// 在 Postfix 服务端原地替换 rewards[i] 会由 SyncList 自动同步至客户端。
    /// </summary>
    [HarmonyPatch(typeof(Sephirite), nameof(Sephirite.GenerateItems))]
    internal static class CharmArtifactBonusRollPatch
    {
        private static void Postfix(Sephirite __instance, GameObject actor)
        {
            try
            {
                if (!NetworkServer.active || __instance == null || actor == null)
                {
                    return;
                }

                if (__instance.type == Sephirite.Type.TABLET || __instance.type == Sephirite.Type.TABLET_BOSS)
                {
                    return;
                }

                if (__instance.rewards == null || __instance.rewards.Count == 0)
                {
                    return;
                }

                WeaponControllerSimple wcs = actor.GetComponentInParent<WeaponControllerSimple>();
                if (wcs == null || wcs.currentWeapon == null || !ModConstants.IsCharmWeapon(wcs.currentWeapon.entityId))
                {
                    return;
                }

                PlayerAvatar player = actor.GetComponentInParent<PlayerAvatar>();
                GridInventory inventory = player != null && player.Inventory != null
                    ? player.Inventory
                    : actor.GetComponentInChildren<GridInventory>();

                HashSet<int> existingIds = new HashSet<int>();
                for (int i = 0; i < __instance.rewards.Count; i++)
                {
                    existingIds.Add(__instance.rewards[i].entityID);
                }

                List<int> candidates = new List<int>(ModConstants.CharmArtifactItemIds.Length);
                for (int i = 0; i < __instance.rewards.Count; i++)
                {
                    SephiriteRewardMetadata slot = __instance.rewards[i];
                    if (ModConstants.IsModArtifact(slot.entityID))
                    {
                        continue;
                    }

                    if (UnityEngine.Random.value >= ModConstants.CharmArtifactBonusRollChance)
                    {
                        continue;
                    }

                    candidates.Clear();
                    for (int k = 0; k < ModConstants.CharmArtifactItemIds.Length; k++)
                    {
                        int id = ModConstants.CharmArtifactItemIds[k];
                        if (existingIds.Contains(id))
                        {
                            continue;
                        }

                        ItemEntity item = ItemDatabase.FindItemById(id);
                        if (CanOfferCharmArtifact(item, player, inventory))
                        {
                            candidates.Add(id);
                        }
                    }

                    if (candidates.Count == 0)
                    {
                        break;
                    }

                    int chosenId = candidates[UnityEngine.Random.Range(0, candidates.Count)];
                    existingIds.Remove(slot.entityID);
                    existingIds.Add(chosenId);
                    __instance.rewards[i] = new SephiriteRewardMetadata(slot.instanceID, chosenId);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 塞菲莱特 CHARM 专属神器额外 3% 概率补丁异常 (sephirite={(__instance != null ? __instance.name : "null")}, actor={(actor != null ? actor.name : "null")}): {ex}");
            }
        }

        // [源码] 对齐 Sephirite.cs:296, 321-356 的合法性、满级去重与掉落权重过滤
        private static bool CanOfferCharmArtifact(ItemEntity item, PlayerAvatar player, GridInventory inventory)
        {
            if (item == null || item.activeType != EItemActiveType.Default || item.cannotBeReward)
            {
                return false;
            }

            if (player != null && item.IsDisabledFor(player))
            {
                return false;
            }

            if (item.resourcePrefab == null || !item.resourcePrefab.TryGetComponent<Charm_Basic>(out Charm_Basic charmPrefab))
            {
                return false;
            }

            if (inventory != null)
            {
                if (inventory.HasItem(item, out _, out _, out _))
                {
                    if (inventory.uniquePairCount > 0)
                    {
                        foreach (Charm_Basic owned in inventory.charms.Values)
                        {
                            if (owned != null && owned.Item != null && owned.Item.EntityID == item.id)
                            {
                                if (owned.IsUniquePairLevelMaxed)
                                {
                                    return false;
                                }
                                break;
                            }
                        }
                    }
                    else if (charmPrefab.isUniqueEffect)
                    {
                        return false;
                    }
                }

                if (inventory.GetItemDropWeight(item) <= 0)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
