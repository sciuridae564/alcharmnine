using System;
using System.Collections.Generic;
using HarmonyLib;
using Mirror;
using UnityEngine;

namespace alcharmnine
{
    internal static class OrbCombatManager
    {
        private sealed class PlayerOrbState
        {
            public PlayerAvatar Player;
            public bool HasSpawnedThisBattle;
            public int SpawnedWeaponId;
            public readonly List<CharmOrbBehaviour> ActiveOrbs = new List<CharmOrbBehaviour>();

            public Action OnStartBattleHandler;
            public Action OnStopBattleHandler;
            public Action OnEndSpawnerBattleHandler;
            public Action<DamageInstance> OnDieHandler;
            public Action<string> OnEnteredFloorHandler;
            public Action<WeaponSimple> OnWeaponEquippedHandler;
            public WeaponControllerSimple WeaponController;
        }

        private static readonly Dictionary<uint, PlayerOrbState> PlayerStates = new Dictionary<uint, PlayerOrbState>();
        private static readonly Dictionary<uint, Dictionary<int, int>> NineLivesBonusesByPlayer = new Dictionary<uint, Dictionary<int, int>>();
        private static readonly Dictionary<uint, Dictionary<int, float>> GravityAccelsByPlayer = new Dictionary<uint, Dictionary<int, float>>();
        private static readonly Dictionary<uint, Dictionary<int, float>> WarpMaxSpeedBonusesByPlayer = new Dictionary<uint, Dictionary<int, float>>();
        private static readonly Dictionary<uint, Dictionary<int, float>> WarpSpeedDamageRatiosByPlayer = new Dictionary<uint, Dictionary<int, float>>();

        // 外部通用加成球数接口
        private static int _bonusOrbCount;

        public static int BonusOrbCount => _bonusOrbCount;

        public static void AddBonusOrbCount(int delta)
        {
            _bonusOrbCount = Mathf.Max(0, _bonusOrbCount + delta);
        }

        public static void ResetBonusOrbCount()
        {
            _bonusOrbCount = 0;
        }

        public static void SetNineLivesLinkerBonus(uint playerNetId, int charmInstanceId, int bonus)
        {
            if (playerNetId == 0)
            {
                return;
            }

            if (!NineLivesBonusesByPlayer.TryGetValue(playerNetId, out Dictionary<int, int> map))
            {
                map = new Dictionary<int, int>();
                NineLivesBonusesByPlayer[playerNetId] = map;
            }
            map[charmInstanceId] = Mathf.Max(0, bonus);
            RefreshPlayerOrbStateOnArtifactChange(playerNetId, "NineLivesLinkerUpdated");
        }

        public static void RemoveNineLivesLinkerBonus(uint playerNetId, int charmInstanceId)
        {
            if (playerNetId == 0)
            {
                return;
            }

            if (NineLivesBonusesByPlayer.TryGetValue(playerNetId, out Dictionary<int, int> map))
            {
                map.Remove(charmInstanceId);
                if (map.Count == 0)
                {
                    NineLivesBonusesByPlayer.Remove(playerNetId);
                }
            }
            RefreshPlayerOrbStateOnArtifactChange(playerNetId, "NineLivesLinkerRemoved");
        }

        private static void RefreshPlayerOrbStateOnArtifactChange(uint playerNetId, string reason)
        {
            if (!NetworkServer.active || playerNetId == 0)
            {
                return;
            }

            if (!PlayerStates.TryGetValue(playerNetId, out PlayerOrbState state) || state == null || state.Player == null)
            {
                return;
            }

            WeaponControllerSimple wcs = state.WeaponController != null
                ? state.WeaponController
                : state.Player.GetComponent<WeaponControllerSimple>();
            int weaponId = wcs != null && wcs.currentWeapon != null ? wcs.currentWeapon.entityId : -1;
            int targetCount = CalculateTargetOrbCount(state.Player, weaponId);

            if (targetCount <= 0)
            {
                HandlePlayerStopBattle(state, reason);
            }
            else if (state.HasSpawnedThisBattle && state.ActiveOrbs.Count > 0 && state.ActiveOrbs.Count != targetCount)
            {
                HandlePlayerStopBattle(state, reason);
            }
        }

