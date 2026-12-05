using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace alcharmnine
{
    /// <summary>
    /// 完全独立的 CHARM（冈格尼尔 / 冈格尼尔·改 / 双叉戟）武器行为类。
    /// 直接继承 WeaponSimple，彻底脱离原版 WeaponSimple_SwordAndShield 与其 Animator 连段状态机：
    /// - 普攻：纯代码驱动 1 段 ↔ 2 段无限循环（无第 3 段快刺与后摇），受攻速词条加成；
    /// - 冲刺攻击：360° 大回环（2 倍普攻范围 + 95% 白色像素环刀光 + 给球 +150% 速度）；
    /// - 右键防御：360° 护盾（横剑居中展示 + 举盾推球 + 持续弹球/满速穿盾）；
    /// - 特殊攻击（举盾 + 攻击）：耗 10 蓝召回场上球高速飞回（沿途出伤）或无球时直接召唤，0.05s 间隔依次发射。
    /// </summary>
    public class WeaponSimple_Charm : WeaponSimple
    {
        private const int SwingTypeBasic1 = 0;
        private const int SwingTypeBasic2 = 1;
        private const int SwingTypeDash360 = 2;

        // 模组专用 SyncVar（经 InitSyncObject 注册，不依赖 Mirror Weaver）
        private readonly SyncVar<int> _syncedSwingSeq = new SyncVar<int>(0);
        private readonly SyncVar<int> _syncedSwingType = new SyncVar<int>(0);
        private readonly SyncVar<float> _syncedSwingAimAngle = new SyncVar<float>(0f);
        private readonly SyncVar<float> _syncedSwingDuration = new SyncVar<float>(ModConstants.WeaponBasic1Duration);
        private readonly SyncVar<bool> _syncedGuarding = new SyncVar<bool>(false);
        private readonly List<CombatBehaviour> _reusableSharedTarget = new List<CombatBehaviour>(16);

        // 服务端输入与挥击状态
        private bool _isAttackButtonDown;
        private bool _isGuardButtonDown;
        private bool _isServerSwinging;
        private bool _serverHitFired;
        private int _serverSwingType;
        private int _nextBasicComboIdx;
        private float _serverSwingElapsed;
        private float _serverSwingDuration;
        private float _serverHitDelay;
        private Vector3 _serverSwingAimDelta;
        private bool _queuedNextBasic;
        private bool _pendingDashAttack;
        private float _lastSwingEndTime = -10f;
        private float _lastSpecialTime = -10f;

        // 客户端（含房主）视觉插值状态
        private int _lastSeenSwingSeq;
        private bool _clientSwinging;
        private bool _clientSlashFxSpawned;
        private int _clientSwingType;
        private float _clientSwingStartTime;
        private float _clientSwingDuration = ModConstants.WeaponBasic1Duration;
        private float _clientSwingAimAngle;
        private int _appliedWeaponId = -1;
        private Sprite _appliedHandSprite;

        public override bool CanCast => !_syncedGuarding.Value;

        public WeaponSimple_Charm()
        {
            InitSyncObject(_syncedSwingSeq);
            InitSyncObject(_syncedSwingType);
            InitSyncObject(_syncedSwingAimAngle);
            InitSyncObject(_syncedSwingDuration);
            InitSyncObject(_syncedGuarding);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _lastSeenSwingSeq = _syncedSwingSeq.Value;
            ApplyHandSprite();
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _isAttackButtonDown = false;
            _isGuardButtonDown = false;
            _queuedNextBasic = false;
            _pendingDashAttack = false;
            EndServerSwingIfNeeded();
            StopGuardOnServer();
        }

        public override void AttackButtonDown(int dashAttack)
        {
            base.AttackButtonDown(dashAttack);
            if (!isServer || Networkowner == null)
            {
                return;
            }

            PlayerAvatar player = Networkowner.unitAvatar as PlayerAvatar;
            if (player != null && OrbCombatManager.IsPlayerInSpecialLockout(player))
            {
                return;
            }

            // 右键举盾期间按攻击键 -> 特殊攻击（耗 10 蓝召回/召唤球，武器本身无伤害）
            if (_isGuardButtonDown || _syncedGuarding.Value)
            {
                TryTriggerSpecialAttackOnServer(player);
                return;
            }

            _isAttackButtonDown = true;

            if (dashAttack > 0 && isDashAttackAvailable >= 1)
            {
                UnitAvatar unit = Networkowner.unitAvatar;
                bool isDashing = unit != null && unit.CurrentDashModule != null && unit.CurrentDashModule.IsDashing;
                if (isDashing)
                {
                    // 先让角色完整冲刺过去，抵达终点后再释放 200% 范围 360° 回旋斩
                    _pendingDashAttack = true;
                    _queuedNextBasic = false;
                    return;
                }

                if (!_isServerSwinging || (_serverSwingElapsed >= _serverSwingDuration * ModConstants.WeaponComboBufferThreshold))
                {
                    _pendingDashAttack = false;
                    StartServerSwing(SwingTypeDash360);
                }
                return;
            }

            if (!_isServerSwinging)
            {
                if (Time.time - _lastSwingEndTime > ModConstants.WeaponComboResetIdleSeconds)
                {
                    _nextBasicComboIdx = SwingTypeBasic1;
                }
                StartServerSwing(_nextBasicComboIdx);
            }
            else if (_serverSwingElapsed >= _serverSwingDuration * ModConstants.WeaponComboBufferThreshold)
            {
                _queuedNextBasic = true;
            }
        }

        public override void AttackButtonUp()
        {
            base.AttackButtonUp();
            _isAttackButtonDown = false;
        }

        public override void SubAttackButtonDown()
        {
            base.SubAttackButtonDown();
            if (!isServer || Networkowner == null)
            {
                return;
            }

            _isGuardButtonDown = true;
            if (!_isServerSwinging)
            {
                StartGuardOnServer();
            }
        }

        public override void SubAttackButtonUp()
        {
            base.SubAttackButtonUp();
            if (!isServer)
            {
                return;
            }

            _isGuardButtonDown = false;
            StopGuardOnServer();
        }

        private void Update()
        {
            if (isServer)
            {
                UpdateServerCombat(Time.deltaTime);
            }

            if (isClient)
            {
                PollClientSwingSync();
            }
        }

        private void LateUpdate()
        {
            if (!isClient)
            {
                return;
            }

            if (_appliedWeaponId != entityId || _appliedHandSprite == null)
            {
                ApplyHandSprite();
            }
            else
            {
                EnforceHandSprite();
            }

            UpdateProceduralWeaponPose();
        }

        private void UpdateServerCombat(float dt)
        {
            if (Networkowner == null || Networkowner.unitAvatar == null)
            {
                return;
            }

            UnitAvatar unit = Networkowner.unitAvatar;
            PlayerAvatar player = unit as PlayerAvatar;

            if (unit.IsDead)
            {
                _pendingDashAttack = false;
                EndServerSwingIfNeeded();
                StopGuardOnServer();
                return;
            }

            if (_pendingDashAttack)
            {
                if (player != null && OrbCombatManager.IsPlayerInSpecialLockout(player))
                {
                    _pendingDashAttack = false;
                }
                else
                {
                    bool isDashing = unit.CurrentDashModule != null && unit.CurrentDashModule.IsDashing;
                    if (!isDashing)
                    {
                        _pendingDashAttack = false;
                        StartServerSwing(SwingTypeDash360);
                    }
                    else
                    {
                        // 冲刺位移尚未结束，保持等待直至抵达终点
                        return;
                    }
                }
            }

            if (_isServerSwinging)
            {
                _serverSwingElapsed += dt;

                if (!_serverHitFired && _serverSwingElapsed >= _serverHitDelay)
                {
                    _serverHitFired = true;
                    FireServerSwingHitbox();
                }

                if (_serverSwingElapsed >= _serverSwingDuration)
                {
                    EndServerSwingIfNeeded();

                    bool lockedOut = player != null && OrbCombatManager.IsPlayerInSpecialLockout(player);
                    if (_isGuardButtonDown)
                    {
                        StartGuardOnServer();
                    }
                    else if (!lockedOut && (_queuedNextBasic || _isAttackButtonDown) && unit.CanMove && unit.blockMoveByInput <= 0)
                    {
                        _queuedNextBasic = false;
                        StartServerSwing(_nextBasicComboIdx);
                    }
                }
                return;
            }

            // 若服务端护盾已被打碎（MP 归零破盾）或被外力取消，立即同步收起横剑姿态与举盾标志
            if (_syncedGuarding.Value && !unit.isGuardEnabled)
            {
                StopGuardOnServer();
            }

            // 非挥击态：持续按住右键且满足原版举盾条件（未破盾且有蓝）时自动举盾；持续按住左键自动无缝 1↔2 循环挥砍
            if (_isGuardButtonDown)
            {
                if (!_syncedGuarding.Value && CanStartGuard(unit))
                {
                    StartGuardOnServer();
                }
                return;
            }

            bool isLockedOut = player != null && OrbCombatManager.IsPlayerInSpecialLockout(player);
            if (_isAttackButtonDown && !isLockedOut && unit.CanMove && unit.blockMoveByInput <= 0)
            {
                StartServerSwing(_nextBasicComboIdx);
            }
        }

        private void StartServerSwing(int swingType)
        {
            if (Networkowner == null || Networkowner.unitAvatar == null)
            {
                return;
            }

            StopGuardOnServer();
            EndServerSwingIfNeeded();

            float atkSpeed = ComputeAttackSpeedMultiplier(Networkowner.unitAvatar);
            Vector3 aimDelta = ResolveServerAimDelta();
            Networkowner.NetworkattackDirection = aimDelta;

            _isServerSwinging = true;
            _serverHitFired = false;
            _serverSwingType = swingType;
            _serverSwingElapsed = 0f;
            _serverSwingAimDelta = aimDelta;
            _queuedNextBasic = false;

            if (swingType == SwingTypeDash360)
            {
                _serverSwingDuration = ModConstants.WeaponDashSwingDuration / atkSpeed;
                _serverHitDelay = ModConstants.WeaponDashHitDelay / atkSpeed;
                Networkowner.BeginAttackAnimationFullyManual(10);
                Networkowner.OnBeginDashAttackAnimation?.Invoke();
            }
            else if (swingType == SwingTypeBasic2)
            {
                _serverSwingDuration = ModConstants.WeaponBasic2Duration / atkSpeed;
                _serverHitDelay = ModConstants.WeaponBasic2HitDelay / atkSpeed;
                _nextBasicComboIdx = SwingTypeBasic1;
                Networkowner.BeginAttackAnimationFullyManual(swingType);
            }
            else
            {
                _serverSwingDuration = ModConstants.WeaponBasic1Duration / atkSpeed;
                _serverHitDelay = ModConstants.WeaponBasic1HitDelay / atkSpeed;
                _nextBasicComboIdx = SwingTypeBasic2;
                Networkowner.BeginAttackAnimationFullyManual(swingType);
            }

            float aimAngleDeg = Mathf.Atan2(aimDelta.y, aimDelta.x) * Mathf.Rad2Deg;
            _syncedSwingType.Value = swingType;
            _syncedSwingAimAngle.Value = aimAngleDeg;
            _syncedSwingDuration.Value = _serverSwingDuration;
            _syncedSwingSeq.Value = _syncedSwingSeq.Value + 1;
        }

        private void FireServerSwingHitbox()
        {
            if (Networkowner == null || Networkowner.unitAvatar == null)
            {
                return;
            }

            _reusableSharedTarget.Clear();
            OrbWeaponHitPatch.ResetSwingHitSet(_reusableSharedTarget);

            if (_serverSwingType == SwingTypeDash360)
            {
                Vector3 firePos = Networkowner.unitAvatar.transform.position;
                CreateDashAttackProjectile(0, firePos, _serverSwingAimDelta, _reusableSharedTarget, 1f, 1f, 0);
            }
            else
            {
                int comboIdx = (_serverSwingType == SwingTypeBasic2 && basicComboAttacks != null && basicComboAttacks.Length > 1)
                    ? 1
                    : 0;
                CreateBasicAttackProjectile(comboIdx, _serverSwingAimDelta, _reusableSharedTarget, 1f, 0, string.Empty);
                // 补发原版 CreateBasicAttackSwing 触发的挥砍事件（供驱邪剑鞘刀气等神器监听）
                Networkowner.OnBaisAttackSwing?.Invoke(comboIdx);
            }

            // 必须在创建投射物（递增 _globalAttackSeq）之后再触发首次生球，保证首击防误打序号过滤生效
            if (Networkowner.unitAvatar is PlayerAvatar player)
            {
                OrbCombatManager.HandleCharmBasicAttackServerside(player, _serverSwingAimDelta, entityId);
            }
        }

        private void EndServerSwingIfNeeded()
        {
            if (!_isServerSwinging)
            {
                return;
            }

            _isServerSwinging = false;
            _serverHitFired = false;
            _lastSwingEndTime = Time.time;
            if (Networkowner != null && Networkowner.currentWeaponSwing != -1)
            {
                Networkowner.EndAttackAnimationFullyManual();
            }
        }

        private static bool CanStartGuard(UnitAvatar unit)
        {
            if (unit == null || unit.IsDead || !unit.IsAvailableGuard)
            {
                return false;
            }

            return unit.GetCustomStatUnsafe("INFINITYMP") > 0 || unit.MP > 0;
        }

        private void StartGuardOnServer()
        {
            if (Networkowner == null || Networkowner.unitAvatar == null)
            {
                return;
            }

            UnitAvatar unit = Networkowner.unitAvatar;
            if (!CanStartGuard(unit))
            {
                StopGuardOnServer();
                return;
            }

            Networkowner.StartGuardCustomAngle(ModConstants.GuardFullAngle);
            _syncedGuarding.Value = unit.isGuardEnabled;
        }

        private void StopGuardOnServer()
        {
            if (_syncedGuarding.Value)
            {
                _syncedGuarding.Value = false;
            }

            if (Networkowner != null)
            {
                Networkowner.StopGuard();
            }
        }

        private void TryTriggerSpecialAttackOnServer(PlayerAvatar player)
        {
            if (player == null)
            {
                return;
            }

            if (Time.time - _lastSpecialTime < ModConstants.CharmSpecialAttackMinInterval)
            {
                return;
            }

            bool hasInfinityMp = player.GetCustomStatUnsafe("INFINITYMP") > 0;
            if (!hasInfinityMp && player.MP < ModConstants.CharmSpecialAttackMpCost)
            {
                player.WriteSystemMessage("Low MP!", 1.5f, false);
                return;
            }

            Vector2 facing = ResolveServerAimDelta();
            if (facing.sqrMagnitude < 0.0001f)
            {
                facing = Vector2.right;
            }
            facing.Normalize();

            if (OrbCombatManager.HasActiveOrbs(player))
            {
                if (!hasInfinityMp)
                {
                    player.UseMp(ModConstants.CharmSpecialAttackMpCost);
                }
                _lastSpecialTime = Time.time;
                Networkowner.OnBeginSpecialAttackAnimation?.Invoke(0);
                Networkowner.OnSpecialAttackSwing?.Invoke(0);
                int recalled = OrbCombatManager.RecallOrbsSpecialServerside(player, facing);
                Networkowner.OnEndSpecialAttackAnimation?.Invoke();
                if (ModConstants.EnableVerboseCombatLogs)
                {
                    Debug.Log($"{ModConstants.LogPrefix} 独立特殊攻击 (owner={player.netId})：耗 {ModConstants.CharmSpecialAttackMpCost} 蓝，召回 {recalled} 个球。");
                }
            }
            else
            {
                int summoned = OrbCombatManager.SummonOrbsSpecialServerside(player, facing, entityId);
                if (summoned > 0)
                {
                    if (!hasInfinityMp)
                    {
                        player.UseMp(ModConstants.CharmSpecialAttackMpCost);
                    }
                    _lastSpecialTime = Time.time;
                    Networkowner.OnBeginSpecialAttackAnimation?.Invoke(0);
                    Networkowner.OnSpecialAttackSwing?.Invoke(0);
                    Networkowner.OnEndSpecialAttackAnimation?.Invoke();
                    if (ModConstants.EnableVerboseCombatLogs)
                    {
                        Debug.Log($"{ModConstants.LogPrefix} 独立特殊攻击 (owner={player.netId})：耗 {ModConstants.CharmSpecialAttackMpCost} 蓝，召唤 {summoned} 个球。");
                    }
                }
            }
        }

        private Vector3 ResolveServerAimDelta()
        {
            if (Networkowner == null || Networkowner.unitAvatar == null)
            {
                return Vector3.right;
            }

            UnitAvatar unit = Networkowner.unitAvatar;
            Vector2 delta = unit.CurrentLookingPosition - (Vector2)unit.transform.position;
            if (delta.sqrMagnitude < 0.0001f)
            {
                delta = Networkowner.aimedPositionClientside - Networkowner.transform.position;
            }
            if (delta.sqrMagnitude < 0.0001f)
            {
                delta = unit.currentLookingLocalPosition_Server;
            }
            if (delta.sqrMagnitude < 0.0001f)
            {
                delta = Vector2.right;
            }
            return new Vector3(delta.x, delta.y, 0f).normalized;
        }

        private float ComputeAttackSpeedMultiplier(UnitAvatar unit)
        {
            if (unit == null)
            {
                return 1f;
            }

            float amp = 1f + attackSpeedAmplify;
            float speed = ((float)unit.GetCustomStat(ECustomStat.AttackSpeed) * amp + 100f) / 100f;
            float fixedSpeed = (float)unit.GetCustomStatUnsafe("FIXEDATTACKSPEED") / 100f;
            if (fixedSpeed > 0f)
            {
                speed = fixedSpeed;
            }
            return Mathf.Clamp(speed, ModConstants.WeaponAttackSpeedMin, ModConstants.WeaponAttackSpeedMax);
        }

        // ---- 客户端视觉同步与纯代码挥剑插值 ----

        private void PollClientSwingSync()
        {
            int seq = _syncedSwingSeq.Value;
            if (seq == _lastSeenSwingSeq)
            {
                return;
            }

            _lastSeenSwingSeq = seq;
            _clientSwinging = true;
            _clientSlashFxSpawned = false;
            _clientSwingType = _syncedSwingType.Value;
            _clientSwingAimAngle = _syncedSwingAimAngle.Value;
            _clientSwingDuration = Mathf.Max(0.06f, _syncedSwingDuration.Value);
            _clientSwingStartTime = Time.time;

            if (_clientSwingType == SwingTypeDash360)
            {
                _clientSlashFxSpawned = true;
                SpawnClientSlashFx(_clientSwingType, _clientSwingAimAngle);
            }
        }

        private void SpawnClientSlashFx(int swingType, float aimAngleDeg)
        {
            if (Networkowner == null || Networkowner.unitAvatar == null)
            {
                return;
            }

            UnitAvatar unit = Networkowner.unitAvatar;
            float shoulderY = Networkowner.shoulder != null ? Networkowner.shoulder.Position.y : 0.55f;
            float rangeBonus = (float)unit.GetCustomStat(ECustomStat.WeaponRange) / 100f;

            if (swingType == SwingTypeDash360)
            {
                float hitRadius = ResolveDashHitRadius(rangeBonus) * ModConstants.CharmDashRangeScaleMultiplier;
                Vector3 center = unit.transform.position + new Vector3(0f, shoulderY, 0f);
                CharmSlashFxBuilder.SpawnDashRing(unit, center, hitRadius * ModConstants.DashRingRadiusRatio);
            }
            else
            {
                float sweepSign = swingType == SwingTypeBasic1 ? -1f : 1f;
                CharmSlashFxBuilder.SpawnBasicSlash(
                    unit,
                    shoulderY,
                    aimAngleDeg,
                    ModConstants.SlashArcOuterRadius * (1f + rangeBonus),
                    sweepSign);
            }
        }

        private float ResolveDashHitRadius(float rangeBonus)
        {
            NewWeaponFireData data = GetDashAttack(0);
            NewWeaponFireData_MeleeAttack melee = data as NewWeaponFireData_MeleeAttack;
            if (melee != null && melee.projectilePrefab != null)
            {
                MeleeCollision_Circle circle = melee.projectilePrefab.GetComponent<MeleeCollision_Circle>();
                if (circle != null)
                {
                    return circle.radius * (1f + rangeBonus);
                }

                MeleeCollision generic = melee.projectilePrefab.GetComponent<MeleeCollision>();
                if (generic != null)
                {
                    Vector2 size = generic.GetSize(0f);
                    float r = Mathf.Max(size.x, size.y) * 0.5f;
                    if (r > 0.1f)
                    {
                        return r * (1f + rangeBonus);
                    }
                }
            }

            return ModConstants.DashRingFallbackRadius * (1f + rangeBonus);
        }

        private void ApplyHandSprite()
        {
            _appliedWeaponId = entityId;
            Sprite handSprite = WeaponRegistry.GetHandSprite(entityId);
            if (handSprite == null)
            {
                WeaponEntity entity = WeaponDatabase.FindWeaponById(entityId);
                handSprite = entity != null ? entity.icon : null;
            }

            _appliedHandSprite = handSprite;
            EnforceHandSprite();
        }

        private void EnforceHandSprite()
        {
            if (_appliedHandSprite == null || mainWeaponBody == null)
            {
                return;
            }

            if (mainWeaponBody.weaponSpriteRenderer != null &&
                mainWeaponBody.weaponSpriteRenderer.sprite != _appliedHandSprite)
            {
                mainWeaponBody.weaponSpriteRenderer.sprite = _appliedHandSprite;
            }

            if (mainWeaponBody.weaponStencilRenderer != null &&
                mainWeaponBody.weaponStencilRenderer.sprite != _appliedHandSprite)
            {
                mainWeaponBody.weaponStencilRenderer.sprite = _appliedHandSprite;
            }
        }

        private void UpdateProceduralWeaponPose()
        {
            if (mainWeapon == null || Networkowner == null || Networkowner.unitAvatar == null)
            {
                return;
            }

            UnitAvatar unit = Networkowner.unitAvatar;
            Transform ownerTransform = unit.transform;
            float facingSign = ownerTransform.localScale.x >= 0f ? 1f : -1f;
            float shoulderY = Networkowner.shoulder != null ? Networkowner.shoulder.Position.y : 0.52f;
            Vector3 pivotOrigin = ownerTransform.position + new Vector3(0f, shoulderY, 0f);

            if (_clientSwinging)
            {
                float elapsed = Time.time - _clientSwingStartTime;
                if (elapsed >= _clientSwingDuration)
                {
                    _clientSwinging = false;
                }
                else
                {
                    float p = Mathf.Clamp01(elapsed / _clientSwingDuration);
                    float targetAngleDeg;
                    if (_clientSwingType == SwingTypeDash360)
                    {
                        float sp = Mathf.Clamp01(p / ModConstants.WeaponDashSpinEndNorm);
                        float ease = 1f - (1f - sp) * (1f - sp) * (1f - sp);
                        targetAngleDeg = _clientSwingAimAngle + 360f * ease;
                    }
                    else
                    {
                        bool isBasic1 = _clientSwingType == SwingTypeBasic1;
                        float startNorm = isBasic1 ? ModConstants.WeaponBasic1SwingStartNorm : ModConstants.WeaponBasic2SwingStartNorm;
                        float endNorm = isBasic1 ? ModConstants.WeaponBasic1SwingEndNorm : ModConstants.WeaponBasic2SwingEndNorm;
                        float startDeg = isBasic1 ? (_clientSwingAimAngle + 76f) : (_clientSwingAimAngle - 76f);
                        float endDeg = isBasic1 ? (_clientSwingAimAngle - 76f) : (_clientSwingAimAngle + 76f);
                        float windupDeg = isBasic1 ? (_clientSwingAimAngle + 84f) : (_clientSwingAimAngle - 84f);

                        if (!_clientSlashFxSpawned && p >= startNorm)
                        {
                            _clientSlashFxSpawned = true;
                            SpawnClientSlashFx(_clientSwingType, _clientSwingAimAngle);
                        }

                        if (p < startNorm)
                        {
                            // 短暂起手蓄势
                            float wp = startNorm > 0.001f ? (p / startNorm) : 1f;
                            targetAngleDeg = Mathf.Lerp(startDeg, windupDeg, wp * wp);
                        }
                        else if (p < endNorm)
                        {
                            // 极快挥斩段（约 0.05~0.06s 扫完整个弧度）
                            float sp = Mathf.Clamp01((p - startNorm) / Mathf.Max(0.001f, endNorm - startNorm));
                            float ease = 1f - (1f - sp) * (1f - sp) * (1f - sp);
                            targetAngleDeg = Mathf.Lerp(windupDeg, endDeg, ease);
                        }
                        else
                        {
                            // 停顿后摇阶段：武器定格在挥斩终点，还原原版砍完停顿手感
                            targetAngleDeg = endDeg;
                        }
                    }

                    // 精灵尖端朝 +Y（90°），因此世界旋转需减去 90° 让尖端对准 targetAngleDeg
                    float rad = targetAngleDeg * Mathf.Deg2Rad;
                    Vector3 offset = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f) * 0.28f;
                    mainWeapon.position = pivotOrigin + offset;
                    mainWeapon.rotation = Quaternion.Euler(0f, 0f, targetAngleDeg - 90f);
                    return;
                }
            }

            bool isGuarding = _syncedGuarding.Value || unit.isGuardEnabled;
            if (isGuarding)
            {
                mainWeapon.rotation = Quaternion.Euler(0f, 0f, facingSign >= 0f ? -90f : 90f);

                Vector3 targetCenter = ownerTransform.position + new Vector3(
                    facingSign * ModConstants.HandGuardCenterOffsetX,
                    ModConstants.HandGuardCenterOffsetY,
                    0f);

                SpriteRenderer sr = mainWeaponBody != null ? mainWeaponBody.weaponSpriteRenderer : null;
                if (sr != null)
                {
                    Vector3 currentCenter = sr.bounds.center;
                    mainWeapon.position += new Vector3(targetCenter.x - currentCenter.x, targetCenter.y - currentCenter.y, 0f);
                }
                else
                {
                    mainWeapon.position = targetCenter;
                }
                return;
            }

            // 待机姿态：单手自然斜握在角色身侧，带轻微呼吸起伏
            float bob = Mathf.Sin(Time.time * 3.2f) * 0.03f;
            float idleAngle = facingSign >= 0f ? -26f : 26f;
            mainWeapon.position = ownerTransform.position + new Vector3(facingSign * 0.24f, 0.36f + bob, 0f);
            mainWeapon.rotation = Quaternion.Euler(0f, 0f, idleAngle);
        }
    }
}
