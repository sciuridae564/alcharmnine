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
        private static Texture2D _fallbackPlaceholderTex;
        private static Sprite _fallbackPlaceholderSprite;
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
                ModConstants.NineLivesLinkerRarity,
                ModConstants.NineLivesLinkerMaxLevel,
                ModConstants.NineLivesLinkerCost,
                ModConstants.NineLivesLinkerSapphirePrice,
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
                ModConstants.GravityAttractorRarity,
                ModConstants.GravityAttractorMaxLevel,
                ModConstants.GravityAttractorCost,
                ModConstants.GravityAttractorSapphirePrice,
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
                ModConstants.NineLivesWarpRarity,
                ModConstants.NineLivesWarpMaxLevel,
                ModConstants.NineLivesWarpCost,
                ModConstants.NineLivesWarpSapphirePrice,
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

            // 已注册进 ItemDatabase 的实体无法反注册，卸载时禁用并回退图标/清预制体引用，避免销毁实体导致数据库悬空引用
            Sprite dummyIcon = ItemDatabase.GetDummyIconSprite();
            for (int i = 0; i < RegisteredItems.Count; i++)
            {
                ItemEntity item = RegisteredItems[i];
                if (item != null)
                {
                    item.activeType = EItemActiveType.Disabled;
                    item.cannotBeReward = true;
                    item.icon = dummyIcon;
                    item.iconInWorld = dummyIcon;
                    item.resourcePrefab = null;
                }
            }
            RegisteredItems.Clear();

            if (_fallbackPlaceholderSprite != null)
            {
                Object.Destroy(_fallbackPlaceholderSprite);
                _fallbackPlaceholderSprite = null;
            }
            if (_fallbackPlaceholderTex != null)
            {
                Object.Destroy(_fallbackPlaceholderTex);
                _fallbackPlaceholderTex = null;
            }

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
            if (icon == null)
            {
                Debug.LogWarning($"{ModConstants.LogPrefix} 神器 {assetName} 图标加载失败 ({iconPath})，降级使用占位图标。");
                icon = GetFallbackIconSprite();
            }

            ItemEntity entity = ScriptableObject.CreateInstance<ItemEntity>();
            entity.name = assetName;
            entity.id = itemId;
            entity.activeType = EItemActiveType.Default;
            entity.type = EItemType.Charm;
            entity.rarity = rarity;
            entity.categories = new List<string> { ModConstants.ArtifactMysticCategoryId };
            entity.cost = cost;
            entity.sapphirePrice = sapphirePrice;
            entity.aName = new LocalizedString(nameKey);
            entity.aFlavorText = new LocalizedString(flavorKey);
            entity.icon = icon;
            entity.iconInWorld = icon;
            entity.resourcePrefab = prefabSlot;

            ItemDatabase.Register(entity);
            RegisteredItems.Add(entity);

            Debug.Log($"{ModConstants.LogPrefix} 已注册神器 {assetName} (id={itemId}, rarity={rarity}, maxLevel={maxLevel}, icon={(icon != null ? iconPath : "fallback")})。");
        }

        private static Sprite GetFallbackIconSprite()
        {
            Sprite dummy = ItemDatabase.GetDummyIconSprite();
            if (dummy != null)
            {
                return dummy;
            }

            if (_fallbackPlaceholderSprite != null)
            {
                return _fallbackPlaceholderSprite;
            }

            _fallbackPlaceholderTex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            _fallbackPlaceholderTex.filterMode = FilterMode.Point;
            Color[] pixels = new Color[16 * 16];
            Color fill = new Color(0.75f, 0.85f, 1f, 1f);
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = fill;
            }
            _fallbackPlaceholderTex.SetPixels(pixels);
            _fallbackPlaceholderTex.Apply(false, true);
            _fallbackPlaceholderSprite = Sprite.Create(
                _fallbackPlaceholderTex,
                new Rect(0f, 0f, 16f, 16f),
                new Vector2(0.5f, 0.5f),
                ModConstants.ArtifactIconPpu);
            return _fallbackPlaceholderSprite;
        }
    }
}