        internal static bool TryGetActiveOrbs(uint playerNetId, out List<CharmOrbBehaviour> activeOrbs)
        {
            if (playerNetId != 0 &&
                PlayerStates.TryGetValue(playerNetId, out PlayerOrbState state) &&
                state != null &&
                state.ActiveOrbs.Count > 0)
            {
                activeOrbs = state.ActiveOrbs;
                return true;
            }

            activeOrbs = null;
            return false;
        }

        public static int GetNineLivesLinkerBonus(PlayerAvatar player)
        {
            if (player == null)
            {
                return 0;
            }

            if (!NineLivesBonusesByPlayer.TryGetValue(player.netId, out Dictionary<int, int> map))
            {
                return 0;
            }

            int total = 0;
            foreach (int val in map.Values)
            {
                total += val;
            }
            return total;
        }

        public static void SetGravityAttractorAccel(uint playerNetId, int charmInstanceId, float accel)
        {
            if (playerNetId == 0)
            {
                return;
            }

            if (!GravityAccelsByPlayer.TryGetValue(playerNetId, out Dictionary<int, float> map))
            {
                map = new Dictionary<int, float>();
                GravityAccelsByPlayer[playerNetId] = map;
            }
            map[charmInstanceId] = Mathf.Max(0f, accel);
        }

        public static void RemoveGravityAttractorAccel(uint playerNetId, int charmInstanceId)
        {
            if (playerNetId == 0)
            {
                return;
            }

            if (GravityAccelsByPlayer.TryGetValue(playerNetId, out Dictionary<int, float> map))
            {
                map.Remove(charmInstanceId);
                if (map.Count == 0)
                {
                    GravityAccelsByPlayer.Remove(playerNetId);
                }
            }
        }

        public static float GetGravityAcceleration(PlayerAvatar player)
        {
            if (player == null)
            {
                return 0f;
            }

            if (!GravityAccelsByPlayer.TryGetValue(player.netId, out Dictionary<int, float> map))
            {
                return 0f;
            }

            float total = 0f;
            foreach (float val in map.Values)
            {
                total += val;
            }
            return total;
        }

        public static void SetNineLivesWarpBonus(uint playerNetId, int charmInstanceId, float maxSpeedBonus, float speedDamageRatio)
        {
            if (playerNetId == 0)
            {
                return;
            }

            if (!WarpMaxSpeedBonusesByPlayer.TryGetValue(playerNetId, out Dictionary<int, float> spdMap))
            {
                spdMap = new Dictionary<int, float>();
                WarpMaxSpeedBonusesByPlayer[playerNetId] = spdMap;
            }
            spdMap[charmInstanceId] = Mathf.Max(0f, maxSpeedBonus);

            if (!WarpSpeedDamageRatiosByPlayer.TryGetValue(playerNetId, out Dictionary<int, float> dmgMap))
            {
                dmgMap = new Dictionary<int, float>();
                WarpSpeedDamageRatiosByPlayer[playerNetId] = dmgMap;
            }
            dmgMap[charmInstanceId] = Mathf.Max(0f, speedDamageRatio);
        }

        public static void RemoveNineLivesWarpBonus(uint playerNetId, int charmInstanceId)
        {
            if (playerNetId == 0)
            {
                return;
            }

            if (WarpMaxSpeedBonusesByPlayer.TryGetValue(playerNetId, out Dictionary<int, float> spdMap))
            {
                spdMap.Remove(charmInstanceId);
                if (spdMap.Count == 0)
                {
                    WarpMaxSpeedBonusesByPlayer.Remove(playerNetId);
                }
            }

            if (WarpSpeedDamageRatiosByPlayer.TryGetValue(playerNetId, out Dictionary<int, float> dmgMap))
            {
                dmgMap.Remove(charmInstanceId);
                if (dmgMap.Count == 0)
                {
                    WarpSpeedDamageRatiosByPlayer.Remove(playerNetId);
                }
            }
        }

        public static float GetOrbMaxSpeedBonus(PlayerAvatar player)
        {
            if (player == null)
            {
                return 0f;
            }

            if (!WarpMaxSpeedBonusesByPlayer.TryGetValue(player.netId, out Dictionary<int, float> map))
            {
                return 0f;
            }

            float total = 0f;
            foreach (float val in map.Values)
            {
                total += val;
            }
            return total;
        }

