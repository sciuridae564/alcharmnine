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

        private static void AddLocalizedAll(
            HorayModLocalizationContext ctx,
            string key,
            string zhCn,
            string enUs,
            string jaJp,
            string koKr)
        {
            ctx.AddText("zh-CN", key, zhCn);
            ctx.AddText("en-US", key, enUs);
            ctx.AddText("ja-JP", key, jaJp);
            ctx.AddText("ko-KR", key, koKr);
        }

        private void HandleLocalizationReady(HorayModLocalizationContext localizationContext)
        {
            if (localizationContext == null)
            {
                return;
            }

            try
            {
                AddLocalizedAll(localizationContext, ModConstants.BaseWeaponNameKey,
                    ModConstants.BaseWeaponNameZhCn, ModConstants.BaseWeaponNameEnUs,
                    ModConstants.BaseWeaponNameJaJp, ModConstants.BaseWeaponNameKoKr);
                AddLocalizedAll(localizationContext, ModConstants.Tier2WeaponNameKey,
                    ModConstants.Tier2WeaponNameZhCn, ModConstants.Tier2WeaponNameEnUs,
                    ModConstants.Tier2WeaponNameJaJp, ModConstants.Tier2WeaponNameKoKr);
                AddLocalizedAll(localizationContext, ModConstants.Tier3WeaponNameKey,
                    ModConstants.Tier3WeaponNameZhCn, ModConstants.Tier3WeaponNameEnUs,
                    ModConstants.Tier3WeaponNameJaJp, ModConstants.Tier3WeaponNameKoKr);

                AddLocalizedAll(localizationContext, ModConstants.WeaponActionBasicNameKey,
                    ModConstants.WeaponActionBasicNameZhCn, ModConstants.WeaponActionBasicNameEnUs,
                    ModConstants.WeaponActionBasicNameJaJp, ModConstants.WeaponActionBasicNameKoKr);
                AddLocalizedAll(localizationContext, ModConstants.WeaponActionBasicDescKey,
                    ModConstants.WeaponActionBasicDescZhCn, ModConstants.WeaponActionBasicDescEnUs,
                    ModConstants.WeaponActionBasicDescJaJp, ModConstants.WeaponActionBasicDescKoKr);
                AddLocalizedAll(localizationContext, ModConstants.WeaponActionBasicCmdKey,
                    ModConstants.WeaponActionBasicCmd, ModConstants.WeaponActionBasicCmd,
                    ModConstants.WeaponActionBasicCmd, ModConstants.WeaponActionBasicCmd);

                AddLocalizedAll(localizationContext, ModConstants.WeaponActionDashNameKey,
                    ModConstants.WeaponActionDashNameZhCn, ModConstants.WeaponActionDashNameEnUs,
                    ModConstants.WeaponActionDashNameJaJp, ModConstants.WeaponActionDashNameKoKr);
                AddLocalizedAll(localizationContext, ModConstants.WeaponActionDashDescKey,
                    ModConstants.WeaponActionDashDescEmpty, ModConstants.WeaponActionDashDescEmpty,
                    ModConstants.WeaponActionDashDescEmpty, ModConstants.WeaponActionDashDescEmpty);
                AddLocalizedAll(localizationContext, ModConstants.WeaponActionDashCmdKey,
                    ModConstants.WeaponActionDashCmdZhCn, ModConstants.WeaponActionDashCmdEnUs,
                    ModConstants.WeaponActionDashCmdJaJp, ModConstants.WeaponActionDashCmdKoKr);

                AddLocalizedAll(localizationContext, ModConstants.WeaponActionSpecialNameKey,
                    ModConstants.WeaponActionSpecialNameZhCn, ModConstants.WeaponActionSpecialNameEnUs,
                    ModConstants.WeaponActionSpecialNameJaJp, ModConstants.WeaponActionSpecialNameKoKr);
                AddLocalizedAll(localizationContext, ModConstants.WeaponActionSpecialDescKey,
                    ModConstants.WeaponActionSpecialDescZhCn, ModConstants.WeaponActionSpecialDescEnUs,
                    ModConstants.WeaponActionSpecialDescJaJp, ModConstants.WeaponActionSpecialDescKoKr);
                AddLocalizedAll(localizationContext, ModConstants.WeaponActionSpecialCmdKey,
                    ModConstants.WeaponActionSpecialCmd, ModConstants.WeaponActionSpecialCmd,
                    ModConstants.WeaponActionSpecialCmd, ModConstants.WeaponActionSpecialCmd);

                AddLocalizedAll(localizationContext, ModConstants.WeaponTier2UpgradeEffectKey,
                    ModConstants.WeaponTier2UpgradeEffectZhCn, ModConstants.WeaponTier2UpgradeEffectEnUs,
                    ModConstants.WeaponTier2UpgradeEffectJaJp, ModConstants.WeaponTier2UpgradeEffectKoKr);
                AddLocalizedAll(localizationContext, ModConstants.WeaponTier3UpgradeEffectKey,
                    ModConstants.WeaponTier3UpgradeEffectZhCn, ModConstants.WeaponTier3UpgradeEffectEnUs,
                    ModConstants.WeaponTier3UpgradeEffectJaJp, ModConstants.WeaponTier3UpgradeEffectKoKr);

                AddLocalizedAll(localizationContext, ModConstants.NineLivesLinkerNameKey,
                    ModConstants.NineLivesLinkerNameZhCn, ModConstants.NineLivesLinkerNameEnUs,
                    ModConstants.NineLivesLinkerNameJaJp, ModConstants.NineLivesLinkerNameKoKr);
                AddLocalizedAll(localizationContext, ModConstants.NineLivesLinkerFlavorKey,
                    ModConstants.NineLivesLinkerFlavorZhCn, ModConstants.NineLivesLinkerFlavorEnUs,
                    ModConstants.NineLivesLinkerFlavorJaJp, ModConstants.NineLivesLinkerFlavorKoKr);
                AddLocalizedAll(localizationContext, ModConstants.NineLivesLinkerEffectKey,
                    ModConstants.NineLivesLinkerEffectZhCn, ModConstants.NineLivesLinkerEffectEnUs,
                    ModConstants.NineLivesLinkerEffectJaJp, ModConstants.NineLivesLinkerEffectKoKr);

                AddLocalizedAll(localizationContext, ModConstants.GravityAttractorNameKey,
                    ModConstants.GravityAttractorNameZhCn, ModConstants.GravityAttractorNameEnUs,
                    ModConstants.GravityAttractorNameJaJp, ModConstants.GravityAttractorNameKoKr);
                AddLocalizedAll(localizationContext, ModConstants.GravityAttractorFlavorKey,
                    ModConstants.GravityAttractorFlavorZhCn, ModConstants.GravityAttractorFlavorEnUs,
                    ModConstants.GravityAttractorFlavorJaJp, ModConstants.GravityAttractorFlavorKoKr);
                AddLocalizedAll(localizationContext, ModConstants.GravityAttractorEffectKey,
                    ModConstants.GravityAttractorEffectZhCn, ModConstants.GravityAttractorEffectEnUs,
                    ModConstants.GravityAttractorEffectJaJp, ModConstants.GravityAttractorEffectKoKr);
                for (int i = 0; i < ModConstants.GravityAttractorTierKeys.Length; i++)
                {
                    AddLocalizedAll(localizationContext, ModConstants.GravityAttractorTierKeys[i],
                        ModConstants.GravityAttractorTierLabelsZhCn[i],
                        ModConstants.GravityAttractorTierLabelsEnUs[i],
                        ModConstants.GravityAttractorTierLabelsJaJp[i],
                        ModConstants.GravityAttractorTierLabelsKoKr[i]);
                }

                AddLocalizedAll(localizationContext, ModConstants.NineLivesWarpNameKey,
                    ModConstants.NineLivesWarpNameZhCn, ModConstants.NineLivesWarpNameEnUs,
                    ModConstants.NineLivesWarpNameJaJp, ModConstants.NineLivesWarpNameKoKr);
                AddLocalizedAll(localizationContext, ModConstants.NineLivesWarpFlavorKey,
                    ModConstants.NineLivesWarpFlavorZhCn, ModConstants.NineLivesWarpFlavorEnUs,
                    ModConstants.NineLivesWarpFlavorJaJp, ModConstants.NineLivesWarpFlavorKoKr);
                AddLocalizedAll(localizationContext, ModConstants.NineLivesWarpEffectKey,
                    ModConstants.NineLivesWarpEffectZhCn, ModConstants.NineLivesWarpEffectEnUs,
                    ModConstants.NineLivesWarpEffectJaJp, ModConstants.NineLivesWarpEffectKoKr);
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
