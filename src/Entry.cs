using System;
using HarmonyLib;
using UnityEngine;

namespace alcharmnine
{
    public class Entry : WorkshopModBase
    {
        private string _harmonyId;
        private Harmony _harmony;

        public Entry()
        {
        }

        protected override void OnModLoaded()
        {
            _harmonyId = Context != null && Context.Definition != null && !string.IsNullOrEmpty(Context.Definition.ModId)
                ? Context.Definition.ModId
                : ModConstants.ModId;

            _harmony = new Harmony(_harmonyId);
            _harmony.UnpatchAll(_harmonyId);
            _harmony.PatchAll(typeof(Entry).Assembly);

            HorayModAPI.OnLocalizationReady -= HandleLocalizationReady;
            HorayModAPI.OnLocalizationReady += HandleLocalizationReady;

            HorayModAPI.OnLoadWeaponDatabase -= HandleLoadWeaponDatabase;
            HorayModAPI.OnLoadWeaponDatabase += HandleLoadWeaponDatabase;

            HorayModAPI.OnLoadItemDatabase -= HandleLoadItemDatabase;
            HorayModAPI.OnLoadItemDatabase += HandleLoadItemDatabase;

            HorayModAPI.OnAllDatabasesReady -= HandleAllDatabasesReady;
            HorayModAPI.OnAllDatabasesReady += HandleAllDatabasesReady;

            HorayModAPI.OnStartGameServerside -= HandleStartGameNetworkReady;
            HorayModAPI.OnStartGameServerside += HandleStartGameNetworkReady;

            HorayModAPI.OnStartGameClientside -= HandleStartGameNetworkReady;
            HorayModAPI.OnStartGameClientside += HandleStartGameNetworkReady;

            HorayModAPI.OnPlayerAvatarSpawnedServerside -= HandlePlayerAvatarSpawnedServerside;
            HorayModAPI.OnPlayerAvatarSpawnedServerside += HandlePlayerAvatarSpawnedServerside;

            Debug.Log($"{ModConstants.LogPrefix} OnModLoaded 完成 (modId={_harmonyId})。");
        }

        protected override void OnModUnloaded()
        {
            HorayModAPI.OnPlayerAvatarSpawnedServerside -= HandlePlayerAvatarSpawnedServerside;
            HorayModAPI.OnStartGameClientside -= HandleStartGameNetworkReady;
            HorayModAPI.OnStartGameServerside -= HandleStartGameNetworkReady;
            HorayModAPI.OnAllDatabasesReady -= HandleAllDatabasesReady;
            HorayModAPI.OnLoadItemDatabase -= HandleLoadItemDatabase;
            HorayModAPI.OnLoadWeaponDatabase -= HandleLoadWeaponDatabase;
            HorayModAPI.OnLocalizationReady -= HandleLocalizationReady;

            if (_harmony != null && !string.IsNullOrEmpty(_harmonyId))
            {
                _harmony.UnpatchAll(_harmonyId);
                _harmony = null;
            }

            OrbWeaponHitPatch.ClearAll();
            OrbCombatManager.ClearAll();
            OrbPrefabRegistry.UnregisterAndCleanup();
            OrbVisualBuilder.DisposeAll();
            CharmSlashFxBuilder.DisposeAll();
            ArtifactRegistry.UnregisterAndCleanup();
            WeaponRegistry.UnregisterAndCleanup();
            SpriteLoader.DisposeAll();

            Debug.Log($"{ModConstants.LogPrefix} OnModUnloaded 完成。");
        }