        public static float GetOrbSpeedDamageRatio(PlayerAvatar player)
        {
            if (player == null)
            {
                return 0f;
            }

            if (!WarpSpeedDamageRatiosByPlayer.TryGetValue(player.netId, out Dictionary<int, float> map))
            {
                return 0f;
            }

            float total = 0f;
            foreach (float val in map.Values)
            {
                total += val;
            }
            return total;
        }

        public static void RegisterPlayerServerside(PlayerAvatar player)
        {
            if (!NetworkServer.active || player == null)
            {
                return;
            }

            uint netId = player.netId;
            if (PlayerStates.TryGetValue(netId, out PlayerOrbState existing))
            {
                UnbindPlayerEvents(existing);
                DestroyAllOrbsForState(existing);
                PlayerStates.Remove(netId);
            }

            PlayerOrbState state = new PlayerOrbState { Player = player };

            state.OnStartBattleHandler = () => HandlePlayerStartBattle(state);
            state.OnStopBattleHandler = () => HandlePlayerStopBattle(state, "OnStopBattle");
            state.OnEndSpawnerBattleHandler = () => HandlePlayerStopBattle(state, "OnEndSpawnerBattle");
            state.OnDieHandler = _ => HandlePlayerStopBattle(state, "OnDie");
            state.OnEnteredFloorHandler = _ => HandlePlayerStopBattle(state, "OnEnteredFloor");

            player.OnStartBattle += state.OnStartBattleHandler;
            player.OnStopBattle += state.OnStopBattleHandler;
            player.OnEndSpawnerBattle += state.OnEndSpawnerBattleHandler;
            player.OnDie += state.OnDieHandler;
            player.OnEnteredFloorServerside += state.OnEnteredFloorHandler;

            WeaponControllerSimple wcs = player.GetComponent<WeaponControllerSimple>();
            if (wcs != null)
            {
                state.WeaponController = wcs;
                state.OnWeaponEquippedHandler = weapon =>
                {
                    int newWeaponId = weapon != null ? weapon.entityId : -1;
                    int newTargetCount = CalculateTargetOrbCount(player, newWeaponId);
                    if (newTargetCount <= 0)
                    {
                        HandlePlayerStopBattle(state, "WeaponOrbCountZero");
                    }
                    else if (state.HasSpawnedThisBattle && state.SpawnedWeaponId != newWeaponId)
                    {
                        // 切换武器（含 CHARM 换阶或切太刀/弩等）：清掉旧球，下次攻击按新武器与神器配置重生
                        HandlePlayerStopBattle(state, "WeaponChanged");
                    }
                };
                wcs.OnWeaponEquippeedServerside += state.OnWeaponEquippedHandler;
            }

            PlayerStates[netId] = state;
            Debug.Log($"{ModConstants.LogPrefix} 已绑定玩家战斗事件 (netId={netId})。");
        }

        public static void UnregisterPlayerServerside(UnitAvatar unit)
        {
            if (!NetworkServer.active || !(unit is PlayerAvatar player))
            {
                return;
            }

            uint netId = player.netId;
            if (PlayerStates.TryGetValue(netId, out PlayerOrbState state))
            {
                UnbindPlayerEvents(state);
                DestroyAllOrbsForState(state);
                PlayerStates.Remove(netId);
                Debug.Log($"{ModConstants.LogPrefix} 玩家断线/销毁，已清理其全部球与事件绑定 (netId={netId})。");
            }

            NineLivesBonusesByPlayer.Remove(netId);
            GravityAccelsByPlayer.Remove(netId);
            WarpMaxSpeedBonusesByPlayer.Remove(netId);
            WarpSpeedDamageRatiosByPlayer.Remove(netId);
        }

        public static void HandleCharmBasicAttackServerside(PlayerAvatar player, Vector2 attackDirection, int weaponId)
        {
            if (!NetworkServer.active || player == null)
            {
                return;
            }

            if (!PlayerStates.TryGetValue(player.netId, out PlayerOrbState state))
            {
                RegisterPlayerServerside(player);
                if (!PlayerStates.TryGetValue(player.netId, out state))
                {
                    return;
                }
            }

            if (!player.IsInBattle || state.HasSpawnedThisBattle)
            {
                return;
            }

            if (!OrbPrefabRegistry.EnsureRegistered() || OrbPrefabRegistry.OrbPrefab == null)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 球体网络预制体未就绪，无法生成球。");
                return;
            }

