using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace alcharmnine
{
    public class CharmOrbBehaviour : NetworkBehaviour
    {
        private const float WallCastSkin = 0.04f;
        private static readonly RaycastHit2D[] WallCastHits = new RaycastHit2D[16];
        private static readonly Collider2D[] EnemyOverlapHits = new Collider2D[64];
        private static readonly Collider2D[] GravitySearchHits = new Collider2D[64];

        // 轻量级碰撞体组件缓存（避免每物理帧对同一碰撞体反复 GetComponent / GetComponentInParent）
        private struct CachedColliderMeta
        {
            public bool IsNonWallEntity;
            public bool HasCombatBehaviour;
            public CombatBehaviour CombatBehaviour;
            public UnitAvatar UnitAvatar;
        }

        private static readonly Dictionary<int, CachedColliderMeta> ColliderMetaCache = new Dictionary<int, CachedColliderMeta>(128);
        private static readonly HashSet<string> LoggedHitEventExceptionTargets = new HashSet<string>();

        internal static void ClearStaticCaches()
        {
            ColliderMetaCache.Clear();
            LoggedHitEventExceptionTargets.Clear();
        }

        private static CachedColliderMeta ResolveColliderMeta(Collider2D col)
        {
            int id = col.GetInstanceID();
            if (ColliderMetaCache.TryGetValue(id, out CachedColliderMeta meta))
            {
                // 仅当原先记录为战斗实体但对象已被销毁时失效重查；纯 Interactable 或纯墙体直接命中缓存
                if (!meta.HasCombatBehaviour || meta.CombatBehaviour != null)
                {
                    return meta;
                }
            }

            if (ColliderMetaCache.Count >= 512)
            {
                ColliderMetaCache.Clear();
            }

            Hitbox hitbox = col.GetComponent<Hitbox>();
            CombatBehaviour cb = hitbox != null
                ? hitbox.GetCombatBehaviour(0)
                : col.GetComponentInParent<CombatBehaviour>();
            bool isInteractable = col.GetComponentInParent<Interactable>() != null;

            meta = new CachedColliderMeta
            {
                CombatBehaviour = cb,
                UnitAvatar = cb as UnitAvatar,
                HasCombatBehaviour = cb != null,
                IsNonWallEntity = cb != null || isInteractable
            };
            ColliderMetaCache[id] = meta;
            return meta;
        }

        private readonly SyncVar<Vector2> _syncedPosition = new SyncVar<Vector2>(Vector2.zero);
        private readonly SyncVar<float> _syncedSpeedRatio = new SyncVar<float>(0f);
        private readonly SyncVar<uint> _syncedOwnerNetId = new SyncVar<uint>(0u);

        private readonly HashSet<int> _overlappingTargetIds = new HashSet<int>();
        private readonly HashSet<int> _currentFrameTargetIds = new HashSet<int>();
        private readonly Dictionary<int, float> _damageCooldownUntil = new Dictionary<int, float>();
        private readonly HashSet<int> _recallHitTargetIds = new HashSet<int>();
        private static readonly RaycastHit2D[] RecallSweepHits = new RaycastHit2D[64];

        private bool _isRecalling;
        private float _recallPreSpeed;
        private float _recallForwardDistance;
        private float _recallSpeedBonusMultiplier;
        private float _recallLaunchStaggerDelay;
        private Vector2 _recallFallbackFacing = Vector2.right;

        private float _specialLaunchHoldRemaining;
        private float _specialPendingLaunchSpeed;
        private float _specialHoldForwardDistance;
        private Vector2 _specialFallbackFacing = Vector2.right;

        public bool IsBusyInSpecial => _isRecalling || _specialLaunchHoldRemaining > 0f;

        private Vector2 _serverVelocity;
        private Vector2 _lastNonZeroDirection = Vector2.right;
        private float _baseMoveSpeed;
        private float _maxSpeed;
        private long _serverSpawnAttackSeq;
        private PlayerAvatar _serverOwner;
        private PlayerAvatar _cachedOwnerPlayer;
        private uint _cachedOwnerNetId;
        private WeaponControllerSimple _cachedOwnerWeaponController;
        private float _orphanElapsed;
        private bool _hasBouncedOutsideView;
        private bool _isPiercingGuardShield;
        private float _guardPierceRollCooldownUntil;
        private float _gravityCooldownUntil;
        private bool _wasGravityActiveThisStep;
        private bool _isPhasingToOwner;
        private Vector2 _phaseOriginPos;
        private Vector2 _stuckAnchorPos;
        private float _stuckCheckTimer;
        private int _offscreenWallHitCount;
        private static readonly Collider2D[] WallOverlapHits = new Collider2D[8];

        private bool _isInHitstop;
        private float _hitstopRemaining;
        private Vector2 _preHitstopVelocity;
        private float _pendingHitstopSpeedBonus;
        private Vector2 _pendingHitstopNormal;

        private Transform _visualRoot;
        private TrailRenderer _trailRenderer;
        private SpriteRenderer _bodyRenderer;
        private Transform _beamPivot;
        private SpriteRenderer[] _beamRenderers;
        private float[] _beamAlphas;
        private int _currentBeamTier;
        private bool _visualsInitialized;
        private bool _sortingSynced;
        private uint _syncedSortingOwnerNetId;
        private CircleCollider2D _orbCollider;

        private Vector2 _prevPhysicsPos;
        private Vector2 _currPhysicsPos;
        private bool _hasPhysicsPos;

        public uint OwnerNetId => _syncedOwnerNetId.Value;
        public long ServerSpawnAttackSeq => _serverSpawnAttackSeq;
        internal CircleCollider2D OrbCollider => _orbCollider;

        public CharmOrbBehaviour()
        {
            InitSyncObject(_syncedPosition);
            InitSyncObject(_syncedSpeedRatio);
            InitSyncObject(_syncedOwnerNetId);
        }

        /// <summary>
        /// 在 NetworkServer.Spawn 之前预先写入归属与初始坐标 SyncVar，避免客户端首帧生成包归属为 0u 导致渲染错层。
        /// </summary>
        public void PrepareBeforeServerSpawn(PlayerAvatar owner, Vector2 spawnPos)
        {
            _serverOwner = owner;
            _cachedOwnerPlayer = owner;
            _cachedOwnerNetId = owner != null ? owner.netId : 0u;
            _cachedOwnerWeaponController = owner != null ? owner.GetComponent<WeaponControllerSimple>() : null;
            _syncedOwnerNetId.Value = _cachedOwnerNetId;
            _syncedPosition.Value = spawnPos;
        }

        public void InitializeOnServer(PlayerAvatar owner, Vector2 initialVelocity, float baseMoveSpeed, long spawnAttackSeq)
        {
            if (!isServer)
            {
                return;
            }

            if (CombatManager.Topdown1FLayer >= 0)
            {
                gameObject.layer = CombatManager.Topdown1FLayer;
            }

            float safeBaseSpeed = baseMoveSpeed > 0.1f ? baseMoveSpeed : 5f;
            _baseMoveSpeed = safeBaseSpeed;
            _serverSpawnAttackSeq = spawnAttackSeq;
            _serverOwner = owner;
            _cachedOwnerPlayer = owner;
            _cachedOwnerNetId = owner != null ? owner.netId : 0u;
            _cachedOwnerWeaponController = owner != null ? owner.GetComponent<WeaponControllerSimple>() : null;
            _orphanElapsed = 0f;
            RefreshMaxSpeedFromOwner();
            _hasBouncedOutsideView = false;
            _isPiercingGuardShield = false;
            _guardPierceRollCooldownUntil = 0f;
            _gravityCooldownUntil = 0f;
            _wasGravityActiveThisStep = false;
            _isPhasingToOwner = false;
            _stuckAnchorPos = transform.position;
            _stuckCheckTimer = 0f;
            _offscreenWallHitCount = 0;

            _isInHitstop = false;
            _hitstopRemaining = 0f;
            _preHitstopVelocity = Vector2.zero;
            _pendingHitstopSpeedBonus = 0f;
            _pendingHitstopNormal = Vector2.zero;

            _overlappingTargetIds.Clear();
            _currentFrameTargetIds.Clear();
            _damageCooldownUntil.Clear();
            _recallHitTargetIds.Clear();
            _isRecalling = false;
            _recallPreSpeed = 0f;
            _recallLaunchStaggerDelay = 0f;
            _specialLaunchHoldRemaining = 0f;
            _specialPendingLaunchSpeed = 0f;

            if (initialVelocity.sqrMagnitude > 0.0001f)
            {
                _lastNonZeroDirection = initialVelocity.normalized;
            }
            _serverVelocity = ClampVelocity(initialVelocity);

            _syncedOwnerNetId.Value = owner != null ? owner.netId : 0u;
            _syncedPosition.Value = transform.position;
            _prevPhysicsPos = transform.position;
            _currPhysicsPos = transform.position;
            _hasPhysicsPos = true;
            if (_visualRoot != null)
            {
                _visualRoot.localPosition = Vector3.zero;
            }
            if (_trailRenderer != null)
            {
                _trailRenderer.Clear();
            }
            UpdateSyncedSpeedRatio();
        }

        public void ApplyWeaponHitOnServer(
            PlayerAvatar attacker,
            Vector2 facingDirection,
            float speedMultiplier = ModConstants.OrbHitImpulseSpeedMultiplier)
        {
            if (!isServer)
            {
                return;
            }

            if (attacker != null && attacker.moveSpeed > 0.1f)
            {
                _baseMoveSpeed = attacker.moveSpeed;
            }
            RefreshMaxSpeedFromOwner();

            Vector2 normal = facingDirection.sqrMagnitude > 0.0001f
                ? facingDirection.normalized
                : _lastNonZeroDirection;
            if (normal.sqrMagnitude < 0.0001f)
            {
                normal = Vector2.right;
            }

            float speedBonus = _baseMoveSpeed * speedMultiplier;

            if (!_isInHitstop)
            {
                _preHitstopVelocity = _serverVelocity;
                _pendingHitstopSpeedBonus = speedBonus;
                _pendingHitstopNormal = normal;
                _isInHitstop = true;
            }
            else
            {
                _pendingHitstopSpeedBonus += speedBonus;
                _pendingHitstopNormal = normal;
            }

            _hitstopRemaining = ModConstants.OrbHitstopDuration;
            _serverVelocity = Vector2.zero;
        }

        // 阶段 6：360° 护盾生效的的瞬间，给球叠加“向外”速度 = 基础移速 × OrbGuardPushSpeedMultiplier（仅服务端）
        public void ApplyGuardPushOnServer(PlayerAvatar owner, Vector2 outwardDirection)
        {
            if (!isServer)
            {
                return;
            }

            if (owner != null && owner.moveSpeed > 0.1f)
            {
                _baseMoveSpeed = owner.moveSpeed;
            }
            RefreshMaxSpeedFromOwner();

            Vector2 dir = outwardDirection.sqrMagnitude > 0.0001f ? outwardDirection.normalized : Vector2.right;
            Vector2 push = dir * (_baseMoveSpeed * ModConstants.OrbGuardPushSpeedMultiplier);

            if (_isInHitstop)
            {
                // 頓帧期间速度为 0：累加到頓帧前速度，頓帧结束后统一经钳制
                _preHitstopVelocity += push;
            }
            else
            {
                _serverVelocity = ClampVelocity(_serverVelocity + push);
                if (_serverVelocity.sqrMagnitude > 0.0001f)
                {
                    _lastNonZeroDirection = _serverVelocity.normalized;
                }

                UpdateSyncedSpeedRatio();
            }

            if (ModConstants.EnableVerboseCombatLogs)
            {
                Debug.Log($"{ModConstants.LogPrefix} 护盾推球 (netId={netId}, owner={OwnerNetId}): 方向=({dir.x:F2},{dir.y:F2}), 新速度={(_isInHitstop ? _preHitstopVelocity.magnitude : _serverVelocity.magnitude):F2}");
            }
        }

        // Special attack: fly back to a wall-safe spot in front of the owner like FlameSwordReturn,
        // dealing 1 hit to each enemy along the way, then hold for staggerDelay and launch forward at (preSpeed + 50% baseSpeed).
        public void RecallToFrontOnServer(
            PlayerAvatar owner,
            Vector2 facingDir,
            float forwardDistance,
            float lateralOffset,
            float speedBonusMultiplier,
            float launchStaggerDelay = 0f)
        {
            if (!isServer || owner == null)
            {
                return;
            }

            _serverOwner = owner;
            if (owner.moveSpeed > 0.1f)
            {
                _baseMoveSpeed = owner.moveSpeed;
            }
            RefreshMaxSpeedFromOwner();

            if (!_isRecalling && _specialLaunchHoldRemaining <= 0f)
            {
                _recallPreSpeed = _isInHitstop ? _preHitstopVelocity.magnitude : _serverVelocity.magnitude;
            }

            _recallForwardDistance = forwardDistance;
            _recallSpeedBonusMultiplier = speedBonusMultiplier;
            _recallLaunchStaggerDelay = Mathf.Max(0f, launchStaggerDelay);
            _recallFallbackFacing = facingDir.sqrMagnitude > 0.0001f ? facingDir.normalized : _lastNonZeroDirection;
            if (_recallFallbackFacing.sqrMagnitude < 0.0001f)
            {
                _recallFallbackFacing = Vector2.right;
            }

            _isInHitstop = false;
            _hitstopRemaining = 0f;
            _pendingHitstopSpeedBonus = 0f;
            _pendingHitstopNormal = Vector2.zero;
            _preHitstopVelocity = Vector2.zero;
            _isPiercingGuardShield = false;
            _hasBouncedOutsideView = false;
            _specialLaunchHoldRemaining = 0f;

            _recallHitTargetIds.Clear();
            _isRecalling = true;

            if (ModConstants.EnableVerboseCombatLogs)
            {
                Debug.Log($"{ModConstants.LogPrefix} 开始召回飞行 (netId={netId}, owner={OwnerNetId}): 召回前速度={_recallPreSpeed:F2}, 延迟={_recallLaunchStaggerDelay:F2}s");
            }
        }

        // Special attack summon (when no orbs exist): hold at safe front point for staggerDelay, then launch forward.
        public void StartSpecialDelayedLaunchOnServer(
            PlayerAvatar owner,
            Vector2 facingDir,
            float forwardDistance,
            float staggerDelay,
            float launchSpeed)
        {
            if (!isServer || owner == null)
            {
                return;
            }

            _serverOwner = owner;
            RefreshMaxSpeedFromOwner();
            float minSpeed = _baseMoveSpeed * ModConstants.OrbMinSpeedMultiplier;
            _specialPendingLaunchSpeed = Mathf.Clamp(launchSpeed, minSpeed, _maxSpeed);
            _specialHoldForwardDistance = forwardDistance;
            _specialFallbackFacing = facingDir.sqrMagnitude > 0.0001f ? facingDir.normalized : Vector2.right;
            _specialLaunchHoldRemaining = Mathf.Max(0f, staggerDelay);
            _serverVelocity = Vector2.zero;
            UpdateSyncedSpeedRatio();
        }

        private void StepSpecialLaunchHoldOnServer(float dt)
        {
            PlayerAvatar owner = _serverOwner != null ? _serverOwner : FindOwnerPlayer();
            if (owner == null)
            {
                _specialLaunchHoldRemaining = 0f;
                return;
            }

            Vector2 facing = owner.CurrentLookingPosition - (Vector2)owner.transform.position;
            if (facing.sqrMagnitude < 0.0001f)
            {
                facing = owner.currentLookingLocalPosition_Server;
            }
            if (facing.sqrMagnitude < 0.0001f)
            {
                facing = _specialFallbackFacing;
            }
            facing = facing.normalized;

            float radius = GetEffectiveWorldRadius();
            Vector2 holdPos = ComputeRecallTargetPosition(owner, facing, _specialHoldForwardDistance, radius);

            _specialLaunchHoldRemaining -= dt;
            if (_specialLaunchHoldRemaining <= 0f)
            {
                _specialLaunchHoldRemaining = 0f;
                _lastNonZeroDirection = facing;
                _serverVelocity = facing * _specialPendingLaunchSpeed;
                _prevPhysicsPos = holdPos;
                _currPhysicsPos = holdPos;
                _hasPhysicsPos = true;
                transform.position = new Vector3(holdPos.x, holdPos.y, 0f);
                _syncedPosition.Value = holdPos;
                UpdateSyncedSpeedRatio();
                if (ModConstants.EnableVerboseCombatLogs)
                {
                    Debug.Log($"{ModConstants.LogPrefix} 特殊攻击延迟发射 (netId={netId}, owner={OwnerNetId}): speed={_specialPendingLaunchSpeed:F2}");
                }
                return;
            }

            _serverVelocity = Vector2.zero;
            _prevPhysicsPos = holdPos;
            _currPhysicsPos = holdPos;
            _hasPhysicsPos = true;
            transform.position = new Vector3(holdPos.x, holdPos.y, 0f);
            _syncedPosition.Value = holdPos;
        }

        private void StepRecallFlightOnServer(float dt)
        {
            PlayerAvatar owner = _serverOwner != null ? _serverOwner : FindOwnerPlayer();
            if (owner == null)
            {
                _isRecalling = false;
                _recallHitTargetIds.Clear();
                return;
            }

            if (owner.moveSpeed > 0.1f)
            {
                _baseMoveSpeed = owner.moveSpeed;
            }
            RefreshMaxSpeedFromOwner();

            Vector2 facing = owner.CurrentLookingPosition - (Vector2)owner.transform.position;
            if (facing.sqrMagnitude < 0.0001f)
            {
                facing = owner.currentLookingLocalPosition_Server;
            }
            if (facing.sqrMagnitude < 0.0001f)
            {
                facing = _recallFallbackFacing;
            }
            facing = facing.normalized;

            float radius = GetEffectiveWorldRadius();
            Vector2 targetPos = ComputeRecallTargetPosition(owner, facing, _recallForwardDistance, radius);
            Vector2 prevPos = transform.position;
            Vector2 toTarget = targetPos - prevPos;
            float dist = toTarget.magnitude;
            float stepDist = Mathf.Max(ModConstants.OrbRecallMinSpeed, dist * ModConstants.OrbRecallApproachRate) * dt;

            if (dist <= ModConstants.OrbRecallArriveDistance || stepDist >= dist)
            {
                ApplyRecallPathDamageOnServer(owner, prevPos, targetPos, radius);

                float minSpeed = _baseMoveSpeed * ModConstants.OrbMinSpeedMultiplier;
                float maxSpeed = _maxSpeed;
                float launchSpeed = Mathf.Clamp(_recallPreSpeed + _baseMoveSpeed * _recallSpeedBonusMultiplier, minSpeed, maxSpeed);

                _isRecalling = false;
                _recallHitTargetIds.Clear();

                if (_recallLaunchStaggerDelay > 0.0001f)
                {
                    _specialPendingLaunchSpeed = launchSpeed;
                    _specialHoldForwardDistance = _recallForwardDistance;
                    _specialFallbackFacing = facing;
                    _specialLaunchHoldRemaining = _recallLaunchStaggerDelay;
                    _recallLaunchStaggerDelay = 0f;
                    _serverVelocity = Vector2.zero;
                }
                else
                {
                    _lastNonZeroDirection = facing;
                    _serverVelocity = facing * launchSpeed;
                }

                _prevPhysicsPos = prevPos;
                _currPhysicsPos = targetPos;
                _hasPhysicsPos = true;
                transform.position = new Vector3(targetPos.x, targetPos.y, 0f);
                _syncedPosition.Value = targetPos;
                UpdateSyncedSpeedRatio();

                Debug.Log($"{ModConstants.LogPrefix} 召回抵达 (netId={netId}): pos=({targetPos.x:F2},{targetPos.y:F2}), speed={launchSpeed:F2}, hold={_specialLaunchHoldRemaining:F2}s");
                return;
            }

            Vector2 moveDir = toTarget / dist;
            Vector2 nextPos = prevPos + moveDir * stepDist;
            ApplyRecallPathDamageOnServer(owner, prevPos, nextPos, radius);

            _lastNonZeroDirection = moveDir;
            _serverVelocity = moveDir * (stepDist / Mathf.Max(0.0001f, dt));
            _prevPhysicsPos = prevPos;
            _currPhysicsPos = nextPos;
            _hasPhysicsPos = true;
            transform.position = new Vector3(nextPos.x, nextPos.y, 0f);
            _syncedPosition.Value = nextPos;
            UpdateSyncedSpeedRatio();
        }

        private Vector2 ComputeRecallTargetPosition(PlayerAvatar owner, Vector2 facing, float forwardDistance, float radius)
        {
            Vector2 ownerPos = owner.transform.position;
            Vector2 desired = ownerPos + facing * forwardDistance;

            if (TryGetOwnerFenceBounds(radius, out float fMinX, out float fMaxX, out float fMinY, out float fMaxY))
            {
                desired.x = Mathf.Clamp(desired.x, fMinX, fMaxX);
                desired.y = Mathf.Clamp(desired.y, fMinY, fMaxY);
            }

            Vector2 toTarget = desired - ownerPos;
            float dist = toTarget.magnitude;
            if (dist <= 0.0001f)
            {
                return ownerPos;
            }

            Vector2 dir = toTarget / dist;
            if (TryCastWall(ownerPos, radius, dir, dist + WallCastSkin, out RaycastHit2D wallHit))
            {
                return ownerPos + dir * Mathf.Max(0f, wallHit.distance - WallCastSkin);
            }

            return desired;
        }

        private void ApplyRecallPathDamageOnServer(PlayerAvatar owner, Vector2 fromPos, Vector2 toPos, float radius)
        {
            if (owner == null)
            {
                return;
            }

            ContactFilter2D filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = CombatManager.Topdown1FLayerMask,
                useTriggers = true
            };

            long hostileLayers = owner.GetHostileFactionLayers(EDamageFromType.DirectAttack);
            Vector2 delta = toPos - fromPos;
            float dist = delta.magnitude;
            Vector2 sweepDir = dist > 0.0001f ? (delta / dist) : _lastNonZeroDirection;

            if (dist > 0.0001f)
            {
                int castCount = Physics2D.CircleCast(fromPos, radius, sweepDir, filter, RecallSweepHits, dist);
                for (int i = 0; i < castCount; i++)
                {
                    TryDealRecallHit(owner, RecallSweepHits[i].collider, toPos, sweepDir, hostileLayers);
                }
            }

            int overlapCount = Physics2D.OverlapCircle(toPos, radius, filter, EnemyOverlapHits);
            for (int i = 0; i < overlapCount; i++)
            {
                TryDealRecallHit(owner, EnemyOverlapHits[i], toPos, sweepDir, hostileLayers);
            }
        }

        private void TryDealRecallHit(PlayerAvatar owner, Collider2D col, Vector2 orbCenter, Vector2 hitDir, long hostileLayers)
        {
            if (col == null || col.gameObject == gameObject)
            {
                return;
            }

            CachedColliderMeta meta = ResolveColliderMeta(col);
            CombatBehaviour target = meta.CombatBehaviour;
            if (target == null || target == owner)
            {
                return;
            }

            UnitAvatar unit = meta.UnitAvatar;
            if (unit == null || unit.IsDead || unit.canBeTarget == 0)
            {
                return;
            }

            bool isDummy = unit.monsterType == EMonsterType.Dummy;
            bool isHostile = !string.IsNullOrEmpty(unit.faction)
                && CombatManager.ContainsAttackableFaction(hostileLayers, unit.faction);
            if (!isDummy && !isHostile)
            {
                return;
            }

            int targetId = target.GetInstanceID();
            if (!_recallHitTargetIds.Add(targetId))
            {
                return;
            }

            Vector2 hitPoint = col.ClosestPoint(orbCenter);
            float damageValue = CalculateOrbDamageAndElement(owner, _recallPreSpeed, out EDamageElementalType highestElement);
            DamageInstance dmg = DamageInstance.GetDamage(
                owner,
                ModConstants.OrbDamageId,
                hitPoint,
                hostileLayers,
                damageValue,
                EDamageType.Slice,
                EDamageFromType.DirectAttack,
                hitDir,
                ModConstants.OrbDamageStaggeringLevel,
                ModConstants.OrbDamageExternalForcePower);
            dmg.elementalType = highestElement;
            dmg.damageObject = gameObject;

            if (target.ApplyDamage(dmg) == EApplyDamageResult.Success)
            {
                TryApplyHighestElementalDebuff(owner, unit, highestElement);
                NotifyOrbWeaponHitEvents(owner, target, dmg, true);
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            EnsureVisualsCreated();
            if (!isServer)
            {
                Vector2 target = _syncedPosition.Value;
                if (target != Vector2.zero)
                {
                    transform.position = new Vector3(target.x, target.y, transform.position.z);
                }
            }
        }

        private void Awake()
        {
            if (CombatManager.Topdown1FLayer >= 0)
            {
                gameObject.layer = CombatManager.Topdown1FLayer;
            }

            CircleCollider2D col = GetComponent<CircleCollider2D>();
            if (col == null)
            {
                col = gameObject.AddComponent<CircleCollider2D>();
            }
            col.isTrigger = true;
            col.radius = ModConstants.OrbWorldRadius;
            _orbCollider = col;

            EnsureVisualsCreated();
        }

        private void FixedUpdate()
        {
            if (!isServer)
            {
                return;
            }

            PlayerAvatar serverOwner = _serverOwner != null ? _serverOwner : FindOwnerPlayer();
            if (serverOwner == null)
            {
                _orphanElapsed += Time.fixedDeltaTime;
                if (_orphanElapsed >= ModConstants.OrbOrphanDespawnSeconds)
                {
                    Debug.LogWarning($"{ModConstants.LogPrefix} 清理断线孤儿球 (netId={netId}, ownerNetId={OwnerNetId})。");
                    NetworkServer.Destroy(gameObject);
                }
                return;
            }
            _serverOwner = serverOwner;
            _orphanElapsed = 0f;

            UpdateOrbScaleFromOwner(_serverOwner);
            RefreshMaxSpeedFromOwner();
            float dt = Time.fixedDeltaTime;

            if (_isRecalling)
            {
                StepRecallFlightOnServer(dt);
                return;
            }

            if (_specialLaunchHoldRemaining > 0f)
            {
                StepSpecialLaunchHoldOnServer(dt);
                return;
            }

            if (_isInHitstop)
            {
                _hitstopRemaining -= dt;
                if (_hitstopRemaining > 0f)
                {
                    Vector2 holdPos = transform.position;
                    _prevPhysicsPos = holdPos;
                    _currPhysicsPos = holdPos;
                    _hasPhysicsPos = true;
                    _syncedPosition.Value = holdPos;
                    ProcessEnemyDamageOnServer();
                    return;
                }

                float minSpeed = _baseMoveSpeed * ModConstants.OrbMinSpeedMultiplier;
                float maxSpeed = _maxSpeed;
                float preSpeed = _preHitstopVelocity.magnitude;
                float newSpeed = Mathf.Clamp(preSpeed + _pendingHitstopSpeedBonus, minSpeed, maxSpeed);

                Vector2 d = preSpeed > 0.0001f ? (_preHitstopVelocity / preSpeed) : _lastNonZeroDirection;
                if (d.sqrMagnitude < 0.0001f)
                {
                    d = Vector2.right;
                }
                else
                {
                    d.Normalize();
                }

                Vector2 n = _pendingHitstopNormal.sqrMagnitude > 0.0001f
                    ? _pendingHitstopNormal.normalized
                    : Vector2.right;

                Vector2 newDir = Vector2.Dot(d, n) < 0f ? Vector2.Reflect(d, n) : d;
                if (newDir.sqrMagnitude < 0.0001f)
                {
                    newDir = n;
                }
                else
                {
                    newDir.Normalize();
                }

                // 每次击中球叠加 ±1°~2° 随机偏转，让重叠的球每次击出时自然散开
                float jitterMag = UnityEngine.Random.Range(ModConstants.OrbHitRandomAngleMinDeg, ModConstants.OrbHitRandomAngleMaxDeg);
                float jitterDeg = UnityEngine.Random.value < 0.5f ? -jitterMag : jitterMag;
                float jitterRad = jitterDeg * Mathf.Deg2Rad;
                float cosJ = Mathf.Cos(jitterRad);
                float sinJ = Mathf.Sin(jitterRad);
                newDir = new Vector2(newDir.x * cosJ - newDir.y * sinJ, newDir.x * sinJ + newDir.y * cosJ).normalized;

                _isInHitstop = false;
                _hitstopRemaining = 0f;
                _pendingHitstopSpeedBonus = 0f;
                _pendingHitstopNormal = Vector2.zero;
                _lastNonZeroDirection = newDir;
                _serverVelocity = newDir * newSpeed;

                if (ModConstants.EnableVerboseCombatLogs)
                {
                    float speedMult = _baseMoveSpeed > 0.001f ? _serverVelocity.magnitude / _baseMoveSpeed : 0f;
                    float ratio = _maxSpeed > 0.001f ? Mathf.Clamp01(_serverVelocity.magnitude / _maxSpeed) : 0f;
                    int tier = EvaluateBeamTierWithHysteresis(ratio, _currentBeamTier);
                    Debug.Log(
                        $"{ModConstants.LogPrefix} 挥击命中发射 (netId={netId}, owner={OwnerNetId}): 速度={_serverVelocity.magnitude:F2} ({speedMult * 100f:F0}%基础移速), 上限占比={ratio * 100f:F1}%, 光束档位={tier}");
                }
            }
            else
            {
                ApplyDecayAndClamp(dt);
                ApplyGravitySteeringOnServer(dt);
            }

            Vector2 prevPos = transform.position;
            Vector2 currentPos = prevPos;
            float effectiveRadius = GetEffectiveWorldRadius();
            bool hasViewBounds = TryGetOwnerViewBounds(effectiveRadius, out float minX, out float maxX, out float minY, out float maxY);
            bool wasInside = hasViewBounds && IsInsideRect(prevPos, minX, maxX, minY, maxY);
            if (wasInside)
            {
                _offscreenWallHitCount = 0;
            }

            if (_isPhasingToOwner)
            {
                PlayerAvatar ownerForPhase = _serverOwner != null ? _serverOwner : FindOwnerPlayer();
                if (ownerForPhase == null)
                {
                    _isPhasingToOwner = false;
                }
                else
                {
                    Vector2 ownerPos = ownerForPhase.transform.position;
                    Vector2 toOwner = ownerPos - currentPos;
                    float distToOwner = toOwner.magnitude;
                    float speed = _serverVelocity.magnitude;
                    if (distToOwner > 0.05f && speed > 0.0001f)
                    {
                        Vector2 dirToOwner = toOwner / distToOwner;
                        _serverVelocity = dirToOwner * speed;
                        _lastNonZeroDirection = dirToOwner;
                        currentPos += dirToOwner * Mathf.Min(speed * dt, distToOwner);
                    }

                    bool nowInside = !hasViewBounds || IsInsideRect(currentPos, minX, maxX, minY, maxY);
                    bool movedFarEnough = (currentPos - _phaseOriginPos).sqrMagnitude >= ModConstants.OrbPhaseExitMovedDist * ModConstants.OrbPhaseExitMovedDist;
                    bool nearOwner = (ownerPos - currentPos).sqrMagnitude <= ModConstants.OrbPhaseExitNearOwnerDist * ModConstants.OrbPhaseExitNearOwnerDist;
                    bool atOwner = (ownerPos - currentPos).sqrMagnitude <= ModConstants.OrbPhaseExitAtOwnerDist * ModConstants.OrbPhaseExitAtOwnerDist;

                    if (atOwner || (nowInside && (movedFarEnough || nearOwner) && !IsOverlappingWall(currentPos, effectiveRadius * 0.85f)))
                    {
                        _isPhasingToOwner = false;
                        _stuckAnchorPos = currentPos;
                        _stuckCheckTimer = 0f;
                        _offscreenWallHitCount = 0;
                    }
                }
            }
            else
            {
                Vector2 step = _serverVelocity * dt;
                float dist = step.magnitude;

                if (dist > 0.0001f)
                {
                    Vector2 dir = step / dist;

                    if (TryCastWall(currentPos, effectiveRadius, dir, dist + WallCastSkin, out RaycastHit2D hit))
                    {
                        float moveDist = Mathf.Max(0f, hit.distance - WallCastSkin);
                        currentPos += dir * moveDist;
                        if (hit.normal.sqrMagnitude > 0.0001f && Vector2.Dot(_serverVelocity, hit.normal) < 0f)
                        {
                            _serverVelocity = Vector2.Reflect(_serverVelocity, hit.normal);
                            if (_serverVelocity.sqrMagnitude > 0.0001f)
                            {
                                _lastNonZeroDirection = _serverVelocity.normalized;
                            }
                        }

                        // 球在视野外回归途中撞到障碍物，立刻切换朝玩家穿障回归（严格向房间内飞，绝不冲出墙外）
                        if (!wasInside)
                        {
                            _offscreenWallHitCount++;
                            if (_offscreenWallHitCount >= 1)
                            {
                                _isPhasingToOwner = true;
                                _phaseOriginPos = currentPos;
                                _stuckCheckTimer = 0f;
                            }
                        }
                    }
                    else
                    {
                        currentPos += step;
                    }
                }

                // 狭缝/角落卡死检测：正常飞行下持续净位移不足阈值时朝玩家方向穿障脱困
                if ((currentPos - _stuckAnchorPos).sqrMagnitude >= ModConstants.OrbStuckMoveThreshold * ModConstants.OrbStuckMoveThreshold)
                {
                    _stuckAnchorPos = currentPos;
                    _stuckCheckTimer = 0f;
                }
                else
                {
                    _stuckCheckTimer += dt;
                    if (_stuckCheckTimer >= ModConstants.OrbStuckDurationThreshold)
                    {
                        _isPhasingToOwner = true;
                        _phaseOriginPos = currentPos;
                        _stuckCheckTimer = 0f;
                    }
                }
            }

            ApplyGuardShieldBounce(ref currentPos, effectiveRadius);

            Vector2 preClampPos = currentPos;
            if (hasViewBounds && !_isPhasingToOwner)
            {
                ApplyViewBoundsBounce(wasInside, ref currentPos, minX, maxX, minY, maxY);
            }

            if (TryGetOwnerFenceBounds(effectiveRadius, out float fMinX, out float fMaxX, out float fMinY, out float fMaxY))
            {
                ApplyFenceBounce(prevPos, ref currentPos, fMinX, fMaxX, fMinY, fMaxY);
            }

            // 视野/围栏钳制不得把球挤进墙体
            if (!_isPhasingToOwner && (currentPos - preClampPos).sqrMagnitude > 0.000001f)
            {
                currentPos = SafeMoveAgainstWalls(preClampPos, currentPos, effectiveRadius);
            }

            _prevPhysicsPos = prevPos;
            _currPhysicsPos = currentPos;
            _hasPhysicsPos = true;
            transform.position = new Vector3(currentPos.x, currentPos.y, 0f);
            _syncedPosition.Value = currentPos;
            UpdateSyncedSpeedRatio();
            ProcessEnemyDamageOnServer();
        }

        private void ApplyGravitySteeringOnServer(float dt)
        {
            _wasGravityActiveThisStep = false;

            PlayerAvatar owner = _serverOwner != null ? _serverOwner : FindOwnerPlayer();
            if (owner == null)
            {
                return;
            }

            float gravityAccel = OrbCombatManager.GetGravityAcceleration(owner);
            if (gravityAccel <= 0.001f || Time.time < _gravityCooldownUntil)
            {
                return;
            }

            float speed = _serverVelocity.magnitude;
            if (speed <= 0.0001f)
            {
                return;
            }

            Vector2 center = transform.position;
            if (!TryFindNearestEnemyPosition(owner, center, ModConstants.OrbGravitySearchRadius, out Vector2 targetPos))
            {
                return;
            }

            Vector2 toTarget = targetPos - center;
            if (toTarget.sqrMagnitude <= 0.0025f)
            {
                return;
            }

            Vector2 gravityDir = toTarget.normalized;
            // 无损速度转向：叠加引力加速度向量后还原原速率
            Vector2 steered = _serverVelocity + gravityDir * (gravityAccel * dt);
            if (steered.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            Vector2 newDir = steered.normalized;
            _serverVelocity = newDir * speed;
            _lastNonZeroDirection = newDir;
            _wasGravityActiveThisStep = true;
        }

        private bool TryFindNearestEnemyPosition(PlayerAvatar owner, Vector2 center, float searchRadius, out Vector2 nearestPos)
        {
            nearestPos = Vector2.zero;
            ContactFilter2D filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = CombatManager.Topdown1FLayerMask,
                useTriggers = true
            };

            int count = Physics2D.OverlapCircle(center, searchRadius, filter, GravitySearchHits);
            long hostileLayers = owner.GetHostileFactionLayers(EDamageFromType.DirectAttack);
            float bestSqrDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                Collider2D col = GravitySearchHits[i];
                if (col == null || col.gameObject == gameObject)
                {
                    continue;
                }

                CachedColliderMeta meta = ResolveColliderMeta(col);
                CombatBehaviour cb = meta.CombatBehaviour;
                if (cb == null || cb == owner)
                {
                    continue;
                }

                UnitAvatar unit = meta.UnitAvatar;
                if (unit == null || unit.IsDead || unit.canBeTarget == 0)
                {
                    continue;
                }

                bool isDummy = unit.monsterType == EMonsterType.Dummy;
                bool isHostile = !string.IsNullOrEmpty(unit.faction)
                    && CombatManager.ContainsAttackableFaction(hostileLayers, unit.faction);
                if (!isDummy && !isHostile)
                {
                    continue;
                }

                Vector2 pos = col.bounds.center;
                float sqrDist = (pos - center).sqrMagnitude;
                if (sqrDist < bestSqrDist)
                {
                    bestSqrDist = sqrDist;
                    nearestPos = pos;
                    found = true;
                }
            }

            return found;
        }

        private void ProcessEnemyDamageOnServer()
        {
            PlayerAvatar owner = _serverOwner != null ? _serverOwner : FindOwnerPlayer();
            if (owner == null)
            {
                return;
            }

            _currentFrameTargetIds.Clear();

            Vector2 center = transform.position;
            float radius = GetEffectiveWorldRadius();
            ContactFilter2D filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = CombatManager.Topdown1FLayerMask,
                useTriggers = true
            };

            int hitCount = Physics2D.OverlapCircle(center, radius, filter, EnemyOverlapHits);
            long hostileLayers = owner.GetHostileFactionLayers(EDamageFromType.DirectAttack);
            float now = Time.time;

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = EnemyOverlapHits[i];
                if (col == null || col.gameObject == gameObject)
                {
                    continue;
                }

                CachedColliderMeta meta = ResolveColliderMeta(col);
                CombatBehaviour target = meta.CombatBehaviour;
                if (target == null || target == owner)
                {
                    continue;
                }

                UnitAvatar unit = meta.UnitAvatar;
                if (unit == null || unit.IsDead || unit.canBeTarget == 0)
                {
                    continue;
                }

                bool isDummy = unit.monsterType == EMonsterType.Dummy;
                bool isHostile = !string.IsNullOrEmpty(unit.faction)
                    && CombatManager.ContainsAttackableFaction(hostileLayers, unit.faction);
                if (!isDummy && !isHostile)
                {
                    continue;
                }

                int targetId = target.GetInstanceID();
                if (!_currentFrameTargetIds.Add(targetId))
                {
                    continue;
                }

                // 若球正处于重力吸引状态且撞到怪物，进入 2.0s 吸引冷却防止黏怪
                if (_wasGravityActiveThisStep)
                {
                    _gravityCooldownUntil = now + ModConstants.OrbGravityHitCooldownSeconds;
                    _wasGravityActiveThisStep = false;
                }

                if (!_damageCooldownUntil.TryGetValue(targetId, out float readyTime) || now >= readyTime)
                {
                    Vector2 hitPoint = col.ClosestPoint(center);
                    Vector2 hitDir = _serverVelocity.sqrMagnitude > 0.0001f
                        ? _serverVelocity.normalized
                        : ((Vector2)target.transform.position - center);
                    if (hitDir.sqrMagnitude < 0.0001f)
                    {
                        hitDir = _lastNonZeroDirection.sqrMagnitude > 0.0001f
                            ? _lastNonZeroDirection
                            : Vector2.right;
                    }

                    float currentSpeed = _isInHitstop ? _preHitstopVelocity.magnitude : _serverVelocity.magnitude;
                    float damageValue = CalculateOrbDamageAndElement(owner, currentSpeed, out EDamageElementalType highestElement);
                    DamageInstance dmg = DamageInstance.GetDamage(
                        owner,
                        ModConstants.OrbDamageId,
                        hitPoint,
                        hostileLayers,
                        damageValue,
                        EDamageType.Slice,
                        EDamageFromType.DirectAttack,
                        hitDir,
                        ModConstants.OrbDamageStaggeringLevel,
                        ModConstants.OrbDamageExternalForcePower);
                    dmg.elementalType = highestElement;
                    dmg.damageObject = gameObject;

                    EApplyDamageResult result = target.ApplyDamage(dmg);
                    if (result == EApplyDamageResult.Success)
                    {
                        TryApplyHighestElementalDebuff(owner, unit, highestElement);
                        NotifyOrbWeaponHitEvents(owner, target, dmg, false);
                    }
                    _damageCooldownUntil[targetId] = now + ModConstants.OrbEnemyDamageCooldownSeconds;
                }
            }

            foreach (int prevId in _overlappingTargetIds)
            {
                if (!_currentFrameTargetIds.Contains(prevId))
                {
                    _damageCooldownUntil.Remove(prevId);
                }
            }

            _overlappingTargetIds.Clear();
            foreach (int curId in _currentFrameTargetIds)
            {
                _overlappingTargetIds.Add(curId);
            }
        }

        private void RefreshMaxSpeedFromOwner()
        {
            if (_baseMoveSpeed <= 0.001f)
            {
                return;
            }

            float maxSpeedBonus = OrbCombatManager.GetOrbMaxSpeedBonus(_serverOwner);
            _maxSpeed = _baseMoveSpeed * ModConstants.OrbMaxSpeedMultiplier * (1f + maxSpeedBonus);
        }

        private float CalculateOrbDamageAndElement(PlayerAvatar owner, float currentSpeed, out EDamageElementalType elementalType)
        {
            elementalType = EDamageElementalType.Physical;
            float baseDamage = 0f;

            if (owner != null)
            {
                int fire = owner.GetCustomStatUnsafe("FIREDAMAGE");
                int ice = owner.GetCustomStatUnsafe("ICEDAMAGE");
                int lightning = owner.GetCustomStatUnsafe("LIGHTNINGDAMAGE");
                int physical = owner.GetCustomStatUnsafe("PHYSICALDAMAGE");
                int highest = Mathf.Max(Mathf.Max(fire, ice), Mathf.Max(lightning, physical));

                if (highest > 0)
                {
                    baseDamage = highest;
                    if (physical >= highest)
                    {
                        elementalType = EDamageElementalType.Physical;
                    }
                    else if (fire >= highest)
                    {
                        elementalType = EDamageElementalType.Fire;
                    }
                    else if (ice >= highest)
                    {
                        elementalType = EDamageElementalType.Ice;
                    }
                    else
                    {
                        elementalType = EDamageElementalType.Lightning;
                    }
                }
                else
                {
                    int standardDamage = owner.RequestStandardDamage();
                    if (standardDamage > 0)
                    {
                        baseDamage = standardDamage;
                    }
                }
            }

            if (baseDamage <= 0f)
            {
                baseDamage = ModConstants.OrbFallbackDamage;
            }

            // 视为武器伤害：吃武器伤害与最终武器伤害加成，不吃冲刺攻击和特殊攻击伤害加成
            if (owner != null)
            {
                baseDamage += baseDamage * owner.GetCustomStat(ECustomStat.WeaponDamageBonus) / 100f;
                baseDamage += baseDamage * owner.GetCustomStat(ECustomStat.FinalWeaponDamage) / 100f;

                // 九世跃迁装置：按当前九世球速度（相对基础移速的百分比）增加额外伤害
                float speedDmgRatio = OrbCombatManager.GetOrbSpeedDamageRatio(owner);
                if (speedDmgRatio > 0f && _baseMoveSpeed > 0.001f && currentSpeed > 0f)
                {
                    float speedMult = currentSpeed / _baseMoveSpeed;
                    baseDamage *= 1f + speedMult * speedDmgRatio;
                }
            }

            return Mathf.Max(1f, baseDamage * ModConstants.OrbDamageMultiplier);
        }

        private void NotifyOrbWeaponHitEvents(PlayerAvatar owner, CombatBehaviour target, DamageInstance dmg, bool isSpecialRecall)
        {
            if (owner == null)
            {
                return;
            }

            WeaponControllerSimple wcs = GetOwnerWeaponController(owner);
            if (wcs == null)
            {
                return;
            }

            // 设计意图：球体命中敌人时同步触发挥砍事件，使驱邪剑鞘刀气等按挥砍触发的神器也能由九世球触发（其自身带充能冷却）
            if (wcs.OnBaisAttackSwing != null)
            {
                System.Delegate[] list = wcs.OnBaisAttackSwing.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    try
                    {
                        ((System.Action<int>)list[i]).Invoke(0);
                    }
                    catch (System.Exception ex)
                    {
                        LogHitEventExceptionOnce("OnBaisAttackSwing", list[i], owner, target, ex);
                    }
                }
            }

            // 安全派发普攻/特攻命中事件（逐委托保护，避免依赖非空投射物的个别神器抛异常）
            System.Action<CombatBehaviour, DamageInstance, ProjectileBase> hitEvent = isSpecialRecall
                ? wcs.OnSpecialAttack
                : wcs.OnBasicAttack;
            if (hitEvent != null)
            {
                string eventName = isSpecialRecall ? "OnSpecialAttack" : "OnBasicAttack";
                System.Delegate[] list = hitEvent.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    try
                    {
                        ((System.Action<CombatBehaviour, DamageInstance, ProjectileBase>)list[i]).Invoke(target, dmg, null);
                    }
                    catch (System.Exception ex)
                    {
                        LogHitEventExceptionOnce(eventName, list[i], owner, target, ex);
                    }
                }
            }
        }

        private static void LogHitEventExceptionOnce(
            string eventName,
            System.Delegate del,
            PlayerAvatar owner,
            CombatBehaviour target,
            System.Exception ex)
        {
            string targetType = del != null && del.Target != null ? del.Target.GetType().Name : "static";
            string methodName = del != null && del.Method != null ? del.Method.Name : "unknown";
            string dedupKey = eventName + "|" + targetType + "." + methodName;
            if (LoggedHitEventExceptionTargets.Add(dedupKey))
            {
                Debug.LogWarning(
                    $"{ModConstants.LogPrefix} 球体派发 {eventName} 委托 {targetType}.{methodName} 异常 (ownerNetId={(owner != null ? owner.netId : 0u)}, victim={(target != null ? target.name : "null")}): {ex}");
            }
        }

        private WeaponControllerSimple GetOwnerWeaponController(PlayerAvatar owner)
        {
            if (owner == null)
            {
                return null;
            }

            if (_cachedOwnerWeaponController != null && _cachedOwnerPlayer == owner)
            {
                return _cachedOwnerWeaponController;
            }

            _cachedOwnerPlayer = owner;
            _cachedOwnerNetId = owner.netId;
            _cachedOwnerWeaponController = owner.GetComponent<WeaponControllerSimple>();
            return _cachedOwnerWeaponController;
        }

        private static void TryApplyHighestElementalDebuff(PlayerAvatar owner, UnitAvatar target, EDamageElementalType elementalType)
        {
            if (owner == null || target == null || target.IsDead || CombatManager.Instance == null)
            {
                return;
            }

            CharacterDebuff debuffPrefab = null;
            switch (elementalType)
            {
                case EDamageElementalType.Fire:
                    debuffPrefab = CombatManager.Instance.burnDebuffPrefab;
                    break;
                case EDamageElementalType.Ice:
                    debuffPrefab = CombatManager.Instance.frostbiteDebuffPrefab;
                    break;
                case EDamageElementalType.Lightning:
                    debuffPrefab = CombatManager.Instance.electricDebuffPrefab;
                    break;
            }

            if (debuffPrefab != null && UnityEngine.Random.Range(0f, 100f) <= ModConstants.OrbElementalDebuffChancePercent)
            {
                target.ApplyDebuff(debuffPrefab, owner);
            }
        }

        private void ApplyDecayAndClamp(float dt)
        {
            float minSpeed = _baseMoveSpeed * ModConstants.OrbMinSpeedMultiplier;
            float maxSpeed = _maxSpeed > minSpeed ? _maxSpeed : _baseMoveSpeed * ModConstants.OrbMaxSpeedMultiplier;
            float speed = _serverVelocity.magnitude;
            Vector2 moveDir = speed > 0.0001f ? (_serverVelocity / speed) : _lastNonZeroDirection;
            if (moveDir.sqrMagnitude < 0.0001f)
            {
                moveDir = Vector2.right;
            }

            float decay = _baseMoveSpeed * ModConstants.OrbSpeedDecayPerSecondRatio * dt;
            speed = Mathf.Clamp(speed - decay, minSpeed, maxSpeed);
            _serverVelocity = moveDir * speed;
            _lastNonZeroDirection = moveDir;
        }

        private Vector2 ClampVelocity(Vector2 velocity)
        {
            float minSpeed = _baseMoveSpeed * ModConstants.OrbMinSpeedMultiplier;
            float maxSpeed = _maxSpeed > minSpeed ? _maxSpeed : _baseMoveSpeed * ModConstants.OrbMaxSpeedMultiplier;
            float speed = velocity.magnitude;
            Vector2 dir = speed > 0.0001f ? (velocity / speed) : _lastNonZeroDirection;
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = Vector2.right;
            }

            _lastNonZeroDirection = dir;
            return dir * Mathf.Clamp(speed, minSpeed, maxSpeed);
        }

        // 持续举盾期间的 360° 圆形护盾：球撞入护盾圈且朝玩家飞来时沿外法线镜面反弹（仅服务端）。
        // 位置推回护盾外缘后，后续的视野/围栏检查仍会把球钳回合法区域，避免被推出围栏外。
        private void ApplyGuardShieldBounce(ref Vector2 currentPos, float effectiveRadius)
        {
            PlayerAvatar owner = _serverOwner;
            if (owner == null || !owner.isGuardEnabled || owner.IsDead)
            {
                _isPiercingGuardShield = false;
                return;
            }

            WeaponControllerSimple wcs = GetOwnerWeaponController(owner);
            if (wcs == null || wcs.currentWeapon == null || !ModConstants.IsCharmWeapon(wcs.currentWeapon.entityId))
            {
                _isPiercingGuardShield = false;
                return;
            }

            Vector2 ownerPos = owner.transform.position;
            Vector2 delta = currentPos - ownerPos;
            float minDist = OrbGuardPatch.GetEffectiveGuardRadius() + effectiveRadius;
            if (delta.sqrMagnitude >= minDist * minDist)
            {
                _isPiercingGuardShield = false;
                return;
            }

            if (_isPiercingGuardShield)
            {
                return;
            }

            Vector2 outward;
            if (delta.sqrMagnitude > 0.0001f)
            {
                outward = delta.normalized;
            }
            else
            {
                outward = owner.CurrentLookingPosition - ownerPos;
                if (outward.sqrMagnitude < 0.0001f)
                {
                    outward = Vector2.right;
                }
                outward.Normalize();
            }

            Vector2 desiredPos = ownerPos + outward * minDist;
            Vector2 push = desiredPos - currentPos;
            float pushDist = push.magnitude;
            Vector2 pushDir = pushDist > 0.0001f ? (push / pushDist) : outward;

            RaycastHit2D wallHit = default;
            bool blockedByWall = pushDist > 0.0001f
                && TryCastWall(currentPos, effectiveRadius, pushDir, pushDist + WallCastSkin, out wallHit);

            bool blockedByFence = TryGetOwnerFenceBounds(effectiveRadius, out float fMinX, out float fMaxX, out float fMinY, out float fMaxY)
                && !IsInsideRect(desiredPos, fMinX, fMaxX, fMinY, fMaxY);

            bool pinchedByWallOrFence = blockedByWall || blockedByFence;
            if (pinchedByWallOrFence)
            {
                // 球被举盾夹在墙/围栏边无法顺利推出护盾外缘，直接拉满至 1000% 基础移速
                Vector2 velDir = _serverVelocity.sqrMagnitude > 0.0001f
                    ? _serverVelocity.normalized
                    : (_lastNonZeroDirection.sqrMagnitude > 0.0001f ? _lastNonZeroDirection : outward);
                _serverVelocity = velDir * _maxSpeed;
                _lastNonZeroDirection = velDir;
                UpdateSyncedSpeedRatio();
            }

            bool movingTowardGuard = Vector2.Dot(_serverVelocity, outward) < 0f;
            if (!movingTowardGuard && !pinchedByWallOrFence)
            {
                return;
            }

            // 满速球朝盾飞来或被夹在墙/围栏边时，每 1 秒判定一次 50% 穿盾（无论结果都进冷却）
            if (_serverVelocity.magnitude >= _maxSpeed - ModConstants.OrbMaxSpeedEpsilon
                && Time.time >= _guardPierceRollCooldownUntil)
            {
                _guardPierceRollCooldownUntil = Time.time + ModConstants.OrbMaxSpeedGuardPierceCooldownSeconds;
                if (UnityEngine.Random.value < ModConstants.OrbMaxSpeedGuardPierceChance)
                {
                    _isPiercingGuardShield = true;
                    if (Vector2.Dot(_serverVelocity, outward) >= 0f)
                    {
                        // 速度指向墙外侧时反转为朝场地内穿过护盾，避免穿盾后仍撞墙
                        _serverVelocity = -outward * _maxSpeed;
                    }
                    if (_serverVelocity.sqrMagnitude > 0.0001f)
                    {
                        _lastNonZeroDirection = _serverVelocity.normalized;
                    }
                    UpdateSyncedSpeedRatio();
                    if (ModConstants.EnableVerboseCombatLogs)
                    {
                        Debug.Log($"{ModConstants.LogPrefix} 满速球穿过护盾 (netId={netId}, owner={OwnerNetId}, pinched={pinchedByWallOrFence})。");
                    }
                    return;
                }
            }

            if (movingTowardGuard)
            {
                if (owner.moveSpeed > 0.1f)
                {
                    _baseMoveSpeed = owner.moveSpeed;
                }
                RefreshMaxSpeedFromOwner();

                Vector2 reflected = Vector2.Reflect(_serverVelocity, outward);
                Vector2 bounceDir = reflected.sqrMagnitude > 0.0001f ? reflected.normalized : outward;
                float boostedSpeed = reflected.magnitude + _baseMoveSpeed * ModConstants.OrbHitImpulseSpeedMultiplier;
                _serverVelocity = ClampVelocity(bounceDir * boostedSpeed);
                _lastNonZeroDirection = bounceDir;
                UpdateSyncedSpeedRatio();
            }
            else if (pinchedByWallOrFence && blockedByWall && wallHit.normal.sqrMagnitude > 0.0001f
                && Vector2.Dot(_serverVelocity, wallHit.normal) < 0f)
            {
                Vector2 reflected = Vector2.Reflect(_serverVelocity, wallHit.normal);
                if (reflected.sqrMagnitude > 0.0001f)
                {
                    _serverVelocity = reflected.normalized * _maxSpeed;
                    _lastNonZeroDirection = reflected.normalized;
                }
            }

            // 推回护盾外缘，但不允许把球挤进或挤穿墙体
            if (blockedByWall)
            {
                currentPos += pushDir * Mathf.Min(pushDist, Mathf.Max(0f, wallHit.distance - WallCastSkin));
            }
            else
            {
                currentPos = desiredPos;
            }
        }

        // 从 from 移动到 to，若路径上有墙体则最多移动到墙前
        private static Vector2 SafeMoveAgainstWalls(Vector2 from, Vector2 to, float radius)
        {
            Vector2 push = to - from;
            float pushDist = push.magnitude;
            if (pushDist < 0.0001f)
            {
                return to;
            }

            Vector2 pushDir = push / pushDist;
            if (TryCastWall(from, radius, pushDir, pushDist + WallCastSkin, out RaycastHit2D wallHit))
            {
                return from + pushDir * Mathf.Min(pushDist, Mathf.Max(0f, wallHit.distance - WallCastSkin));
            }

            return to;
        }

        internal float GetEffectiveWorldRadius()
        {
            float scale = Mathf.Abs(transform.lossyScale.x);
            if (scale < 0.01f)
            {
                scale = 1f;
            }
            return ModConstants.OrbWorldRadius * scale;
        }

        private bool TryGetOwnerViewBounds(float insetRadius, out float minX, out float maxX, out float minY, out float maxY)
        {
            PlayerAvatar owner = _serverOwner != null ? _serverOwner : FindOwnerPlayer();
            if (owner == null)
            {
                minX = maxX = minY = maxY = 0f;
                return false;
            }

            Camera cam = GameCamera.Instance != null ? GameCamera.Instance.Camera : null;
            bool isLocalOwner = owner.isLocalPlayer
                || (GameCamera.Instance != null && GameCamera.Instance.Observer == owner);

            float halfHeight = ModConstants.OrbRemoteViewportHalfHeight;
            float aspect = ModConstants.OrbRemoteViewportAspect;
            Vector2 center;

            if (isLocalOwner && cam != null)
            {
                if (cam.orthographic && cam.orthographicSize > 0.01f)
                {
                    halfHeight = cam.orthographicSize;
                    if (cam.aspect > 0.01f)
                    {
                        aspect = cam.aspect;
                    }
                }
                Vector3 camPos = cam.transform.position;
                center = new Vector2(camPos.x, camPos.y);
            }
            else
            {
                // 远端玩家使用标准基准视口，不误用房主本地相机宽高比
                Vector3 ownerPos = owner.transform.position;
                center = new Vector2(ownerPos.x, ownerPos.y);
            }

            float halfWidth = halfHeight * aspect;
            float clampedHalfW = Mathf.Max(0.1f, halfWidth - insetRadius);
            float clampedHalfH = Mathf.Max(0.1f, halfHeight - insetRadius);
            minX = center.x - clampedHalfW;
            maxX = center.x + clampedHalfW;
            minY = center.y - clampedHalfH;
            maxY = center.y + clampedHalfH;
            return true;
        }

        private void ApplyViewBoundsBounce(bool wasInside, ref Vector2 currentPos, float minX, float maxX, float minY, float maxY)
        {
            if (wasInside)
            {
                bool bounced = false;
                if (currentPos.x < minX)
                {
                    currentPos.x = minX;
                    if (_serverVelocity.x < 0f)
                    {
                        _serverVelocity.x = -_serverVelocity.x;
                        bounced = true;
                    }
                }
                else if (currentPos.x > maxX)
                {
                    currentPos.x = maxX;
                    if (_serverVelocity.x > 0f)
                    {
                        _serverVelocity.x = -_serverVelocity.x;
                        bounced = true;
                    }
                }

                if (currentPos.y < minY)
                {
                    currentPos.y = minY;
                    if (_serverVelocity.y < 0f)
                    {
                        _serverVelocity.y = -_serverVelocity.y;
                        bounced = true;
                    }
                }
                else if (currentPos.y > maxY)
                {
                    currentPos.y = maxY;
                    if (_serverVelocity.y > 0f)
                    {
                        _serverVelocity.y = -_serverVelocity.y;
                        bounced = true;
                    }
                }

                if (bounced && _serverVelocity.sqrMagnitude > 0.0001f)
                {
                    _lastNonZeroDirection = _serverVelocity.normalized;
                }

                _hasBouncedOutsideView = false;
                return;
            }

            if (IsInsideRect(currentPos, minX, maxX, minY, maxY))
            {
                _hasBouncedOutsideView = false;
                return;
            }

            float speed = _serverVelocity.magnitude;
            if (speed < 0.0001f)
            {
                speed = _baseMoveSpeed * ModConstants.OrbMinSpeedMultiplier;
            }

            Vector2 viewCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);

            if (!_hasBouncedOutsideView)
            {
                if (currentPos.x < minX && _serverVelocity.x < 0f)
                {
                    _serverVelocity.x = -_serverVelocity.x;
                }
                else if (currentPos.x > maxX && _serverVelocity.x > 0f)
                {
                    _serverVelocity.x = -_serverVelocity.x;
                }

                if (currentPos.y < minY && _serverVelocity.y < 0f)
                {
                    _serverVelocity.y = -_serverVelocity.y;
                }
                else if (currentPos.y > maxY && _serverVelocity.y > 0f)
                {
                    _serverVelocity.y = -_serverVelocity.y;
                }

                Vector2 dir = _serverVelocity.sqrMagnitude > 0.0001f
                    ? _serverVelocity.normalized
                    : _lastNonZeroDirection;

                if (!RayIntersectsAABB(currentPos, dir, minX, maxX, minY, maxY))
                {
                    Vector2 toCenter = viewCenter - currentPos;
                    if (toCenter.sqrMagnitude > 0.0001f)
                    {
                        dir = toCenter.normalized;
                        _serverVelocity = dir * speed;
                    }
                }

                if (dir.sqrMagnitude > 0.0001f)
                {
                    _lastNonZeroDirection = dir;
                }

                _hasBouncedOutsideView = true;
                return;
            }

            Vector2 currentDir = _serverVelocity.sqrMagnitude > 0.0001f
                ? _serverVelocity.normalized
                : _lastNonZeroDirection;

            if (!RayIntersectsAABB(currentPos, currentDir, minX, maxX, minY, maxY))
            {
                Vector2 toCenter = viewCenter - currentPos;
                if (toCenter.sqrMagnitude > 0.0001f)
                {
                    Vector2 nextDir = toCenter.normalized;
                    _serverVelocity = nextDir * speed;
                    _lastNonZeroDirection = nextDir;
                }
            }
        }

        // 战斗区域围栏（反编译核实：EnemySpawner.playerPreventArea 通过 TopdownRigidbody.PreventPosition(1, lb, rt)
        // 对角色坐标做矩形钳制，并非物理碰撞体，因此射线/碰撞检测无法命中，必须直接读取矩形）。
        private bool TryGetOwnerFenceBounds(float insetRadius, out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = maxX = minY = maxY = 0f;
            PlayerAvatar owner = _serverOwner != null ? _serverOwner : FindOwnerPlayer();
            if (owner == null)
            {
                return false;
            }

            TopdownRigidbody rb = owner.TopdownRigidbody;
            if (rb == null)
            {
                return false;
            }

            Vector2 lb;
            Vector2 rt;
            if (rb.calculatedPreventActivation)
            {
                lb = rb.calculatedPreventBottomLeft;
                rt = rb.calculatedPreventTopRight;
            }
            else if (rb.preventPositionServer != null && rb.preventPositionServer.isPreventPositionOnServerside)
            {
                lb = rb.preventPositionServer.preventAreaBottomLeftOnServerside;
                rt = rb.preventPositionServer.preventAreaTopRightOnServerside;
            }
            else
            {
                return false;
            }

            if (rt.x - lb.x <= insetRadius * 2f + 0.1f || rt.y - lb.y <= insetRadius * 2f + 0.1f)
            {
                return false;
            }

            minX = lb.x + insetRadius;
            maxX = rt.x - insetRadius;
            minY = lb.y + insetRadius;
            maxY = rt.y - insetRadius;
            return true;
        }

        private void ApplyFenceBounce(Vector2 prevPos, ref Vector2 currentPos, float minX, float maxX, float minY, float maxY)
        {
            bool wasInside = IsInsideRect(prevPos, minX, maxX, minY, maxY);
            bool bounced = false;

            if (currentPos.x < minX && _serverVelocity.x < 0f)
            {
                if (wasInside) currentPos.x = minX;
                _serverVelocity.x = -_serverVelocity.x;
                bounced = true;
            }
            else if (currentPos.x > maxX && _serverVelocity.x > 0f)
            {
                if (wasInside) currentPos.x = maxX;
                _serverVelocity.x = -_serverVelocity.x;
                bounced = true;
            }

            if (currentPos.y < minY && _serverVelocity.y < 0f)
            {
                if (wasInside) currentPos.y = minY;
                _serverVelocity.y = -_serverVelocity.y;
                bounced = true;
            }
            else if (currentPos.y > maxY && _serverVelocity.y > 0f)
            {
                if (wasInside) currentPos.y = maxY;
                _serverVelocity.y = -_serverVelocity.y;
                bounced = true;
            }

            if (bounced && _serverVelocity.sqrMagnitude > 0.0001f)
            {
                _lastNonZeroDirection = _serverVelocity.normalized;
            }
        }

        private static bool IsInsideRect(Vector2 pos, float minX, float maxX, float minY, float maxY)
        {
            return pos.x >= minX && pos.x <= maxX && pos.y >= minY && pos.y <= maxY;
        }

        private static bool RayIntersectsAABB(Vector2 origin, Vector2 dir, float minX, float maxX, float minY, float maxY)
        {
            if (dir.sqrMagnitude < 0.000001f)
            {
                return IsInsideRect(origin, minX, maxX, minY, maxY);
            }

            float tMin = 0f;
            float tMax = float.PositiveInfinity;

            if (Mathf.Abs(dir.x) < 1e-6f)
            {
                if (origin.x < minX || origin.x > maxX)
                {
                    return false;
                }
            }
            else
            {
                float invX = 1f / dir.x;
                float tx1 = (minX - origin.x) * invX;
                float tx2 = (maxX - origin.x) * invX;
                if (tx1 > tx2)
                {
                    float tmp = tx1;
                    tx1 = tx2;
                    tx2 = tmp;
                }

                tMin = Mathf.Max(tMin, tx1);
                tMax = Mathf.Min(tMax, tx2);
                if (tMax < tMin)
                {
                    return false;
                }
            }

            if (Mathf.Abs(dir.y) < 1e-6f)
            {
                if (origin.y < minY || origin.y > maxY)
                {
                    return false;
                }
            }
            else
            {
                float invY = 1f / dir.y;
                float ty1 = (minY - origin.y) * invY;
                float ty2 = (maxY - origin.y) * invY;
                if (ty1 > ty2)
                {
                    float tmp = ty1;
                    ty1 = ty2;
                    ty2 = tmp;
                }

                tMin = Mathf.Max(tMin, ty1);
                tMax = Mathf.Min(tMax, ty2);
                if (tMax < tMin)
                {
                    return false;
                }
            }

            return tMax >= 0f && tMax >= tMin;
        }

        internal static bool TryCastWall(Vector2 origin, float radius, Vector2 dir, float distance, out RaycastHit2D nearestHit)
        {
            ContactFilter2D filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = CombatManager.TileLayerMask,
                useTriggers = false
            };
            int count = Physics2D.CircleCast(origin, radius, dir, filter, WallCastHits, distance);

            float bestDist = float.MaxValue;
            int bestIndex = -1;
            for (int i = 0; i < count; i++)
            {
                Collider2D col = WallCastHits[i].collider;
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                // 排除一切战斗单位/靶子/可破坏战斗实体，以及武器架/箱子/NPC 等交互物件，避免球被物件挡路或夹死
                if (ResolveColliderMeta(col).IsNonWallEntity)
                {
                    continue;
                }

                if (WallCastHits[i].distance < bestDist)
                {
                    bestDist = WallCastHits[i].distance;
                    bestIndex = i;
                }
            }

            if (bestIndex >= 0)
            {
                nearestHit = WallCastHits[bestIndex];
                return true;
            }

            nearestHit = default;
            return false;
        }

        private static bool IsOverlappingWall(Vector2 center, float radius)
        {
            ContactFilter2D filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = CombatManager.TileLayerMask,
                useTriggers = false
            };

            int count = Physics2D.OverlapCircle(center, radius, filter, WallOverlapHits);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = WallOverlapHits[i];
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                if (ResolveColliderMeta(col).IsNonWallEntity)
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private void Update()
        {
            if (!_visualsInitialized)
            {
                EnsureVisualsCreated();
            }

            uint ownerNetId = _syncedOwnerNetId.Value;
            if (!_sortingSynced || (ownerNetId != 0u && _syncedSortingOwnerNetId != ownerNetId))
            {
                TrySyncSortingFromOwner();
            }
            else
            {
                UpdateOrbScaleFromOwner(FindOwnerPlayer());
            }

            if (isServer)
            {
                if (_visualRoot != null && _hasPhysicsPos)
                {
                    float alpha = Time.fixedDeltaTime > 0.0001f
                        ? Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime)
                        : 1f;
                    Vector2 interpPos = Vector2.Lerp(_prevPhysicsPos, _currPhysicsPos, alpha);
                    _visualRoot.position = new Vector3(interpPos.x, interpPos.y, transform.position.z);
                }
            }
            else
            {
                Vector2 target = _syncedPosition.Value;
                Vector3 current = transform.position;
                Vector2 next = Vector2.Lerp(current, target, 1f - Mathf.Exp(-ModConstants.OrbClientPositionLerpRate * Time.deltaTime));
                transform.position = new Vector3(next.x, next.y, current.z);
                if (_visualRoot != null)
                {
                    _visualRoot.localPosition = Vector3.zero;
                }
            }

            UpdateBeamsVisual(Time.deltaTime);
            UpdateTrailVisual();
        }

        private void UpdateSyncedSpeedRatio()
        {
            float ratio = _maxSpeed > 0.001f ? _serverVelocity.magnitude / _maxSpeed : 0f;
            _syncedSpeedRatio.Value = Mathf.Clamp01(ratio);
        }

        private void EnsureVisualsCreated()
        {
            if (_visualsInitialized)
            {
                return;
            }

            _visualsInitialized = true;
            Material mat = OrbVisualBuilder.GetSpriteMaterial();

            GameObject visualRootObj = new GameObject("VisualRoot");
            visualRootObj.transform.SetParent(transform, false);
            _visualRoot = visualRootObj.transform;

            _trailRenderer = visualRootObj.AddComponent<TrailRenderer>();
            _trailRenderer.time = 0f;
            _trailRenderer.emitting = false;
            _trailRenderer.minVertexDistance = ModConstants.OrbTrailMinVertexDistance;
            _trailRenderer.numCornerVertices = 2;
            _trailRenderer.numCapVertices = 2;
            _trailRenderer.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            _trailRenderer.widthMultiplier = ModConstants.OrbWorldRadius * ModConstants.OrbTrailWidthRatio;
            Gradient trailGradient = new Gradient();
            trailGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(ModConstants.OrbTrailHeadColor, 0f),
                    new GradientColorKey(ModConstants.OrbTrailTailColor, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(ModConstants.OrbTrailHeadColor.a, 0f),
                    new GradientAlphaKey(ModConstants.OrbTrailTailColor.a, 1f)
                });
            _trailRenderer.colorGradient = trailGradient;
            if (mat != null)
            {
                _trailRenderer.sharedMaterial = mat;
            }
            _trailRenderer.sortingOrder = 9;

            GameObject bodyObj = new GameObject("OrbBody");
            bodyObj.transform.SetParent(_visualRoot, false);
            _bodyRenderer = bodyObj.AddComponent<SpriteRenderer>();
            _bodyRenderer.sprite = OrbVisualBuilder.GetOrCreateOrbSprite();
            if (mat != null)
            {
                _bodyRenderer.sharedMaterial = mat;
            }
            _bodyRenderer.sortingOrder = 10;

            GameObject pivotObj = new GameObject("BeamPivot");
            pivotObj.transform.SetParent(_visualRoot, false);
            _beamPivot = pivotObj.transform;

            _beamRenderers = new SpriteRenderer[ModConstants.OrbMaxBeamCount];
            _beamAlphas = new float[ModConstants.OrbMaxBeamCount];

            Sprite beamSprite = OrbVisualBuilder.GetOrCreateBeamSprite();
            float desiredWidth = ModConstants.OrbWorldRadius * ModConstants.OrbBeamWidthRatio;
            float spriteNaturalHeight = beamSprite != null ? beamSprite.bounds.size.y : 0.1f;
            float yScale = spriteNaturalHeight > 0.001f ? desiredWidth / spriteNaturalHeight : 1f;

            for (int i = 0; i < ModConstants.OrbMaxBeamCount; i++)
            {
                GameObject beamObj = new GameObject($"CenterBeam_{i}");
                beamObj.transform.SetParent(_beamPivot, false);
                beamObj.transform.localRotation = Quaternion.Euler(0f, 0f, i * (360f / ModConstants.OrbMaxBeamCount));
                beamObj.transform.localScale = new Vector3(1f, yScale, 1f);

                SpriteRenderer sr = beamObj.AddComponent<SpriteRenderer>();
                sr.sprite = beamSprite;
                if (mat != null)
                {
                    sr.sharedMaterial = mat;
                }
                sr.sortingOrder = 11;
                Color c = ModConstants.OrbBeamColor;
                c.a = 0f;
                sr.color = c;
                _beamRenderers[i] = sr;
            }
        }

        private void UpdateOrbScaleFromOwner(PlayerAvatar owner)
        {
            float rangeMultiplier = 1f;
            if (owner != null)
            {
                rangeMultiplier = 1f + (float)owner.GetCustomStat(ECustomStat.WeaponRange) / 100f;
                rangeMultiplier = Mathf.Clamp(rangeMultiplier, ModConstants.OrbRangeScaleMin, ModConstants.OrbRangeScaleMax);
            }

            float targetDiameter = ModConstants.OrbTargetWorldDiameter * rangeMultiplier;
            float baseDiameter = ModConstants.OrbWorldRadius * 2.0f;
            float scaleFactor = baseDiameter > 0.001f ? targetDiameter / baseDiameter : 1f;

            if (Mathf.Abs(transform.localScale.x - scaleFactor) > 0.001f)
            {
                transform.localScale = new Vector3(scaleFactor, scaleFactor, 1f);
                if (_trailRenderer != null)
                {
                    _trailRenderer.widthMultiplier = GetEffectiveWorldRadius() * ModConstants.OrbTrailWidthRatio;
                }
            }
        }

        private void TrySyncSortingFromOwner()
        {
            PlayerAvatar owner = FindOwnerPlayer();
            if (owner == null)
            {
                return;
            }

            SpriteRenderer ownerSr = FindPrimaryBodyRenderer(owner);
            if (ownerSr == null)
            {
                return;
            }

            // 根节点保持 Topdown1FLayer 以便原版近战 MeleeCollision / Bullet 的碰撞扫描能命中球体
            if (CombatManager.Topdown1FLayer >= 0)
            {
                gameObject.layer = CombatManager.Topdown1FLayer;
            }

            if (_visualRoot != null)
            {
                SetLayerRecursively(_visualRoot.gameObject, ownerSr.gameObject.layer);
            }

            UpdateOrbScaleFromOwner(owner);

            // 球身、光束与拖尾统一使用干净的 Sprites/Default 材质，绝不拷贝玩家身上可能带 Stencil/Mask 的材质导致球身隐形
            Material mat = OrbVisualBuilder.GetSpriteMaterial();
            if (mat == null && ownerSr.sharedMaterial != null)
            {
                mat = ownerSr.sharedMaterial;
            }

            if (_trailRenderer != null)
            {
                if (mat != null)
                {
                    _trailRenderer.sharedMaterial = mat;
                }
                _trailRenderer.sortingLayerID = ownerSr.sortingLayerID;
                _trailRenderer.sortingOrder = ownerSr.sortingOrder + 9;
                _trailRenderer.widthMultiplier = GetEffectiveWorldRadius() * ModConstants.OrbTrailWidthRatio;
            }

            if (_bodyRenderer != null)
            {
                if (mat != null)
                {
                    _bodyRenderer.sharedMaterial = mat;
                }
                _bodyRenderer.sortingLayerID = ownerSr.sortingLayerID;
                _bodyRenderer.sortingOrder = ownerSr.sortingOrder + 10;
            }

            if (_beamRenderers != null)
            {
                for (int i = 0; i < _beamRenderers.Length; i++)
                {
                    if (_beamRenderers[i] != null)
                    {
                        if (mat != null)
                        {
                            _beamRenderers[i].sharedMaterial = mat;
                        }
                        _beamRenderers[i].sortingLayerID = ownerSr.sortingLayerID;
                        _beamRenderers[i].sortingOrder = ownerSr.sortingOrder + 11;
                    }
                }
            }

            _sortingSynced = true;
            _syncedSortingOwnerNetId = owner.netId;
            if (ModConstants.EnableVerboseCombatLogs)
            {
                Debug.Log(
                    $"{ModConstants.LogPrefix} 球体渲染已对齐 (netId={netId}, owner={owner.netId}): layer={ownerSr.gameObject.layer}({LayerMask.LayerToName(ownerSr.gameObject.layer)}), sortingLayer={ownerSr.sortingLayerName}, order={ownerSr.sortingOrder + 10}, orbDiameter={GetEffectiveWorldRadius() * 2f:F2}, mat={(mat != null ? mat.name : "null")}, pos={transform.position}");
            }
        }

        private static SpriteRenderer FindPrimaryBodyRenderer(PlayerAvatar owner)
        {
            SpriteRenderer[] renderers = owner.GetComponentsInChildren<SpriteRenderer>(false);
            SpriteRenderer best = null;
            float bestHeight = -1f;

            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                if (sr == null || !sr.enabled || sr.sprite == null)
                {
                    continue;
                }

                string n = sr.gameObject.name;
                string matName = sr.sharedMaterial != null ? sr.sharedMaterial.name : string.Empty;
                if (n.IndexOf("Shadow", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Mark", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Stencil", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Mask", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    matName.IndexOf("Stencil", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    matName.IndexOf("Mask", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sr.GetComponentInParent<WeaponSimple>() != null ||
                    sr.GetComponentInParent<NewWeaponBody>() != null)
                {
                    continue;
                }

                float h = sr.bounds.size.y;
                if (h > bestHeight)
                {
                    bestHeight = h;
                    best = sr;
                }
            }

            return best;
        }

        private static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null)
            {
                return;
            }

            root.layer = layer;
            Transform t = root.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetLayerRecursively(t.GetChild(i).gameObject, layer);
            }
        }

        private PlayerAvatar FindOwnerPlayer()
        {
            uint targetNetId = _syncedOwnerNetId.Value;
            if (targetNetId == 0u)
            {
                return null;
            }

            if (_cachedOwnerPlayer != null && _cachedOwnerNetId == targetNetId)
            {
                return _cachedOwnerPlayer;
            }

            if (isServer && NetworkServer.spawned.TryGetValue(targetNetId, out NetworkIdentity serverNi) && serverNi != null)
            {
                PlayerAvatar serverPlayer = serverNi.GetComponent<PlayerAvatar>();
                if (serverPlayer != null)
                {
                    _cachedOwnerPlayer = serverPlayer;
                    _cachedOwnerNetId = targetNetId;
                    _cachedOwnerWeaponController = serverPlayer.GetComponent<WeaponControllerSimple>();
                    return serverPlayer;
                }
            }

            if (NetworkClient.spawned.TryGetValue(targetNetId, out NetworkIdentity clientNi) && clientNi != null)
            {
                PlayerAvatar clientPlayer = clientNi.GetComponent<PlayerAvatar>();
                if (clientPlayer != null)
                {
                    _cachedOwnerPlayer = clientPlayer;
                    _cachedOwnerNetId = targetNetId;
                    _cachedOwnerWeaponController = clientPlayer.GetComponent<WeaponControllerSimple>();
                    return clientPlayer;
                }
            }

            // 严禁兜底到 CombatManager.Instance.CurrentPlayer，避免联机断线孤儿球误认房主
            _cachedOwnerPlayer = null;
            _cachedOwnerWeaponController = null;
            return null;
        }

        private void UpdateBeamsVisual(float dt)
        {
            if (_beamPivot == null || _beamRenderers == null)
            {
                return;
            }

            _beamPivot.Rotate(0f, 0f, ModConstants.OrbBeamRotateSpeedDeg * dt);

            float ratio = _syncedSpeedRatio.Value;
            _currentBeamTier = EvaluateBeamTierWithHysteresis(ratio, _currentBeamTier);

            for (int i = 0; i < _beamRenderers.Length; i++)
            {
                SpriteRenderer sr = _beamRenderers[i];
                if (sr == null)
                {
                    continue;
                }

                float targetAlpha = i < _currentBeamTier ? ModConstants.OrbBeamColor.a : 0f;
                _beamAlphas[i] = Mathf.MoveTowards(_beamAlphas[i], targetAlpha, ModConstants.OrbBeamFadeSpeed * dt);

                Color c = ModConstants.OrbBeamColor;
                c.a = _beamAlphas[i];
                sr.color = c;
            }
        }

        private void UpdateTrailVisual()
        {
            if (_trailRenderer == null)
            {
                return;
            }

            float ratio = _syncedSpeedRatio.Value;
            if (ratio < ModConstants.OrbTrailMinSpeedRatio)
            {
                _trailRenderer.emitting = false;
                _trailRenderer.time = 0f;
                return;
            }

            float t = Mathf.Clamp01((ratio - ModConstants.OrbTrailMinSpeedRatio) / (1f - ModConstants.OrbTrailMinSpeedRatio));
            _trailRenderer.emitting = true;
            _trailRenderer.time = Mathf.Lerp(ModConstants.OrbTrailMinTime, ModConstants.OrbTrailMaxTime, t);
        }

        private static int EvaluateBeamTierWithHysteresis(float ratio, int currentTier)
        {
            float h = ModConstants.OrbBeamHysteresis;

            if (currentTier >= 3)
            {
                if (ratio >= ModConstants.OrbBeamTier3Ratio - h) return 3;
            }
            else if (ratio >= ModConstants.OrbBeamTier3Ratio)
            {
                return 3;
            }

            if (currentTier >= 2)
            {
                if (ratio >= ModConstants.OrbBeamTier2Ratio - h) return 2;
            }
            else if (ratio >= ModConstants.OrbBeamTier2Ratio)
            {
                return 2;
            }

            if (currentTier >= 1)
            {
                if (ratio >= ModConstants.OrbBeamTier1Ratio - h) return 1;
            }
            else if (ratio >= ModConstants.OrbBeamTier1Ratio)
            {
                return 1;
            }

            return 0;
        }
    }
}
