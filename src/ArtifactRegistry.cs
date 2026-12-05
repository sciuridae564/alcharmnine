using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace alcharmnine
{
    internal static class ArtifactRegistry
    {
        private static GameObject _prefabContainer;
        private static GameObject _nineLivesPrefab;
        private static GameObject _gravityPrefab;
        private static GameObject _warpPrefab;
        private static readonly List<ItemEntity> RegisteredItems = new List<ItemEntity>();

        public static void RegisterArtifacts(WorkshopModContext context)
        {
            EnsureContainer();

            RegisterSingleArtifact<Charm_NineLivesLinker>(
                context,
                ModConstants.NineLivesLinkerItemId,
                "Charm_NineLivesLinker",
                ModConstants.NineLivesLinkerPrefabKey,
                ModConstants.NineLivesLinkerNameKey,
                ModConstants.NineLivesLinkerFlavorKey,
                ModConstants.NineLivesLinkerEffectKey,
                ModConstants.NineLivesLinkerIconPath,
                EItemRarity.Rare,
                3,
                150,
                5,
                ref _nineLivesPrefab);

            RegisterSingleArtifact<Charm_GravityAttractor>(
                context,
                ModConstants.GravityAttractorItemId,
                "Charm_GravityAttractor",
                ModConstants.GravityAttractorPrefabKey,
                ModConstants.GravityAttractorNameKey,
                ModConstants.GravityAttractorFlavorKey,
                ModConstants.GravityAttractorEffectKey,
                ModConstants.GravityAttractorIconPath,
                EItemRarity.Rare,
                3,
                150,
                5,
                ref _gravityPrefab);

            RegisterSingleArtifact<Charm_NineLivesWarp>(
                context,
                ModConstants.NineLivesWarpItemId,
                "Charm_NineLivesWarp",
                ModConstants.NineLivesWarpPrefabKey,
                ModConstants.NineLivesWarpNameKey,
                ModConstants.NineLivesWarpFlavorKey,
                ModConstants.NineLivesWarpEffectKey,
                ModConstants.NineLivesWarpIconPath,
                EItemRarity.Rare,
                4,
                150,
                5,
                ref _warpPrefab);
        }

        public static void EnsurePrefabsRegistered()
        {
            if (_nineLivesPrefab != null)
            {
                HorayModAPI.RegisterNetworkPrefab(_nineLivesPrefab, ModConstants.NineLivesLinkerPrefabKey);
            }

            if (_gravityPrefab != null)
            {
                HorayModAPI.RegisterNetworkPrefab(_gravityPrefab, ModConstants.GravityAttractorPrefabKey);
            }

            if (_warpPrefab != null)
            {
                HorayModAPI.RegisterNetworkPrefab(_warpPrefab, ModConstants.NineLivesWarpPrefabKey);
            }
        }

        public static void UnregisterAndCleanup()
        {
            if (_nineLivesPrefab != null)
            {
                HorayModAPI.UnregisterNetworkPrefab(_nineLivesPrefab);
                Object.Destroy(_nineLivesPrefab);
                _nineLivesPrefab = null;
            }

            if (_gravityPrefab != null)
            {
                HorayModAPI.UnregisterNetworkPrefab(_gravityPrefab);
                Object.Destroy(_gravityPrefab);
                _gravityPrefab = null;
            }

            if (_warpPrefab != null)
            {
                HorayModAPI.UnregisterNetworkPrefab(_warpPrefab);
                Object.Destroy(_warpPrefab);
                _warpPrefab = null;
            }

            for (int i = 0; i < RegisteredItems.Count; i++)
            {
                if (RegisteredItems[i] != null)
                {
                    Object.Destroy(RegisteredItems[i]);
                }
            }
            RegisteredItems.Clear();

            if (_prefabContainer != null)
            {
                Object.Destroy(_prefabContainer);
                _prefabContainer = null;
            }
        }

        private static void EnsureContainer()
        {
            if (_prefabContainer != null)
            {
                return;
            }

            _prefabContainer = new GameObject("Alcharmnine_ArtifactPrefabContainer");
            _prefabContainer.SetActive(false);
            Object.DontDestroyOnLoad(_prefabContainer);
        }

        private static void RegisterSingleArtifact<TCharm>(
            WorkshopModContext context,
            int itemId,
            string assetName,
            string prefabKey,
            string nameKey,
            string flavorKey,
            string effectKey,
            string iconPath,
            EItemRarity rarity,
            int maxLevel,
            int cost,
            int sapphirePrice,
            ref GameObject prefabSlot) where TCharm : Charm_Basic
        {
            if (ItemDatabase.FindItemById(itemId) != null)
            {
                EnsurePrefabsRegistered();
                return;
            }

            if (prefabSlot == null)
            {
                GameObject go = new GameObject(assetName + "_Prefab");
                go.transform.SetParent(_prefabContainer.transform, false);
                go.SetActive(true);

                go.AddComponent<NetworkIdentity>();
                TCharm charm = go.AddComponent<TCharm>();
                charm.maxLevel = maxLevel;
                charm.isWeaponRelatedCharm = false;
                charm.effectsString = new LocalizedString[] { new LocalizedString(effectKey) };

                HorayModAPI.RegisterNetworkPrefab(go, prefabKey);
                prefabSlot = go;
            }

            Sprite icon = SpriteLoader.LoadPixelSprite(
                context,
                iconPath,
                ModConstants.ArtifactIconPpu,
                new Vector2(0.5f, 0.5f));

            ItemEntity entity = ScriptableObject.CreateInstance<ItemEntity>();
            entity.name = assetName;
            entity.id = itemId;
            entity.activeType = EItemActiveType.Default;
            entity.type = EItemType.Charm;
            entity.rarity = rarity;
            entity.cost = cost;
            entity.sapphirePrice = sapphirePrice;
            entity.aName = new LocalizedString(nameKey);
            entity.aFlavorText = new LocalizedString(flavorKey);
            entity.icon = icon;
            entity.iconInWorld = icon;
            entity.resourcePrefab = prefabSlot;

            ItemDatabase.Register(entity);
            RegisteredItems.Add(entity);

            Debug.Log($"{ModConstants.LogPrefix} 已注册神器 {assetName} (id={itemId}, rarity={rarity}, maxLevel={maxLevel}, icon={(icon != null ? iconPath : "null")})。");
        }
    }
}