            int orbCount = CalculateTargetOrbCount(player, weaponId);
            if (orbCount <= 0)
            {
                return;
            }

            state.HasSpawnedThisBattle = true;
            state.SpawnedWeaponId = weaponId;
            DestroyAllOrbsForState(state);

            float baseMoveSpeed = player.moveSpeed > 0.1f ? player.moveSpeed : 5f;
            Vector2 dir = attackDirection.sqrMagnitude > 0.0001f ? attackDirection.normalized : Vector2.right;
            Vector2 initialVelocity = dir * (baseMoveSpeed * ModConstants.OrbInitialSpeedMultiplier);
            Vector2 spawnPos = ComputeFrontSafeSpawnPosition(player, dir, ModConstants.OrbSpawnScatterRadius);

            for (int i = 0; i < orbCount; i++)
            {
                GameObject orbObj = UnityEngine.Object.Instantiate(
                    OrbPrefabRegistry.OrbPrefab,
                    new Vector3(spawnPos.x, spawnPos.y, 0f),
                    Quaternion.identity);

                orbObj.SetActive(true);
                CharmOrbBehaviour orb = orbObj.GetComponent<CharmOrbBehaviour>();
                if (orb != null)
                {
                    // 先写入归属与初始坐标 SyncVar，再 NetworkServer.Spawn，避免客户端首帧归属为 0u 错层
                    orb.PrepareBeforeServerSpawn(player, spawnPos);
                }
                NetworkServer.Spawn(orbObj);

                if (orb != null)
                {
                    orb.InitializeOnServer(player, initialVelocity, baseMoveSpeed, OrbWeaponHitPatch.CurrentAttackSequence);
                    state.ActiveOrbs.Add(orb);
                }
            }

            Debug.Log(
                $"{ModConstants.LogPrefix} 进入战斗首次攻击触发：为玩家 netId={player.netId} 生成 {orbCount} 个球 (baseMoveSpeed={baseMoveSpeed:F2})。");
        }

        public static int PushOrbsByGuardServerside(PlayerAvatar player, float guardRadius)
        {
            if (!NetworkServer.active || player == null || !PlayerStates.TryGetValue(player.netId, out PlayerOrbState state))
            {
                return 0;
            }

            Vector2 center = player.transform.position;
            Vector2 facing = player.CurrentLookingPosition - center;
            if (facing.sqrMagnitude < 0.0001f)
            {
                facing = player.currentLookingLocalPosition_Server;
            }
            if (facing.sqrMagnitude < 0.0001f)
            {
                facing = Vector2.right;
            }

            int pushed = 0;
            for (int i = 0; i < state.ActiveOrbs.Count; i++)
            {
                CharmOrbBehaviour orb = state.ActiveOrbs[i];
                if (orb == null)
                {
                    continue;
                }

                Vector2 offset = (Vector2)orb.transform.position - center;
                if (offset.magnitude > guardRadius + orb.GetEffectiveWorldRadius())
                {
                    continue;
                }

                Vector2 dir = offset.sqrMagnitude > 0.0001f ? offset.normalized : facing.normalized;
                orb.ApplyGuardPushOnServer(player, dir);
                pushed++;
            }

            return pushed;
        }

