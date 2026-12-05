using System;
using System.Reflection;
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
            PatchAllClassesSafely(_harmony);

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

            HorayModAPI.OnUnitDespawnedServerside -= HandleUnitDespawnedServerside;
            HorayModAPI.OnUnitDespawnedServerside += HandleUnitDespawnedServerside;

            Debug.Log($"{ModConstants.LogPrefix} OnModLoaded 完成 (modId={_harmonyId})。");
        }

        protected override void OnModUnloaded()
        {
            HorayModAPI.OnUnitDespawnedServerside -= HandleUnitDespawnedServerside;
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
            OrbGuardPatch.ClearMeasuredGuardRadius();
            OrbCombatManager.ClearAll();
            OrbPrefabRegistry.UnregisterAndCleanup();
            OrbVisualBuilder.DisposeAll();
            CharmSlashFxBuilder.DisposeAll();
            TrainingRackPatch.CleanupSpawnedRacks();
            JournalWeaponPatch.CleanupInjectedEntries();
            ArtifactRegistry.UnregisterAndCleanup();
            WeaponRegistry.UnregisterAndCleanup();
            SpriteLoader.DisposeAll();

            Debug.Log($"{ModConstants.LogPrefix} OnModUnloaded 完成。");
        }

        private static void PatchAllClassesSafely(Harmony harmony)
        {
            int succeeded = 0;
            int failed = 0;
            Type[] types = AccessTools.GetTypesFromAssembly(typeof(Entry).Assembly);
            for (int i = 0; i < types.Length; i++)
            {
                Type type = types[i];
                if (type == null || !type.IsDefined(typeof(HarmonyPatch), false))
                {
                    continue;
                }

                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                    succeeded++;
                }
                catch (Exception ex)
                {
                    failed++;
                    Debug.LogError($"{ModConstants.LogPrefix} 挂载 Harmony 补丁类 {type.FullName} 失败（已降级跳过）: {ex}");
                }
            }

            Debug.Log($"{ModConstants.LogPrefix} Harmony 补丁挂载统计: 成功={succeeded}, 失败={failed}。");
        }

        private void HandleLocalizationReady(HorayModLocalizationContext localizationContext)
        {
            if (localizationContext == null)
            {
                return;
            }

            try
            {
                localizationContext.AddText("zh-CN", ModConstants.BaseWeaponNameKey, ModConstants.BaseWeaponNameZhCn);
                localizationContext.AddText("en-US", ModConstants.BaseWeaponNameKey, ModConstants.BaseWeaponNameEnUs);
                localizationContext.AddText("zh-CN", ModConstants.Tier2WeaponNameKey, ModConstants.Tier2WeaponNameZhCn);
                localizationContext.AddText("en-US", ModConstants.Tier2WeaponNameKey, ModConstants.Tier2WeaponNameEnUs);
                localizationContext.AddText("zh-CN", ModConstants.Tier3WeaponNameKey, ModConstants.Tier3WeaponNameZhCn);
                localizationContext.AddText("en-US", ModConstants.Tier3WeaponNameKey, ModConstants.Tier3WeaponNameEnUs);

                localizationContext.AddText("zh-CN", ModConstants.WeaponActionBasicNameKey, ModConstants.WeaponActionBasicNameZhCn);
                localizationContext.AddText("en-US", ModConstants.WeaponActionBasicNameKey, ModConstants.WeaponActionBasicNameEnUs);
                localizationContext.AddText("zh-CN", ModConstants.WeaponActionBasicDescKey, ModConstants.WeaponActionBasicDescZhCn);
                localizationContext.AddText("en-US", ModConstants.WeaponActionBasicDescKey, ModConstants.WeaponActionBasicDescEnUs);
                localizationContext.AddText("zh-CN", ModConstants.WeaponActionBasicCmdKey, ModConstants.WeaponActionBasicCmd);
                localizationContext.AddText("en-US", ModConstants.WeaponActionBasicCmdKey, ModConstants.WeaponActionBasicCmd);

                localizationContext.AddText("zh-CN", ModConstants.WeaponActionDashNameKey, ModConstants.WeaponActionDashNameZhCn);
                localizationContext.AddText("en-US", ModConstants.WeaponActionDashNameKey, ModConstants.WeaponActionDashNameEnUs);
                localizationContext.AddText("zh-CN", ModConstants.WeaponActionDashDescKey, ModConstants.WeaponActionDashDescZhCn);
                localizationContext.AddText("en-US", ModConstants.WeaponActionDashDescKey, ModConstants.WeaponActionDashDescEnUs);
                localizationContext.AddText("zh-CN", ModConstants.WeaponActionDashCmdKey, ModConstants.WeaponActionDashCmdZhCn);
                localizationContext.AddText("en-US", ModConstants.WeaponActionDashCmdKey, ModConstants.WeaponActionDashCmdEnUs);

                localizationContext.AddText("zh-CN", ModConstants.WeaponActionSpecialNameKey, ModConstants.WeaponActionSpecialNameZhCn);
                localizationContext.AddText("en-US", ModConstants.WeaponActionSpecialNameKey, ModConstants.WeaponActionSpecialNameEnUs);
                localizationContext.AddText("zh-CN", ModConstants.WeaponActionSpecialDescKey, ModConstants.WeaponActionSpecialDescZhCn);
                localizationContext.AddText("en-US", ModConstants.WeaponActionSpecialDescKey, ModConstants.WeaponActionSpecialDescEnUs);
                localizationContext.AddText("zh-CN", ModConstants.WeaponActionSpecialCmdKey, ModConstants.WeaponActionSpecialCmd);
                localizationContext.AddText("en-US", ModConstants.WeaponActionSpecialCmdKey, ModConstants.WeaponActionSpecialCmd);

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
                for (int i = 0; i < ModConstants.GravityAttractorTierKeys.Length; i++)
                {
                    localizationContext.AddText("zh-CN", ModConstants.GravityAttractorTierKeys[i], ModConstants.GravityAttractorTierLabelsZhCn[i]);
                    localizationContext.AddText("en-US", ModConstants.GravityAttractorTierKeys[i], ModConstants.GravityAttractorTierLabelsEnUs[i]);
                }

                localizationContext.AddText("zh-CN", ModConstants.NineLivesWarpNameKey, ModConstants.NineLivesWarpNameZhCn);
                localizationContext.AddText("en-US", ModConstants.NineLivesWarpNameKey, ModConstants.NineLivesWarpNameEnUs);
                localizationContext.AddText("zh-CN", ModConstants.NineLivesWarpFlavorKey, ModConstants.NineLivesWarpFlavorZhCn);
                localizationContext.AddText("en-US", ModConstants.NineLivesWarpFlavorKey, ModConstants.NineLivesWarpFlavorEnUs);
                localizationContext.AddText("zh-CN", ModConstants.NineLivesWarpEffectKey, ModConstants.NineLivesWarpEffectZhCn);
                localizationContext.AddText("en-US", ModConstants.NineLivesWarpEffectKey, ModConstants.NineLivesWarpEffectEnUs);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 注册本地化词条异常: {ex}");
            }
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
            try
            {
                OrbPrefabRegistry.EnsureRegistered();
                WeaponRegistry.EnsureWeaponPrefabRegistered();
                ArtifactRegistry.EnsurePrefabsRegistered();
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} HandleAllDatabasesReady 异常: {ex}");
            }
        }

        private void HandleStartGameNetworkReady()
        {
            try
            {
                OrbPrefabRegistry.EnsureRegistered();
                WeaponRegistry.EnsureWeaponPrefabRegistered();
                ArtifactRegistry.EnsurePrefabsRegistered();
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} HandleStartGameNetworkReady 异常: {ex}");
            }
        }

        private void HandlePlayerAvatarSpawnedServerside(PlayerAvatar player)
        {
            try
            {
                OrbCombatManager.RegisterPlayerServerside(player);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} HandlePlayerAvatarSpawnedServerside 异常 (player={(player != null ? player.netId : 0u)}): {ex}");
            }
        }

        private void HandleUnitDespawnedServerside(UnitAvatar unit)
        {
            try
            {
                OrbCombatManager.UnregisterPlayerServerside(unit);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} HandleUnitDespawnedServerside 异常 (unit={(unit != null ? unit.netId : 0u)}): {ex}");
            }
        }
    }
}
