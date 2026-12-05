using System;
using Mirror;
using UnityEngine;

namespace alcharmnine
{
    internal static class OrbPrefabRegistry
    {
        private static GameObject _orbPrefab;
        private static bool _isRegistered;

        public static GameObject OrbPrefab => _orbPrefab;

        public static bool EnsureRegistered()
        {
            if (_isRegistered && _orbPrefab != null)
            {
                return true;
            }

            try
            {
                if (_orbPrefab == null)
                {
                    _orbPrefab = HorayModAPI.CreateNetworkPrefab("CharmOrb");
                    if (_orbPrefab == null)
                    {
                        Debug.LogError($"{ModConstants.LogPrefix} CreateNetworkPrefab 返回 null。");
                        return false;
                    }

                    if (_orbPrefab.GetComponent<NetworkIdentity>() == null)
                    {
                        _orbPrefab.AddComponent<NetworkIdentity>();
                    }

                    CircleCollider2D col = _orbPrefab.GetComponent<CircleCollider2D>();
                    if (col == null)
                    {
                        col = _orbPrefab.AddComponent<CircleCollider2D>();
                    }
                    col.isTrigger = true;
                    col.radius = ModConstants.OrbWorldRadius;

                    if (_orbPrefab.GetComponent<CharmOrbBehaviour>() == null)
                    {
                        _orbPrefab.AddComponent<CharmOrbBehaviour>();
                    }
                }

                bool ok = HorayModAPI.RegisterNetworkPrefab(_orbPrefab, ModConstants.OrbNetworkPrefabKey);
                if (ok)
                {
                    _isRegistered = true;
                    Debug.Log($"{ModConstants.LogPrefix} 已注册球体网络预制体 ({ModConstants.OrbNetworkPrefabKey})。");
                }

                return ok;
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 注册球体网络预制体异常: {ex}");
                return false;
            }
        }

        public static void UnregisterAndCleanup()
        {
            if (_orbPrefab != null)
            {
                try
                {
                    HorayModAPI.UnregisterNetworkPrefab(_orbPrefab);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"{ModConstants.LogPrefix} 反注册球体网络预制体时出现警告: {ex.Message}");
                }

                UnityEngine.Object.Destroy(_orbPrefab);
                _orbPrefab = null;
            }

            _isRegistered = false;
        }
    }
}