        public static bool HasActiveOrbs(PlayerAvatar player)
        {
            if (player == null || !PlayerStates.TryGetValue(player.netId, out PlayerOrbState state))
            {
                return false;
            }

            for (int i = 0; i < state.ActiveOrbs.Count; i++)
            {
                if (state.ActiveOrbs[i] != null)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsPlayerInSpecialLockout(PlayerAvatar player)
        {
            if (player == null || !PlayerStates.TryGetValue(player.netId, out PlayerOrbState state))
            {
                return false;
            }

            for (int i = 0; i < state.ActiveOrbs.Count; i++)
            {
                CharmOrbBehaviour orb = state.ActiveOrbs[i];
                if (orb != null && orb.IsBusyInSpecial)
                {
                    return true;
                }
            }

            return false;
        }

        public static int RecallOrbsSpecialServerside(PlayerAvatar player, Vector2 facing)
        {
            if (!NetworkServer.active || player == null || !PlayerStates.TryGetValue(player.netId, out PlayerOrbState state))
            {
                return 0;
            }

            List<CharmOrbBehaviour> alive = new List<CharmOrbBehaviour>();
            for (int i = 0; i < state.ActiveOrbs.Count; i++)
            {
                if (state.ActiveOrbs[i] != null)
                {
                    alive.Add(state.ActiveOrbs[i]);
                }
            }

            int n = alive.Count;
            for (int i = 0; i < n; i++)
            {
                // 全部召回到玩家前方同一个安全落点（允许重叠），按 0.05s 间隔依次延迟发射
                alive[i].RecallToFrontOnServer(
                    player,
                    facing,
                    ModConstants.OrbSpecialRecallForwardDistance,
                    0f,
                    ModConstants.OrbSpecialRecallSpeedBonusMultiplier,
                    (i + 1) * ModConstants.OrbSpecialLaunchStaggerSeconds);
            }

            return n;
        }

        public static int SummonOrbsSpecialServerside(PlayerAvatar player, Vector2 facing, int weaponId)
        {
            if (!NetworkServer.active || player == null)
            {
                return 0;
            }

            if (!PlayerStates.TryGetValue(player.netId, out PlayerOrbState state))
            {
                RegisterPlayerServerside(player);
                if (!PlayerStates.TryGetValue(player.netId, out state))
                {
                    return 0;
                }
            }

            if (!OrbPrefabRegistry.EnsureRegistered() || OrbPrefabRegistry.OrbPrefab == null)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 球体网络预制体未就绪，特殊攻击无法召唤球。");
                return 0;
            }

            int orbCount = CalculateTargetOrbCount(player, weaponId);
            if (orbCount <= 0)
            {
                return 0;
            }

            state.HasSpawnedThisBattle = true;
            state.SpawnedWeaponId = weaponId;
            DestroyAllOrbsForState(state);

            float baseMoveSpeed = player.moveSpeed > 0.1f ? player.moveSpeed : 5f;
            Vector2 dir = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
            Vector2 initialVelocity = dir * (baseMoveSpeed * ModConstants.OrbInitialSpeedMultiplier);
            Vector2 spawnPos = ComputeFrontSafeSpawnPosition(player, dir, ModConstants.OrbSpecialRecallForwardDistance);

            for (int i = 0; i < orbCount; i++)
            {
                GameObject orbObj = UnityEngine.Object.Instantiate(
                    OrbPrefabRegistry.OrbPrefab,
                    new Vector3(spawnPos.x, spawnPos.y, 0f),
                    Quaternion.identity);

                orbObj.SetActive(true);
                CharmOrbBehaviour orb = orbObj.GetComponent<CharmOrbBehaviour>();
                if (orb != null)
                {
                    // 先写入归属与初始坐标 SyncVar，再 NetworkServer.Spawn，避免客户端首帧归属为 0u 错层
                    orb.PrepareBeforeServerSpawn(player, spawnPos);
                }
                NetworkServer.Spawn(orbObj);

                if (orb != null)
                {
                    orb.InitializeOnServer(player, initialVelocity, baseMoveSpeed, -1L);
                    orb.StartSpecialDelayedLaunchOnServer(
                        player,
                        dir,
                        ModConstants.OrbSpecialRecallForwardDistance,
                        (i + 1) * ModConstants.OrbSpecialLaunchStaggerSeconds,
                        baseMoveSpeed * ModConstants.OrbInitialSpeedMultiplier);
                    state.ActiveOrbs.Add(orb);
                }
            }

            Debug.Log(
                $"{ModConstants.LogPrefix} 特殊攻击无球召唤：为玩家 netId={player.netId} 在身前生成 {orbCount} 个球 (baseMoveSpeed={baseMoveSpeed:F2})。");
            return orbCount;
        }

        public static void ClearAll()
        {
            foreach (PlayerOrbState state in PlayerStates.Values)
            {
                UnbindPlayerEvents(state);
                DestroyAllOrbsForState(state);
            }

            PlayerStates.Clear();
            NineLivesBonusesByPlayer.Clear();
            GravityAccelsByPlayer.Clear();
            WarpMaxSpeedBonusesByPlayer.Clear();
            WarpSpeedDamageRatiosByPlayer.Clear();
            CharmOrbBehaviour.ClearStaticCaches();
            _bonusOrbCount = 0;
        }

        public static int CalculateTargetOrbCount(int weaponId)
        {
            return CalculateTargetOrbCount(null, weaponId);
        }

        public static int CalculateTargetOrbCount(PlayerAvatar player, int weaponId)
        {
            // CHARM 武器：1/2/3 球 + 九世连结器加成；其他武器（太刀/弩等）：0 + 九世连结器加成
            int baseCount = ModConstants.GetBaseOrbCountForWeapon(weaponId);
            int linkerBonus = GetNineLivesLinkerBonus(player);
            return Mathf.Max(0, baseCount + linkerBonus + _bonusOrbCount);
        }

        private static Vector2 ComputeFrontSafeSpawnPosition(PlayerAvatar player, Vector2 aimDir, float forwardDistance)
        {
            Vector2 center = player != null ? (Vector2)player.transform.position : Vector2.zero;
            Vector2 dir = aimDir.sqrMagnitude > 0.0001f ? aimDir.normalized : Vector2.right;
            Vector2 target = center + dir * forwardDistance;
            float r = ModConstants.OrbWorldRadius;

            // 战斗围栏是 TopdownRigidbody 坐标钳制矩形（非碰撞体），先约束目标点
            if (player != null && player.TopdownRigidbody != null)
            {
                TopdownRigidbody rb = player.TopdownRigidbody;
                bool hasFence = false;
                Vector2 lb = Vector2.zero;
                Vector2 rt = Vector2.zero;
                if (rb.calculatedPreventActivation)
                {
                    hasFence = true;
                    lb = rb.calculatedPreventBottomLeft;
                    rt = rb.calculatedPreventTopRight;
                }
                else if (rb.preventPositionServer != null && rb.preventPositionServer.isPreventPositionOnServerside)
                {
                    hasFence = true;
                    lb = rb.preventPositionServer.preventAreaBottomLeftOnServerside;
                    rt = rb.preventPositionServer.preventAreaTopRightOnServerside;
                }

                if (hasFence && rt.x - lb.x > r * 2f + 0.1f && rt.y - lb.y > r * 2f + 0.1f)
                {
                    target.x = Mathf.Clamp(target.x, lb.x + r, rt.x - r);
                    target.y = Mathf.Clamp(target.y, lb.y + r, rt.y - r);
                }
            }

            // 从玩家中心向目标点做墙体检测，紧贴墙时最多停在墙前或玩家中心，绝不生成到墙内
            Vector2 toTarget = target - center;
            float dist = toTarget.magnitude;
            if (dist > 0.0001f)
            {
                Vector2 castDir = toTarget / dist;
                if (CharmOrbBehaviour.TryCastWall(center, r, castDir, dist + 0.04f, out RaycastHit2D wallHit))
                {
                    return center + castDir * Mathf.Max(0f, wallHit.distance - 0.04f);
                }
            }

            return target;
        }

        private static void HandlePlayerStartBattle(PlayerOrbState state)
        {
            if (state == null)
            {
                return;
            }

            state.HasSpawnedThisBattle = false;
            DestroyAllOrbsForState(state);
            Debug.Log($"{ModConstants.LogPrefix} 检测到进入战斗 (netId={state.Player?.netId})，已重置首次攻击召唤状态。");
        }

        private static void HandlePlayerStopBattle(PlayerOrbState state, string reason)
        {
            if (state == null)
            {
                return;
            }

            int removed = DestroyAllOrbsForState(state);
            state.HasSpawnedThisBattle = false;
            state.SpawnedWeaponId = 0;
            if (removed > 0)
            {
                Debug.Log($"{ModConstants.LogPrefix} 战斗结束清理 ({reason})：已销毁 {removed} 个球。");
            }
        }

        private static int DestroyAllOrbsForState(PlayerOrbState state)
        {
            int removed = 0;
            for (int i = state.ActiveOrbs.Count - 1; i >= 0; i--)
            {
                CharmOrbBehaviour orb = state.ActiveOrbs[i];
                if (orb != null && orb.gameObject != null)
                {
                    if (NetworkServer.active)
                    {
                        NetworkServer.Destroy(orb.gameObject);
                    }
                    else
                    {
                        UnityEngine.Object.Destroy(orb.gameObject);
                    }
                    removed++;
                }
            }

            state.ActiveOrbs.Clear();
            return removed;
        }

        private static void UnbindPlayerEvents(PlayerOrbState state)
        {
            if (state == null)
            {
                return;
            }

            if (state.Player != null)
            {
                if (state.OnStartBattleHandler != null) state.Player.OnStartBattle -= state.OnStartBattleHandler;
                if (state.OnStopBattleHandler != null) state.Player.OnStopBattle -= state.OnStopBattleHandler;
                if (state.OnEndSpawnerBattleHandler != null) state.Player.OnEndSpawnerBattle -= state.OnEndSpawnerBattleHandler;
                if (state.OnDieHandler != null) state.Player.OnDie -= state.OnDieHandler;
                if (state.OnEnteredFloorHandler != null) state.Player.OnEnteredFloorServerside -= state.OnEnteredFloorHandler;
            }

            if (state.WeaponController != null && state.OnWeaponEquippedHandler != null)
            {
                state.WeaponController.OnWeaponEquippeedServerside -= state.OnWeaponEquippedHandler;
            }
        }
    }