        private void HandleLocalizationReady(HorayModLocalizationContext localizationContext)
        {
            if (localizationContext == null)
            {
                return;
            }

            localizationContext.AddText("zh-CN", ModConstants.BaseWeaponNameKey, ModConstants.BaseWeaponNameZhCn);
            localizationContext.AddText("en-US", ModConstants.BaseWeaponNameKey, ModConstants.BaseWeaponNameEnUs);
            localizationContext.AddText("zh-CN", ModConstants.Tier2WeaponNameKey, ModConstants.Tier2WeaponNameZhCn);
            localizationContext.AddText("en-US", ModConstants.Tier2WeaponNameKey, ModConstants.Tier2WeaponNameEnUs);
            localizationContext.AddText("zh-CN", ModConstants.Tier3WeaponNameKey, ModConstants.Tier3WeaponNameZhCn);
            localizationContext.AddText("en-US", ModConstants.Tier3WeaponNameKey, ModConstants.Tier3WeaponNameEnUs);

            localizationContext.AddText("zh-CN", ModConstants.NineLivesLinkerNameKey, ModConstants.NineLivesLinkerNameZhCn);
            localizationContext.AddText("en-US", ModConstants.NineLivesLinkerNameKey, ModConstants.NineLivesLinkerNameEnUs);
            localizationContext.AddText("zh-CN", ModConstants.NineLivesLinkerFlavorKey, ModConstants.NineLivesLinkerFlavorZhCn);
            localizationContext.AddText("en-US", ModConstants.NineLivesLinkerFlavorKey, ModConstants.NineLivesLinkerFlavorEnUs);
            localizationContext.AddText("zh-CN", ModConstants.NineLivesLinkerEffectKey, ModConstants.NineLivesLinkerEffectZhCn);
            localizationContext.AddText("en-US", ModConstants.NineLivesLinkerEffectKey, ModConstants.NineLivesLinkerEffectEnUs);

            localizationContext.AddText("zh-CN", ModConstants.GravityAttractorNameKey, ModConstants.GravityAttractorNameZhCn);
            localizationContext.AddText("en-US", ModConstants.GravityAttractorNameKey, ModConstants.GravityAttractorNameEnUs);
            localizationContext.AddText("zh-CN", ModConstants.GravityAttractorFlavorKey, ModConstants.GravityAttractorFlavorZhCn);
            localizationContext.AddText("en-US", ModConstants.GravityAttractorFlavorKey, ModConstants.GravityAttractorFlavorEnUs);
            localizationContext.AddText("zh-CN", ModConstants.GravityAttractorEffectKey, ModConstants.GravityAttractorEffectZhCn);
            localizationContext.AddText("en-US", ModConstants.GravityAttractorEffectKey, ModConstants.GravityAttractorEffectEnUs);

            localizationContext.AddText("zh-CN", ModConstants.NineLivesWarpNameKey, ModConstants.NineLivesWarpNameZhCn);
            localizationContext.AddText("en-US", ModConstants.NineLivesWarpNameKey, ModConstants.NineLivesWarpNameEnUs);
            localizationContext.AddText("zh-CN", ModConstants.NineLivesWarpFlavorKey, ModConstants.NineLivesWarpFlavorZhCn);
            localizationContext.AddText("en-US", ModConstants.NineLivesWarpFlavorKey, ModConstants.NineLivesWarpFlavorEnUs);
            localizationContext.AddText("zh-CN", ModConstants.NineLivesWarpEffectKey, ModConstants.NineLivesWarpEffectZhCn);
            localizationContext.AddText("en-US", ModConstants.NineLivesWarpEffectKey, ModConstants.NineLivesWarpEffectEnUs);
        }

        private void HandleLoadWeaponDatabase()
        {
            try
            {
                WeaponRegistry.RegisterBaseWeapon(Context);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 注册武器时发生异常: {ex}");
            }
        }

        private void HandleLoadItemDatabase()
        {
            try
            {
                ArtifactRegistry.RegisterArtifacts(Context);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 注册神器时发生异常: {ex}");
            }
        }

        private void HandleAllDatabasesReady()
        {
            OrbPrefabRegistry.EnsureRegistered();
            WeaponRegistry.EnsureWeaponPrefabRegistered();
            ArtifactRegistry.EnsurePrefabsRegistered();
        }

        private void HandleStartGameNetworkReady()
        {
            OrbPrefabRegistry.EnsureRegistered();
            WeaponRegistry.EnsureWeaponPrefabRegistered();
            ArtifactRegistry.EnsurePrefabsRegistered();
        }

        private void HandlePlayerAvatarSpawnedServerside(PlayerAvatar player)
        {
            OrbCombatManager.RegisterPlayerServerside(player);
        }
    }
}
