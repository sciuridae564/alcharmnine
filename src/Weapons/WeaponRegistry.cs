using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace alcharmnine
{
    internal static class WeaponRegistry
    {
        private static readonly Dictionary<int, Sprite> HandSpritesByWeaponId = new Dictionary<int, Sprite>();
        private static readonly List<NewWeaponFireData> ClonedFireDatas = new List<NewWeaponFireData>();

        private static GameObject _weaponPrefabHolder;
        private static GameObject _tier1WeaponPrefab;
        private static GameObject _tier2WeaponPrefab;
        private static GameObject _tier3WeaponPrefab;
        private static bool _weaponPrefabRegistered;
        private static GameObject _templateFallbackPrefab;
        private static Sprite _templateFallbackIcon;

        public static int SwordAndShieldTemplateId { get; private set; } = 0;
        public static float TemplateIconPixelHeight { get; private set; } = 18f;

        public static Sprite GetHandSprite(int weaponId)
        {
            return HandSpritesByWeaponId.TryGetValue(weaponId, out Sprite sprite) ? sprite : null;
        }

        public static bool EnsureWeaponPrefabRegistered()
        {
            if (_weaponPrefabRegistered && _tier1WeaponPrefab != null && _tier2WeaponPrefab != null && _tier3WeaponPrefab != null)
            {
                return true;
            }

            if (_tier1WeaponPrefab == null || NetworkManager.singleton == null)
            {
                return false;
            }

            try
            {
                bool ok1 = HorayModAPI.RegisterNetworkPrefab(_tier1WeaponPrefab, ModConstants.WeaponNetworkPrefabKey);
                bool ok2 = _tier2WeaponPrefab != null && HorayModAPI.RegisterNetworkPrefab(_tier2WeaponPrefab, ModConstants.WeaponTier2NetworkPrefabKey);
                bool ok3 = _tier3WeaponPrefab != null && HorayModAPI.RegisterNetworkPrefab(_tier3WeaponPrefab, ModConstants.WeaponTier3NetworkPrefabKey);
                bool ok = ok1 && ok2 && ok3;
                if (ok)
                {
                    _weaponPrefabRegistered = true;
                    Debug.Log($"{ModConstants.LogPrefix} 已注册 1~3 阶独立武器网络预制体。");
                }
                return ok;
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 注册独立武器网络预制体异常: {ex}");
                return false;
            }
        }

        public static void UnregisterAndCleanup()
        {
            HandSpritesByWeaponId.Clear();

            // 卸载前先将仍留在 WeaponDatabase 内的实体禁用并回退至原版模板，避免销毁自建预制体/贴图后留悬空引用
            int[] tierIds = { ModConstants.BaseWeaponId, ModConstants.Tier2WeaponId, ModConstants.Tier3WeaponId };
            for (int i = 0; i < tierIds.Length; i++)
            {
                WeaponEntity entity = WeaponDatabase.FindWeaponById(tierIds[i]);
                if (entity != null)
                {
                    entity.enabled = false;
                    if (_templateFallbackPrefab != null)
                    {
                        entity.mainWeaponPrefab = _templateFallbackPrefab;
                    }
                    if (_templateFallbackIcon != null)
                    {
                        entity.icon = _templateFallbackIcon;
                        entity.bigIcon = _templateFallbackIcon;
                    }
                }
            }

            UnregisterAndDestroyPrefab(ref _tier1WeaponPrefab);
            UnregisterAndDestroyPrefab(ref _tier2WeaponPrefab);
            UnregisterAndDestroyPrefab(ref _tier3WeaponPrefab);

            if (_weaponPrefabHolder != null)
            {
                UnityEngine.Object.Destroy(_weaponPrefabHolder);
                _weaponPrefabHolder = null;
            }

            for (int i = 0; i < ClonedFireDatas.Count; i++)
            {
                if (ClonedFireDatas[i] != null)
                {
                    UnityEngine.Object.Destroy(ClonedFireDatas[i]);
                }
            }
            ClonedFireDatas.Clear();
            _weaponPrefabRegistered = false;
        }

        public static void RegisterBaseWeapon(WorkshopModContext context)
        {
            UnregisterAndCleanup();

            WeaponEntity template = FindSwordAndShieldTemplate();
            if (template == null)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 未找到原版剑盾模板武器，跳过 CHARM 注册。");
                return;
            }

            SwordAndShieldTemplateId = template.id;
            _templateFallbackPrefab = template.mainWeaponPrefab;
            _templateFallbackIcon = template.icon;
            if (template.icon != null && template.icon.rect.height > 0f)
            {
                TemplateIconPixelHeight = template.icon.rect.height;
            }
            LogTemplateDiagnostics(template);

            _weaponPrefabHolder = new GameObject("Alcharmnine_WeaponPrefabHolder");
            _weaponPrefabHolder.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_weaponPrefabHolder);

            _tier1WeaponPrefab = CreateIndependentWeaponPrefab(template.mainWeaponPrefab, "Weapon_CHARM_Tier1_Prefab");
            _tier2WeaponPrefab = CreateIndependentWeaponPrefab(template.mainWeaponPrefab, "Weapon_CHARM_Tier2_Prefab", ModConstants.WeaponTier2UpgradeEffectKey);
            _tier3WeaponPrefab = CreateIndependentWeaponPrefab(template.mainWeaponPrefab, "Weapon_CHARM_Tier3_Prefab", ModConstants.WeaponTier2UpgradeEffectKey, ModConstants.WeaponTier3UpgradeEffectKey);
            EnsureWeaponPrefabRegistered();

            float nativePpu = template.icon != null && template.icon.pixelsPerUnit > 0f
                ? template.icon.pixelsPerUnit
                : ModConstants.NativePixelPpu;

            // 1 阶：本体；2/3 阶通过 enhanceFromId 挂入线性进化链，并各自挂载强化说明 WeaponAddon
            RegisterTier(context, template, _tier1WeaponPrefab, nativePpu, ModConstants.BaseWeaponId, "Weapon_CHARM_Base",
                ModConstants.BaseWeaponNameKey, ModConstants.BaseIconRelativePath, -1, true);
            RegisterTier(context, template, _tier2WeaponPrefab, nativePpu, ModConstants.Tier2WeaponId, "Weapon_CHARM_Tier2",
                ModConstants.Tier2WeaponNameKey, ModConstants.Tier2IconRelativePath, ModConstants.BaseWeaponId, false);
            RegisterTier(context, template, _tier3WeaponPrefab, nativePpu, ModConstants.Tier3WeaponId, "Weapon_CHARM_Tier3",
                ModConstants.Tier3WeaponNameKey, ModConstants.Tier3IconRelativePath, ModConstants.Tier2WeaponId, false);
        }

        private static void UnregisterAndDestroyPrefab(ref GameObject prefab)
        {
            if (prefab == null)
            {
                return;
            }

            try
            {
                HorayModAPI.UnregisterNetworkPrefab(prefab);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{ModConstants.LogPrefix} 反注册独立武器网络预制体警告: {ex.Message}");
            }

            UnityEngine.Object.Destroy(prefab);
            prefab = null;
        }

        private static GameObject CreateIndependentWeaponPrefab(GameObject templatePrefab, string prefabName, params string[] upgradeEffectKeys)
        {
            if (templatePrefab == null || _weaponPrefabHolder == null)
            {
                return null;
            }

            // 置于非激活的 DontDestroyOnLoad 容器下克隆：克隆体自身保持 activeSelf=true，
            // 既不会在模板阶段触发 Awake/OnEnable，又保证 LocalEquipWeapon Instantiate 后直接激活。
            GameObject clone = UnityEngine.Object.Instantiate(templatePrefab, _weaponPrefabHolder.transform, false);
            clone.name = prefabName;
            clone.SetActive(true);

            WeaponSimple oldSimple = clone.GetComponent<WeaponSimple>();
            WeaponSimple_SwordAndShield oldSns = clone.GetComponent<WeaponSimple_SwordAndShield>();

            // 先提取需要复用的基础渲染节点与深拷贝后的攻击数据（仅保留前 2 段普攻与冲刺攻击）
            EWeaponType weaponType = oldSimple != null ? oldSimple.weaponType : EWeaponType.SwordAndShield;
            float attackWeight = oldSimple != null ? oldSimple.attackWeightPerSwing : 0.33f;
            float swingYOffset = oldSimple != null ? oldSimple.swingYOffset : 1f;
            float atkSpeedAmp = oldSimple != null ? oldSimple.attackSpeedAmplify : 0f;
            Transform mainWeapon = oldSimple != null ? oldSimple.mainWeapon : null;
            UnityEngine.Rendering.SortingGroup mainWeaponRenderer = oldSimple != null ? oldSimple.mainWeaponRenderer : null;
            NewWeaponBody mainWeaponBody = oldSimple != null ? oldSimple.mainWeaponBody : null;
            WeaponShoulder.EAxisType mainWeaponAxis = oldSimple != null ? oldSimple.mainWeaponAxis : WeaponShoulder.EAxisType.YAxis;
            int dashAvailable = oldSimple != null ? oldSimple.isDashAttackAvailable : 1;

            NewWeaponFireData[] basicClones = CloneBasicTwoHits(oldSimple != null ? oldSimple.basicComboAttacks : null);
            NewWeaponFireData[] dashClones = CloneFireDataArray(oldSimple != null ? oldSimple.dashAttacks : null);
            MicroActionInformation[] oldActions = oldSimple != null ? oldSimple.actions : null;
            Sprite basicIcon = oldActions != null && oldActions.Length > 0 && oldActions[0] != null ? oldActions[0].icon : null;
            Sprite dashIcon = oldActions != null && oldActions.Length > 1 && oldActions[1] != null ? oldActions[1].icon : basicIcon;
            Sprite specialIcon = oldActions != null && oldActions.Length > 2 && oldActions[2] != null ? oldActions[2].icon : basicIcon;

            // 彻底销毁原版副手盾牌对象（CHARM 设定为纯单手持武器，不携带原版副手盾）
            if (oldSns != null && oldSns.shieldBody != null)
            {
                if (oldSns.shieldBody.weaponStencilRenderer != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldSns.shieldBody.weaponStencilRenderer.gameObject);
                }
                UnityEngine.Object.DestroyImmediate(oldSns.shieldBody.gameObject);
            }
            if (oldSimple != null)
            {
                if (oldSimple.subWeaponBody != null && oldSimple.subWeaponBody.weaponStencilRenderer != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldSimple.subWeaponBody.weaponStencilRenderer.gameObject);
                }
                if (oldSimple.subWeapon != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldSimple.subWeapon.gameObject);
                }
                UnityEngine.Object.DestroyImmediate(oldSimple);
            }

            // 挂载完全独立的 WeaponSimple_Charm 子类，脱离 WeaponSimple_SwordAndShield
            WeaponSimple_Charm charmWeapon = clone.AddComponent<WeaponSimple_Charm>();
            charmWeapon.weaponType = weaponType;
            charmWeapon.attackWeightPerSwing = attackWeight;
            charmWeapon.swingYOffset = swingYOffset;
            charmWeapon.attackSpeedAmplify = atkSpeedAmp;
            charmWeapon.mainWeapon = mainWeapon;
            charmWeapon.mainWeaponRenderer = mainWeaponRenderer;
            charmWeapon.mainWeaponBody = mainWeaponBody;
            charmWeapon.mainWeaponAxis = mainWeaponAxis;
            charmWeapon.subWeapon = null;
            charmWeapon.subWeaponRenderer = null;
            charmWeapon.subWeaponBody = null;
            charmWeapon.isDashAttackAvailable = dashAvailable;
            charmWeapon.basicComboAttacks = basicClones;
            charmWeapon.dashAttacks = dashClones;
            charmWeapon.specialAttacks = Array.Empty<NewWeaponFireData>();
            if (upgradeEffectKeys != null && upgradeEffectKeys.Length > 0)
            {
                List<WeaponAddon> addonList = new List<WeaponAddon>(upgradeEffectKeys.Length);
                for (int i = 0; i < upgradeEffectKeys.Length; i++)
                {
                    if (string.IsNullOrEmpty(upgradeEffectKeys[i]))
                    {
                        continue;
                    }
                    WeaponAddon upgradeAddon = clone.AddComponent<WeaponAddon>();
                    upgradeAddon.parent = charmWeapon;
                    upgradeAddon.effectText = new LocalizedString(upgradeEffectKeys[i]);
                    addonList.Add(upgradeAddon);
                }
                charmWeapon.addons = addonList.ToArray();
            }
            else
            {
                charmWeapon.addons = Array.Empty<WeaponAddon>();
            }
            charmWeapon.finalComboIdx = 1;
            charmWeapon.actions = new MicroActionInformation[]
            {
                new MicroActionInformation(
                    new LocalizedString(ModConstants.WeaponActionBasicNameKey),
                    new LocalizedString(ModConstants.WeaponActionBasicDescKey),
                    basicIcon,
                    new LocalizedString(ModConstants.WeaponActionBasicCmdKey)),
                new MicroActionInformation(
                    new LocalizedString(ModConstants.WeaponActionDashNameKey),
                    new LocalizedString(ModConstants.WeaponActionDashDescKey),
                    dashIcon,
                    new LocalizedString(ModConstants.WeaponActionDashCmdKey)),
                new MicroActionInformation(
                    new LocalizedString(ModConstants.WeaponActionSpecialNameKey),
                    new LocalizedString(ModConstants.WeaponActionSpecialDescKey),
                    specialIcon,
                    new LocalizedString(ModConstants.WeaponActionSpecialCmdKey))
            };

            Debug.Log($"{ModConstants.LogPrefix} 已创建独立武器预制体 {prefabName}（addons={charmWeapon.addons.Length}）。");
            return clone;
        }

        private static NewWeaponFireData[] CloneBasicTwoHits(NewWeaponFireData[] source)
        {
            if (source == null || source.Length == 0)
            {
                return Array.Empty<NewWeaponFireData>();
            }

            int count = Mathf.Min(2, source.Length);
            NewWeaponFireData[] copy = new NewWeaponFireData[count];
            for (int i = 0; i < count; i++)
            {
                if (source[i] != null)
                {
                    NewWeaponFireData cloned = UnityEngine.Object.Instantiate(source[i]);
                    cloned.name = source[i].name + "_CHARM";
                    ClonedFireDatas.Add(cloned);
                    copy[i] = cloned;
                }
            }
            return copy;
        }

        private static NewWeaponFireData[] CloneFireDataArray(NewWeaponFireData[] source)
        {
            if (source == null || source.Length == 0)
            {
                return Array.Empty<NewWeaponFireData>();
            }

            NewWeaponFireData[] copy = new NewWeaponFireData[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                if (source[i] != null)
                {
                    NewWeaponFireData cloned = UnityEngine.Object.Instantiate(source[i]);
                    cloned.name = source[i].name + "_CHARM";
                    ClonedFireDatas.Add(cloned);
                    copy[i] = cloned;
                }
            }
            return copy;
        }

        private static void RegisterTier(
            WorkshopModContext context,
            WeaponEntity template,
            GameObject independentPrefab,
            float nativePpu,
            int id,
            string assetName,
            string nameKey,
            string iconPath,
            int enhanceFromId,
            bool isDefaultWeapon)
        {
            Sprite customIcon = SpriteLoader.LoadPixelSprite(context, iconPath, nativePpu, new Vector2(0.5f, 0.5f));
            Sprite handSprite = SpriteLoader.LoadPixelSprite(context, iconPath, nativePpu, new Vector2(0.5f, ModConstants.HandWeaponPivotY));
            if (handSprite != null)
            {
                HandSpritesByWeaponId[id] = handSprite;
            }

            WeaponEntity charm = ScriptableObject.CreateInstance<WeaponEntity>();
            charm.name = assetName;
            charm.id = id;
            charm.enabled = true;
            charm.activeState = WeaponEntity.EActiveState.Active;
            charm.aName = new LocalizedString(nameKey);
            charm.icon = customIcon != null ? customIcon : template.icon;
            charm.bigIcon = customIcon != null ? customIcon : template.bigIcon;
            charm.mainWeaponPrefab = independentPrefab != null ? independentPrefab : template.mainWeaponPrefab;
            charm.subWeaponPrefab = template.subWeaponPrefab;
            charm.standardEnhancements = new List<EnhancementMetadata>();
            charm.isDefaultWeapon = isDefaultWeapon;
            charm.enhanceFromId = enhanceFromId;
            charm.unlockMiniscript = ModConstants.DefaultUnlockMiniscript;

            WeaponDatabase.Register(charm);
            Debug.Log($"{ModConstants.LogPrefix} 已注册武器 CHARM {ModConstants.GetCharmTier(id)} 阶 (id={id}, enhanceFromId={enhanceFromId}, icon={(customIcon != null ? iconPath : "模板图标兜底")})。");
        }

        private static WeaponEntity FindSwordAndShieldTemplate()
        {
            List<WeaponEntity> baseWeapons = WeaponDatabase.GetBaseWeapons();
            if (baseWeapons == null)
            {
                return null;
            }

            for (int i = 0; i < baseWeapons.Count; i++)
            {
                WeaponEntity candidate = baseWeapons[i];
                if (candidate == null || candidate.mainWeaponPrefab == null)
                {
                    continue;
                }

                WeaponSimple simple = candidate.mainWeaponPrefab.GetComponent<WeaponSimple>();
                if (simple != null && simple.weaponType == EWeaponType.SwordAndShield)
                {
                    return candidate;
                }
            }

            return null;
        }

        private static void LogTemplateDiagnostics(WeaponEntity template)
        {
            string mainName = template.mainWeaponPrefab != null ? template.mainWeaponPrefab.name : "null";
            string subName = template.subWeaponPrefab != null ? template.subWeaponPrefab.name : "null";
            string iconInfo = template.icon != null
                ? $"{template.icon.rect.width}x{template.icon.rect.height}, ppu={template.icon.pixelsPerUnit}, filter={(template.icon.texture != null ? template.icon.texture.filterMode.ToString() : "null")}"
                : "null";

            Debug.Log(
                $"{ModConstants.LogPrefix} 定位原版剑盾模板: id={template.id}, mainPrefab={mainName}, subPrefab={subName}, icon=({iconInfo})");
        }
    }
}