    [HarmonyPatch(typeof(WeaponSimple), "OnCreateBasicAttackServerside")]
    internal static class CharmFirstAttackPatch
    {
        private static void Postfix(WeaponSimple __instance)
        {
            HandleAnyWeaponFirstAttack(__instance, "Basic");
        }

        internal static void HandleAnyWeaponFirstAttack(WeaponSimple weapon, string attackKind)
        {
            try
            {
                if (!NetworkServer.active || weapon == null)
                {
                    return;
                }

                PlayerAvatar player = ResolveOwnerPlayer(weapon);
                if (player == null)
                {
                    return;
                }

                // 任意武器（含 CHARM、太刀、弩等）只要当前配置的目标球数 > 0，进战首次攻击即可召唤球
                if (OrbCombatManager.CalculateTargetOrbCount(player, weapon.entityId) <= 0)
                {
                    return;
                }

                Vector2 aimDir = player.CurrentLookingPosition - (Vector2)player.transform.position;
                if (aimDir.sqrMagnitude < 0.0001f)
                {
                    aimDir = player.currentLookingLocalPosition_Server;
                }
                if (aimDir.sqrMagnitude < 0.0001f)
                {
                    aimDir = Vector2.right;
                }

                OrbCombatManager.HandleCharmBasicAttackServerside(player, aimDir.normalized, weapon.entityId);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 首次攻击召唤球异常 ({attackKind}, weapon={(weapon != null ? weapon.name : "null")}, entityId={(weapon != null ? weapon.entityId : -1)}): {ex}");
            }
        }

        private static PlayerAvatar ResolveOwnerPlayer(WeaponSimple weapon)
        {
            PlayerAvatar player = weapon.GetComponentInParent<PlayerAvatar>();
            if (player != null)
            {
                return player;
            }

            if (CombatManager.Instance != null && CombatManager.Instance.AllCreatures != null)
            {
                List<UnitAvatar> creatures = CombatManager.Instance.AllCreatures;
                for (int i = 0; i < creatures.Count; i++)
                {
                    if (creatures[i] is PlayerAvatar candidate)
                    {
                        WeaponControllerSimple wcs = candidate.GetComponent<WeaponControllerSimple>();
                        if (wcs != null && wcs.currentWeapon == weapon)
                        {
                            return candidate;
                        }
                    }
                }
            }

            return null;
        }
    }

    // [源码] WeaponSimple.cs:1345 存在受保护虚方法 OnCreateDashAttackServerside(int idx, Vector3 position, Vector3 aimedDelta)，
    // 冲刺攻击在 CreateDashAttackProjectile* 中先生成投射物再调用此回调，与首击生球时序一致。
    [HarmonyPatch(typeof(WeaponSimple), "OnCreateDashAttackServerside")]
    internal static class CharmFirstDashAttackPatch
    {
        private static void Postfix(WeaponSimple __instance)
        {
            CharmFirstAttackPatch.HandleAnyWeaponFirstAttack(__instance, "Dash");
        }
    }
}
