using System;
using System.Collections;
using System.Collections.Generic;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using IssizOrman.Visuals;
using IssizOrman.World;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace IssizOrman.AI
{
    public enum JackalState
    {
        Patrol,
        Alert,
        FlankApproach,
        StalkOrbit,
        FeintStep,
        Telegraph,
        QuickJawSnap,
        PredatorPounce,
        SkidRecovery,
        DoubleMaul,
        RecoilHop,
        AlphaCommandHowl,
        AlphaGroundSlam,
        Stagger,
        Dead
    }

    public enum JackalAttackType
    {
        QuickJawSnap,
        PredatorPounce,
        AlphaDoubleMaul,
        AlphaLeapingMaul,
        AlphaGroundSlam
    }

    [RequireComponent(typeof(NavMeshAgent), typeof(HealthComponent), typeof(Rigidbody))]
    public class JackalAI : MonoBehaviour, ISlowable
    {
        [Header("Data")]
        [SerializeField] private EnemyStatsSO stats;

        [Header("Patrol")]
        [SerializeField] private Transform[] patrolWaypoints;
        [SerializeField] private float wanderRadius = 5.5f;
        [SerializeField] private float waypointWaitMin = 1.6f;
        [SerializeField] private float waypointWaitMax = 3.2f;
        [SerializeField] private float leashDistance = 26f;
        [SerializeField] private float packAlertRadius = 12f;

        [Header("Natural Pack Stalk & Anti-Stuck")]
        [SerializeField] private float alertDuration = 0.42f;
        [SerializeField] private float repathInterval = 0.16f;
        [SerializeField] private float staggerDuration = 0.28f;
        [SerializeField] private float lungeHitRadius = 1.15f;
        [SerializeField] private float flankPreferredDistance = 4.2f;
        [SerializeField] private float stopBeforePlayerRadius = 0.92f;
        [SerializeField] private float offMeshJumpDuration = 0.45f;
        [SerializeField] private float offMeshJumpArcHeight = 1.2f;
        [SerializeField] private float stuckCheckInterval = 0.55f;
        [SerializeField] private float stuckMinMoveDistance = 0.22f;

        [Header("Canid Attack Ranges & Boss Settings")]
        [SerializeField] private float quickBiteRange = 2.2f;
        [SerializeField] private float pounceMaxRange = 4.6f;
        [SerializeField] private float alphaDoubleBiteRange = 2.8f;
        [SerializeField] private float alphaLeapMaxRange = 5.6f;
        [SerializeField] private float bossShockwaveRadius = 5.2f;
        [SerializeField] private float bossShockwaveTelegraph = 0.75f;
        [SerializeField] private float bossCommandHowlCooldown = 14f;
        [SerializeField] private int bossShockwaveDamage = 22;
        [SerializeField] private GameObject reinforcementPrefab;

        [Header("Loot Drops")]
        [SerializeField] private GameObject lootPickupPrefab;
        [SerializeField] private LootItemSO fangItem;
        [SerializeField] private LootItemSO potionItem;
        [SerializeField] private LootItemSO relicItem;

        [Header("Diegetic Telegraph & Natural VFX")]
        [SerializeField] private Texture2D softGlowParticleTexture;

        private const float MaxSafeBloomRgb = 0.65f;
        private const float MaxSafeParticleAlpha = 0.42f;

        private static readonly int PatrolVariantHash = Animator.StringToHash("PatrolVariant");
        private static readonly int HitSideHash = Animator.StringToHash("HitSide");
        private static readonly int LandHash = Animator.StringToHash("Land");
        private static readonly int SlamHash = Animator.StringToHash("Slam");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        // Shared runtime fallbacks (zero per-instance leaks)
        private static Texture2D _fallbackSoftCircleTex;
        private static Material _sharedDustParticleMat;
        private static Material _sharedStoneChipMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSharedVfxStatics()
        {
            _fallbackSoftCircleTex = null;
            _sharedDustParticleMat = null;
            _sharedStoneChipMat = null;
        }

        private struct EyeMaterialSlot
        {
            public Renderer Renderer;
            public int MaterialIndex;
        }

        private NavMeshAgent _agent;
        private HealthComponent _health;
        private Rigidbody _rb;
        private CharacterVisualRig _visualRig;
        private Collider[] _colliders;
        private int _obstacleLayerMask;

        // Direct wolf Animator parameter cache (safe even on legacy controllers)
        private Animator _wolfAnimator;
        private RuntimeAnimatorController _cachedWolfController;
        private bool _wolfAnimParamsCached;
        private bool _hasPatrolVariantParam;
        private bool _hasHitSideParam;
        private bool _hasLandParam;
        private bool _hasSlamParam;

        // Procedural additive rig & eye glint state (LateUpdate, zero GC)
        private Transform _poseTarget;
        private Vector3 _poseRestLocalPos;
        private Quaternion _poseRestLocalRot = Quaternion.identity;
        private Vector3 _poseRestLocalScale = Vector3.one;
        private bool _hasPoseTarget;
        private Transform _neckBone;
        private Transform _headBone;
        private readonly List<EyeMaterialSlot> _eyeSlots = new List<EyeMaterialSlot>(4);
        private MaterialPropertyBlock _eyeGlintMpb;
        private float _eyeGlintTimer;
        private float _eyeGlintDuration;
        private bool _eyeGlintActive;

        private float _coilWeight;
        private float _stretchWeight;
        private float _howlHeadWeight;
        private float _visualArcY;
        private float _turnBankAngle;
        private Vector3 _lastFacingForBank = Vector3.forward;

        // Bloom-safe natural dust & Alpha ground slam VFX
        private ParticleSystem _pawDustPs;
        private ParticleSystem _alphaSlamDustPs;
        private ParticleSystem _alphaSlamStonePs;

        // Core AI state
        private Vector3 _homePosition;
        private Transform _target;
        private JackalState _state = JackalState.Patrol;
        private JackalAttackType _pendingAttack = JackalAttackType.PredatorPounce;

        private float _stateTimer;
        private float _stateDuration;
        private float _repathTimer;
        private float _patrolWaitTimer;
        private float _leashReturnTimer;
        private int _currentPatrolVariant;
        private bool _hasRolledPatrolVariant;
        private int _waypointIndex;
        private bool _hasAlertedPack;
        private float _delayedFollowerGrowlTimer;

        // Stalking, Feint & Attack timing
        private float _strafeSign = 1f;
        private float _strafeAngleOffset;
        private float _strafeFlipTimer;
        private float _minStalkOrbitTimer;
        private float _maxStalkOrbitTimer;
        private float _feintCooldownTimer;
        private float _attackCooldownTimer;
        private bool _hasCompletedInitialOrbit;

        // Feint / Pounce / Bite / Skid / Recoil motion state
        private Vector3 _lungeDirection;
        private float _pounceCurveSign = 1f;
        private float _pounceTravelDistance;
        private float _pouncePrevEase;
        private float _pouncePrevLateral;
        private bool _pounceHasHit;
        private bool _pounceSnapSfxPlayed;
        private bool _biteStepHitDealt;
        private bool _biteSnapSfxPlayed;
        private Vector3 _recoilDir;
        private float _recoilDistance;
        private float _feintForwardDist;

        // Pack buff & hit pressure tracking
        private float _packBuffMultiplier = 1f;
        private float _packBuffTimer;
        private float _recentHitWindowTimer;
        private int _recentHitCount;
        private bool _lastHitWasHeavy;

        // Footstep cadence tracking
        private float _pawStepDistanceAccum;
        private Vector3 _lastPawSamplePos;

        // Anti-stuck watchdog state
        private float _stuckCheckTimer;
        private Vector3 _lastStuckSamplePos;
        private int _consecutiveStucks;

        // Alpha Boss Phase 2 & Command Howl state
        private bool _isPhase2;
        private bool _pendingPhase2Howl;
        private bool _hasSummonedReinforcements;
        private float _commandHowlCooldownTimer;
        private bool _alphaHowlTriggeredBuff;
        private bool _alphaSlamReleased;
        private float _alphaGatherDustTimer;
        private int _doubleMaulStep;
        private float _subActionTimer;

        // Manual NavMeshLink traversal
        private bool _isTraversingOffMeshLink;
        private Coroutine _offMeshLinkRoutine;

        // Slow debuff
        private float _slowMultiplier = 1f;
        private float _slowTimer;

        private readonly Collider[] _hitBuffer = new Collider[32];

        public JackalState CurrentState => _state;
        public bool IsDead => _state == JackalState.Dead || (_health != null && _health.IsDead);
        public bool IsAlpha => stats != null && stats.isAlpha;
        public bool IsInCombat => !IsDead && _state != JackalState.Patrol;
        public bool IsPhase2 => _isPhase2;

        private float PhaseSpeedScale => (IsAlpha && _isPhase2) ? 0.86f : 1f;
        private float BaseMoveSpeed => stats != null ? stats.moveSpeed : 2.4f;
        private float BaseChaseSpeed => stats != null ? stats.chaseSpeed : 5.2f;
        private float DetectionRange => stats != null ? stats.detectionRange : 10.5f;
        private float BaseTelegraphDuration => stats != null ? stats.telegraphDuration : 0.42f;
        private int BaseAttackDamage => stats != null ? stats.attackDamage : 12;
        private float VisualScale => stats != null ? stats.visualScale : 1f;
        private float DropPotionChance => stats != null ? stats.dropPotionChance : 0.4f;
        private float EffectiveSpeedMultiplier => _slowMultiplier * _packBuffMultiplier;
        private float StalkRingDistance => JackalPackCoordinator.GetRoleRingDistance(this, IsAlpha ? 3.8f : flankPreferredDistance);

        private void Reset()
        {
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _health = GetComponent<HealthComponent>();
            _rb = GetComponent<Rigidbody>();
            _visualRig = GetComponentInChildren<CharacterVisualRig>();
            _colliders = GetComponentsInChildren<Collider>();
            _obstacleLayerMask = LayerMask.GetMask("Obstacle");
            _eyeGlintMpb = new MaterialPropertyBlock();

            // Enforce official Unity NavMeshAgent + kinematic Rigidbody rule (Guardrail #9).
            _rb.isKinematic = true;
            _rb.useGravity = false;

            _agent.updateRotation = false;
            _agent.autoTraverseOffMeshLink = false;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
            _agent.avoidancePriority = IsAlpha ? 34 : UnityEngine.Random.Range(45, 68);

            _homePosition = transform.position;
            _lastStuckSamplePos = transform.position;
            _lastPawSamplePos = transform.position;
            _strafeSign = UnityEngine.Random.value > 0.5f ? 1f : -1f;
            _feintCooldownTimer = UnityEngine.Random.Range(2.4f, 4.4f);
            _commandHowlCooldownTimer = 7.5f;

            if (stats != null)
            {
                int targetHp = IsAlpha ? Mathf.Max(stats.maxHealth, 260) : stats.maxHealth;
                _health.ResetHealth(targetHp);
                if (Mathf.Abs(stats.visualScale - 1f) > 0.01f)
                {
                    transform.localScale = Vector3.one * stats.visualScale;
                }
            }

            DisableLegacyArcadeMarkers();
            CachePoseAndEyeTargets();
            CreateNaturalVfxSystems();
        }

        private void OnEnable()
        {
            JackalPackCoordinator.Register(this);

            if (_health != null)
            {
                _health.OnDamaged += HandleDamaged;
                _health.OnDied += HandleDied;
            }
        }

        private void OnDisable()
        {
            JackalPackCoordinator.Unregister(this);

            if (_health != null)
            {
                _health.OnDamaged -= HandleDamaged;
                _health.OnDied -= HandleDied;
            }

            ClearEyeGlint();
        }

        private void Start()
        {
            _homePosition = transform.position;
            _lastStuckSamplePos = transform.position;
            _lastPawSamplePos = transform.position;
            CacheWolfAnimatorParams();

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.speed = BaseMoveSpeed * EffectiveSpeedMultiplier;
            }

            if (_state == JackalState.Patrol)
            {
                EnterPatrol();
            }
        }

        private void Update()
        {
            if (_state == JackalState.Dead)
            {
                return;
            }

            if (Time.timeScale <= 0.001f || (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing))
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                {
                    _agent.isStopped = true;
                }

                _visualRig?.SetMoveSpeed(0f);
                return;
            }

            float dt = Time.deltaTime;
            UpdateTimers(dt);

            if (_isTraversingOffMeshLink)
            {
                return;
            }

            if (_agent != null && _agent.enabled && _agent.isOnOffMeshLink)
            {
                _offMeshLinkRoutine = StartCoroutine(TraverseOffMeshLinkRoutine());
                return;
            }

            ResolveTarget();
            UpdateAntiStuckWatchdog();

            switch (_state)
            {
                case JackalState.Patrol:
                    UpdatePatrol();
                    break;
                case JackalState.Alert:
                    UpdateAlert();
                    break;
                case JackalState.FlankApproach:
                    UpdateFlankApproach();
                    break;
                case JackalState.StalkOrbit:
                    UpdateStalkOrbit();
                    break;
                case JackalState.FeintStep:
                    UpdateFeintStep();
                    break;
                case JackalState.Telegraph:
                    UpdateTelegraph();
                    break;
                case JackalState.QuickJawSnap:
                    UpdateQuickJawSnap();
                    break;
                case JackalState.PredatorPounce:
                    UpdatePredatorPounce();
                    break;
                case JackalState.SkidRecovery:
                    UpdateSkidRecovery();
                    break;
                case JackalState.DoubleMaul:
                    UpdateDoubleMaul();
                    break;
                case JackalState.RecoilHop:
                    UpdateRecoilHop();
                    break;
                case JackalState.AlphaCommandHowl:
                    UpdateAlphaCommandHowl();
                    break;
                case JackalState.AlphaGroundSlam:
                    UpdateAlphaGroundSlam();
                    break;
                case JackalState.Stagger:
                    UpdateStagger();
                    break;
            }

            SyncAnimationWithNavMeshVelocity();
            UpdatePawFootsteps();
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            UpdateProceduralRigPose(dt);
            UpdateEyeGlint(dt);
        }

        public void ApplySlow(float speedMultiplier, float duration)
        {
            if (IsDead || duration <= 0f)
            {
                return;
            }

            float clamped = Mathf.Clamp(speedMultiplier, 0.1f, 1f);
            _slowMultiplier = _slowTimer > 0f ? Mathf.Min(_slowMultiplier, clamped) : clamped;
            _slowTimer = Mathf.Max(_slowTimer, duration);
            RefreshAgentSpeed();
        }

        public void ApplyPackCommandBuff(float speedMultiplier, float duration)
        {
            if (IsDead || duration <= 0f)
            {
                return;
            }

            _packBuffMultiplier = Mathf.Max(_packBuffMultiplier, Mathf.Clamp(speedMultiplier, 1f, 1.35f));
            _packBuffTimer = Mathf.Max(_packBuffTimer, duration);
            RefreshAgentSpeed();
        }

        public void ReceivePackAlert(Transform target)
        {
            if (IsDead || target == null)
            {
                return;
            }

            if (_state == JackalState.Patrol)
            {
                _target = target;
                EnterAlert(broadcastToPack: false);
            }
        }

        // =====================================================================
        // Timers, Buffs & Footsteps
        // =====================================================================

        private void UpdateTimers(float dt)
        {
            if (_slowTimer > 0f)
            {
                _slowTimer -= dt;
                if (_slowTimer <= 0f)
                {
                    _slowTimer = 0f;
                    _slowMultiplier = 1f;
                    RefreshAgentSpeed();
                }
            }

            if (_packBuffTimer > 0f)
            {
                _packBuffTimer -= dt;
                if (_packBuffTimer <= 0f)
                {
                    _packBuffTimer = 0f;
                    _packBuffMultiplier = 1f;
                    RefreshAgentSpeed();
                }
            }

            if (_attackCooldownTimer > 0f)
            {
                _attackCooldownTimer = Mathf.Max(0f, _attackCooldownTimer - dt);
            }

            if (_commandHowlCooldownTimer > 0f)
            {
                _commandHowlCooldownTimer = Mathf.Max(0f, _commandHowlCooldownTimer - dt);
            }

            if (_leashReturnTimer > 0f)
            {
                _leashReturnTimer = Mathf.Max(0f, _leashReturnTimer - dt);
            }

            if (_feintCooldownTimer > 0f)
            {
                _feintCooldownTimer = Mathf.Max(0f, _feintCooldownTimer - dt);
            }

            if (_recentHitWindowTimer > 0f)
            {
                _recentHitWindowTimer -= dt;
                if (_recentHitWindowTimer <= 0f)
                {
                    _recentHitWindowTimer = 0f;
                    _recentHitCount = 0;
                    _lastHitWasHeavy = false;
                }
            }

            if (_delayedFollowerGrowlTimer > 0f)
            {
                _delayedFollowerGrowlTimer -= dt;
                if (_delayedFollowerGrowlTimer <= 0f)
                {
                    _delayedFollowerGrowlTimer = 0f;
                    AudioManager.Instance?.PlayWolfGrowlWarn(transform.position, IsAlpha);
                }
            }
        }

        private void UpdatePawFootsteps()
        {
            bool isRunningOrWalking =
                _state == JackalState.Patrol ||
                _state == JackalState.FlankApproach ||
                _state == JackalState.StalkOrbit;

            if (!isRunningOrWalking || _agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                _lastPawSamplePos = transform.position;
                _pawStepDistanceAccum = 0f;
                return;
            }

            float moved = HorizontalDistance(transform.position, _lastPawSamplePos);
            _lastPawSamplePos = transform.position;

            float speed = _agent.velocity.magnitude;
            if (speed < 0.75f)
            {
                return;
            }

            _pawStepDistanceAccum += moved;
            float strideDist = speed > 3.6f ? 1.25f * VisualScale : 0.95f * VisualScale;
            if (_pawStepDistanceAccum >= strideDist)
            {
                _pawStepDistanceAccum = 0f;
                if (_target == null || HorizontalDistance(transform.position, _target.position) <= 16f)
                {
                    AudioManager.Instance?.PlayWolfPawFootstep(transform.position, IsAlpha, isSkid: false);
                }
            }
        }

        // =====================================================================
        // Anti-Stuck Watchdog (Guardrail #9)
        // =====================================================================

        private void UpdateAntiStuckWatchdog()
        {
            bool isMobileState =
                _state == JackalState.Patrol ||
                _state == JackalState.FlankApproach ||
                _state == JackalState.StalkOrbit;

            if (!isMobileState)
            {
                ResetStuckWatchdog();
                return;
            }

            // Don't falsely trigger while intentionally resting/foraging at a patrol waypoint.
            if (_state == JackalState.Patrol &&
                _patrolWaitTimer > 0f &&
                _agent != null &&
                _agent.enabled &&
                _agent.isOnNavMesh &&
                !_agent.pathPending &&
                _agent.remainingDistance <= 0.65f)
            {
                ResetStuckWatchdog();
                return;
            }

            _stuckCheckTimer += Time.deltaTime;
            if (_stuckCheckTimer < stuckCheckInterval)
            {
                return;
            }

            float moved = HorizontalDistance(transform.position, _lastStuckSamplePos);
            _stuckCheckTimer = 0f;
            _lastStuckSamplePos = transform.position;

            if (moved >= stuckMinMoveDistance)
            {
                _consecutiveStucks = 0;
                return;
            }

            _consecutiveStucks++;
            HandleStuckRecovery();
        }

        private void HandleStuckRecovery()
        {
            JackalPackCoordinator.ReleaseFlankSlot(this);

            if (_state == JackalState.Patrol)
            {
                PickNextPatrolDestination();
                return;
            }

            if (_target == null || IsTargetDead())
            {
                EnterPatrol();
                return;
            }

            if (_state == JackalState.StalkOrbit)
            {
                if (TryCommitAttack(ignoreCooldown: true))
                {
                    return;
                }

                EnterFlankApproach(forceNewSlot: true);
                SetDirectApproachFallback();
                return;
            }

            if (TryCommitAttack(ignoreCooldown: _consecutiveStucks >= 2))
            {
                return;
            }

            if (_consecutiveStucks >= 2)
            {
                SetDirectApproachFallback();
            }
            else if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                Vector3 freshSlot = JackalPackCoordinator.ReserveFlankSlot(
                    this,
                    _target,
                    Mathf.Max(2.8f, StalkRingDistance - 0.5f),
                    forceNewSlot: true);
                _agent.SetDestination(freshSlot);
            }
        }

        private void SetDirectApproachFallback()
        {
            if (_target == null || _agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                return;
            }

            Vector3 jitter = new Vector3(UnityEngine.Random.Range(-1.1f, 1.1f), 0f, UnityEngine.Random.Range(-1.1f, 1.1f));
            Vector3 desired = _target.position + jitter;
            if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
            {
                _agent.SetDestination(hit.position);
            }
            else
            {
                _agent.SetDestination(_target.position);
            }
            // Hold fallback path briefly so UpdateFlankApproach doesn't immediately overwrite it on the next frame.
            _repathTimer = Mathf.Max(_repathTimer, 0.65f);
        }

        private void ResetStuckWatchdog()
        {
            _stuckCheckTimer = 0f;
            _lastStuckSamplePos = transform.position;
        }

        // =====================================================================
        // Speed & Animation Synchronization
        // =====================================================================

        private void RefreshAgentSpeed()
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                return;
            }

            float desiredBase;
            switch (_state)
            {
                case JackalState.Patrol:
                    desiredBase = Mathf.Min(BaseMoveSpeed, 2.5f);
                    break;
                case JackalState.StalkOrbit:
                    // Natural canid stalking trot (2.6 - 3.4 m/s) instead of constant full gallop
                    desiredBase = IsAlpha ? 3.55f : Mathf.Clamp(Mathf.Lerp(BaseMoveSpeed, BaseChaseSpeed, 0.34f), 2.6f, 3.45f);
                    break;
                case JackalState.FlankApproach:
                    desiredBase = BaseChaseSpeed * (_isPhase2 ? 1.12f : 1f);
                    break;
                default:
                    desiredBase = BaseMoveSpeed;
                    break;
            }

            _agent.speed = desiredBase * EffectiveSpeedMultiplier;
        }

        private void SyncAnimationWithNavMeshVelocity()
        {
            if (_visualRig == null)
            {
                return;
            }

            if (_state == JackalState.PredatorPounce)
            {
                _visualRig.SetMoveSpeed(5.2f * EffectiveSpeedMultiplier);
                return;
            }

            if (_state == JackalState.FeintStep)
            {
                _visualRig.SetMoveSpeed(3.4f * EffectiveSpeedMultiplier);
                return;
            }

            if (_state == JackalState.Alert ||
                _state == JackalState.Telegraph ||
                _state == JackalState.QuickJawSnap ||
                _state == JackalState.SkidRecovery ||
                _state == JackalState.DoubleMaul ||
                _state == JackalState.RecoilHop ||
                _state == JackalState.AlphaCommandHowl ||
                _state == JackalState.AlphaGroundSlam ||
                _state == JackalState.Stagger)
            {
                _visualRig.SetMoveSpeed(0f);
                return;
            }

            float speed = (_agent != null && _agent.enabled && _agent.isOnNavMesh) ? _agent.velocity.magnitude : 0f;
            _visualRig.SetMoveSpeed(speed);
        }

        // =====================================================================
        // Manual NavMeshLink Parabolic Traversal
        // =====================================================================

        private IEnumerator TraverseOffMeshLinkRoutine()
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnOffMeshLink)
            {
                _isTraversingOffMeshLink = false;
                yield break;
            }

            _isTraversingOffMeshLink = true;
            OffMeshLinkData linkData = _agent.currentOffMeshLinkData;

            Vector3 startPos = transform.position;
            Vector3 endPos = linkData.endPos + Vector3.up * _agent.baseOffset;
            Vector3 horizontalDir = endPos - startPos;
            horizontalDir.y = 0f;

            if (horizontalDir.sqrMagnitude > 0.001f)
            {
                _visualRig?.SetFacing(horizontalDir.normalized);
            }

            SetPatrolVariant(0);
            _visualRig?.SetTelegraphing(false);
            _visualRig?.SetMoveSpeed(BaseChaseSpeed * EffectiveSpeedMultiplier);
            _visualRig?.TriggerLunge();
            AudioManager.Instance?.PlayWolfPounceWhoosh(transform.position, IsAlpha);

            float duration = Mathf.Max(0.2f, offMeshJumpDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                if (_state == JackalState.Dead)
                {
                    _isTraversingOffMeshLink = false;
                    yield break;
                }

                if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                {
                    yield return null;
                    continue;
                }

                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                Vector3 pos = Vector3.Lerp(startPos, endPos, t);
                pos.y += 4f * offMeshJumpArcHeight * t * (1f - t);
                transform.position = pos;
                yield return null;
            }

            transform.position = endPos;

            if (_agent != null && _agent.enabled && _agent.isOnOffMeshLink)
            {
                _agent.CompleteOffMeshLink();
            }

            TriggerWolfLand();
            EmitPawDustBurst(5, IsAlpha && _isPhase2);

            _isTraversingOffMeshLink = false;
            _offMeshLinkRoutine = null;
            ResetStuckWatchdog();
        }

        // =====================================================================
        // State: Patrol (Calm Idle_2 / Eating Flavor)
        // =====================================================================

        private void EnterPatrol()
        {
            _state = JackalState.Patrol;
            _hasAlertedPack = false;
            _hasCompletedInitialOrbit = false;
            _visualArcY = 0f;
            JackalPackCoordinator.ReleaseFlankSlot(this);
            JackalPackCoordinator.ReleaseAttackToken(this);
            JackalPackCoordinator.NotifyCombatStateChanged();

            _visualRig?.SetTelegraphing(false);
            SetPatrolVariant(0);
            ResetStuckWatchdog();

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                RefreshAgentSpeed();
                PickNextPatrolDestination();
            }
        }

        private void UpdatePatrol()
        {
            if (CanDetectTarget())
            {
                EnterAlert(broadcastToPack: true);
                return;
            }

            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                return;
            }

            _agent.isStopped = false;
            RefreshAgentSpeed();

            if (!_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + 0.45f)
            {
                // Alternate between Idle (0), Idle_2 look-around (1), and Eating/foraging (2) while resting calmly.
                if (!_hasRolledPatrolVariant)
                {
                    _hasRolledPatrolVariant = true;
                    float roll = UnityEngine.Random.value;
                    int variant = roll < 0.34f ? 0 : (roll < 0.72f ? 1 : 2);
                    SetPatrolVariant(variant);
                }

                _patrolWaitTimer -= Time.deltaTime;
                if (_patrolWaitTimer <= 0f)
                {
                    SetPatrolVariant(0);
                    PickNextPatrolDestination();
                }
            }
            else
            {
                if (_currentPatrolVariant != 0)
                {
                    SetPatrolVariant(0);
                }

                UpdateMovementFacing();
            }
        }

        private void PickNextPatrolDestination()
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                return;
            }

            _patrolWaitTimer = UnityEngine.Random.Range(waypointWaitMin, waypointWaitMax);
            _hasRolledPatrolVariant = false;
            SetPatrolVariant(0);

            if (patrolWaypoints != null && patrolWaypoints.Length > 0)
            {
                Transform wp = patrolWaypoints[_waypointIndex % patrolWaypoints.Length];
                _waypointIndex = (_waypointIndex + 1) % patrolWaypoints.Length;
                if (wp != null && NavMesh.SamplePosition(wp.position, out NavMeshHit wpHit, 2.5f, NavMesh.AllAreas))
                {
                    _agent.SetDestination(wpHit.position);
                    return;
                }
            }

            Vector2 circle = UnityEngine.Random.insideUnitCircle * wanderRadius;
            Vector3 candidate = _homePosition + new Vector3(circle.x, 0f, circle.y);
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
            {
                _agent.SetDestination(hit.position);
            }
            else
            {
                _agent.SetDestination(_homePosition);
            }
        }

        // =====================================================================
        // State: Alert (Zero Neon '!' — Leader Howl / Follower Growl + Eye Glint)
        // =====================================================================

        private void EnterAlert(bool broadcastToPack)
        {
            _state = JackalState.Alert;
            _stateTimer = alertDuration;
            _hasRolledPatrolVariant = false;
            SetPatrolVariant(0);
            JackalPackCoordinator.NotifyCombatStateChanged();

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }

            _visualRig?.SetTelegraphing(false);
            FaceTarget();
            TriggerEyeGlint(0.24f);

            // Single leader howls; packmates reply with staggered warning growls (no audio pile-up!).
            if (JackalPackCoordinator.TryClaimPackAlertHowl(IsAlpha))
            {
                AudioManager.Instance?.PlayAlphaHowlCommand(transform.position, IsAlpha);
            }
            else
            {
                _delayedFollowerGrowlTimer = UnityEngine.Random.Range(0.15f, 0.36f);
            }

            if (broadcastToPack && !_hasAlertedPack && _target != null)
            {
                _hasAlertedPack = true;
                JackalPackCoordinator.AlertNearby(transform.position, packAlertRadius, _target, this);
            }
        }

        private void UpdateAlert()
        {
            FaceTarget();
            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
            {
                EnterFlankApproach(forceNewSlot: false);
            }
        }

        // =====================================================================
        // State: FlankApproach (Closes into 3.5-5.5m Bait/Flank Ring)
        // =====================================================================

        private void EnterFlankApproach(bool forceNewSlot)
        {
            _state = JackalState.FlankApproach;
            _repathTimer = 0f;
            _visualArcY = 0f;
            SetPatrolVariant(0);
            _visualRig?.SetTelegraphing(false);
            ResetStuckWatchdog();

            if (_target != null)
            {
                JackalPackCoordinator.ReserveFlankSlot(this, _target, StalkRingDistance, forceNewSlot);
            }

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                RefreshAgentSpeed();
            }
        }

        private void UpdateFlankApproach()
        {
            if (_target == null || IsTargetDead())
            {
                EnterPatrol();
                return;
            }

            if (IsAlpha && _pendingPhase2Howl)
            {
                EnterAlphaCommandHowl();
                return;
            }

            float distToTarget = HorizontalDistance(transform.position, _target.position);
            float distFromHome = HorizontalDistance(transform.position, _homePosition);

            if (distToTarget > leashDistance || (distFromHome > leashDistance && distToTarget > DetectionRange))
            {
                ReturnHome();
                return;
            }

            // Only interrupt approach directly if Alp walks into close jaw-snap range (<= 2.2m)
            // OR the wolf has already completed an initial stalk orbit and holds an attack window.
            if (distToTarget <= (IsAlpha ? alphaDoubleBiteRange : quickBiteRange))
            {
                if (TryCommitAttack(ignoreCooldown: false))
                {
                    return;
                }
            }
            else if (_hasCompletedInitialOrbit && distToTarget <= (IsAlpha ? alphaLeapMaxRange : pounceMaxRange))
            {
                if (TryCommitAttack(ignoreCooldown: false))
                {
                    return;
                }
            }

            float ringDist = StalkRingDistance;
            Vector3 flankGoal = JackalPackCoordinator.ReserveFlankSlot(this, _target, ringDist);
            float distToFlankGoal = HorizontalDistance(transform.position, flankGoal);

            if (distToFlankGoal <= 1.25f || (distToTarget <= ringDist + 0.55f && HasClearLineToTarget()))
            {
                EnterStalkOrbit();
                return;
            }

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                RefreshAgentSpeed();

                _repathTimer -= Time.deltaTime;
                if (_repathTimer <= 0f)
                {
                    _repathTimer = repathInterval;

                    Vector3 goal = (_hasCompletedInitialOrbit && _attackCooldownTimer <= 0f && JackalPackCoordinator.HasAttackToken(this))
                        ? ComputeStrikeApproachPoint()
                        : flankGoal + JackalPackCoordinator.ComputeSeparationOffset(this, 1.85f);

                    if (NavMesh.SamplePosition(goal, out NavMeshHit hit, 2.2f, NavMesh.AllAreas))
                    {
                        _agent.SetDestination(hit.position);
                    }
                    else
                    {
                        _agent.SetDestination(_target.position);
                    }
                }
            }

            UpdateMovementFacing();
        }

        // =====================================================================
        // State: StalkOrbit (3.5-5.5m Encirclement + Bait/Flank + FeintStep)
        // =====================================================================

        private void EnterStalkOrbit()
        {
            _state = JackalState.StalkOrbit;
            _repathTimer = 0f;
            _strafeAngleOffset = 0f;
            _strafeFlipTimer = UnityEngine.Random.Range(0.95f, 1.65f);

            PackRole role = JackalPackCoordinator.GetAssignedRole(this);
            if (IsAlpha)
            {
                _minStalkOrbitTimer = _hasCompletedInitialOrbit ? 0.35f : 0.65f;
                _maxStalkOrbitTimer = UnityEngine.Random.Range(1.25f, 1.95f) * PhaseSpeedScale;
            }
            else if (!_hasCompletedInitialOrbit)
            {
                // Mandatory initial stalk phase so wolves visibly circle Alp instead of rocket-lunging on sight.
                _minStalkOrbitTimer = role == PackRole.BaitFront
                    ? UnityEngine.Random.Range(0.55f, 0.90f)
                    : UnityEngine.Random.Range(1.05f, 1.75f);
                _maxStalkOrbitTimer = _minStalkOrbitTimer + UnityEngine.Random.Range(0.85f, 1.45f);
            }
            else
            {
                _minStalkOrbitTimer = role == PackRole.BaitFront
                    ? UnityEngine.Random.Range(0.40f, 0.75f)
                    : UnityEngine.Random.Range(0.65f, 1.25f);
                _maxStalkOrbitTimer = _minStalkOrbitTimer + UnityEngine.Random.Range(0.85f, 1.55f);
            }

            SetPatrolVariant(0);
            _visualRig?.SetTelegraphing(false);
            ResetStuckWatchdog();

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                RefreshAgentSpeed();
            }
        }

        private void UpdateStalkOrbit()
        {
            if (_target == null || IsTargetDead())
            {
                EnterPatrol();
                return;
            }

            if (IsAlpha && (_pendingPhase2Howl || (_commandHowlCooldownTimer <= 0f && _isPhase2)))
            {
                EnterAlphaCommandHowl();
                return;
            }

            float distToTarget = HorizontalDistance(transform.position, _target.position);
            float distFromHome = HorizontalDistance(transform.position, _homePosition);

            if (distToTarget > leashDistance || (distFromHome > leashDistance && distToTarget > DetectionRange))
            {
                ReturnHome();
                return;
            }

            float ringDist = StalkRingDistance;
            if (distToTarget > ringDist + 2.4f)
            {
                EnterFlankApproach(forceNewSlot: false);
                return;
            }

            _minStalkOrbitTimer -= Time.deltaTime;
            _maxStalkOrbitTimer -= Time.deltaTime;

            // Immediate reflex bite if Alp steps right into jaw range.
            if (distToTarget <= (IsAlpha ? alphaDoubleBiteRange : quickBiteRange))
            {
                if (TryCommitAttack(ignoreCooldown: false))
                {
                    _hasCompletedInitialOrbit = true;
                    return;
                }
            }

            // Once mandatory stalk beat completes, try committing to a natural bite/pounce.
            if (_minStalkOrbitTimer <= 0f)
            {
                _hasCompletedInitialOrbit = true;
                if (TryCommitAttack(ignoreCooldown: false))
                {
                    return;
                }

                // Pack wolves without an attack token probe Alp with occasional FeintStep tension!
                if (!IsAlpha &&
                    _feintCooldownTimer <= 0f &&
                    distToTarget >= 2.6f &&
                    distToTarget <= 5.2f &&
                    HasClearLineToTarget() &&
                    JackalPackCoordinator.IsWithinCameraMercyView(this, _target))
                {
                    EnterFeintStep();
                    return;
                }
            }

            if (_maxStalkOrbitTimer <= 0f)
            {
                _hasCompletedInitialOrbit = true;
                if (!TryCommitAttack(ignoreCooldown: true))
                {
                    EnterFlankApproach(forceNewSlot: true);
                }

                return;
            }

            _strafeFlipTimer -= Time.deltaTime;
            if (_strafeFlipTimer <= 0f)
            {
                _strafeSign = -_strafeSign;
                _strafeFlipTimer = UnityEngine.Random.Range(0.95f, 1.70f);
            }

            _strafeAngleOffset = Mathf.Clamp(
                _strafeAngleOffset + _strafeSign * 36f * Time.deltaTime,
                -42f,
                42f);
            if (Mathf.Abs(_strafeAngleOffset) >= 40f)
            {
                _strafeSign = -_strafeSign;
            }

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                RefreshAgentSpeed();

                _repathTimer -= Time.deltaTime;
                if (_repathTimer <= 0f)
                {
                    _repathTimer = repathInterval;
                    Vector3 orbitPos = JackalPackCoordinator.GetStrafeSlotPosition(
                        this,
                        _target,
                        ringDist,
                        _strafeAngleOffset);
                    Vector3 separated = orbitPos + JackalPackCoordinator.ComputeSeparationOffset(this, 1.95f);

                    if (NavMesh.SamplePosition(separated, out NavMeshHit hit, 1.8f, NavMesh.AllAreas))
                    {
                        _agent.SetDestination(hit.position);
                    }
                    else
                    {
                        _agent.SetDestination(orbitPos);
                    }
                }
            }

            Vector3 vel = (_agent != null && _agent.enabled && _agent.isOnNavMesh) ? _agent.velocity : Vector3.zero;
            vel.y = 0f;
            if (vel.sqrMagnitude > 0.25f)
            {
                Vector3 toPlayer = GetDirectionToTarget();
                Vector3 stalkFacing = (vel.normalized * 0.48f + toPlayer * 0.52f).normalized;
                _visualRig?.SetFacing(stalkFacing);
            }
            else
            {
                FaceTarget();
            }
        }

        // =====================================================================
        // State: FeintStep (Non-Damaging Predator Pressure Probe)
        // =====================================================================

        private void EnterFeintStep()
        {
            _state = JackalState.FeintStep;
            _stateDuration = 0.48f;
            _stateTimer = _stateDuration;
            _feintCooldownTimer = UnityEngine.Random.Range(3.2f, 5.2f);
            _feintForwardDist = 0.72f;
            _lungeDirection = GetDirectionToTarget();

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }

            _visualRig?.SetFacing(_lungeDirection);
            AudioManager.Instance?.PlayWolfGrowlWarn(transform.position, IsAlpha);
        }

        private void UpdateFeintStep()
        {
            if (_target == null || IsTargetDead())
            {
                EnterPatrol();
                return;
            }

            _stateTimer -= Time.deltaTime;
            float progress = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.01f, _stateDuration));

            _lungeDirection = GetDirectionToTarget();
            _visualRig?.SetFacing(_lungeDirection);

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                if (progress < 0.42f)
                {
                    // Quick threatening step forward (0.7m)
                    float stepSpeed = (_feintForwardDist / (_stateDuration * 0.42f)) * EffectiveSpeedMultiplier;
                    MoveBoundedTowardTarget(_lungeDirection, stepSpeed * Time.deltaTime);
                }
                else
                {
                    // Immediate wary spring back into the stalk ring
                    float backSpeed = (_feintForwardDist * 0.85f / (_stateDuration * 0.58f)) * EffectiveSpeedMultiplier;
                    _agent.Move(-_lungeDirection * (backSpeed * Time.deltaTime));
                }
            }

            if (_stateTimer <= 0f)
            {
                EnterStalkOrbit();
            }
        }

        // =====================================================================
        // Attack Commitment & 4-Layer Diegetic Telegraph (ZERO Floor Arrows!)
        // =====================================================================

        private bool TryCommitAttack(bool ignoreCooldown)
        {
            if (_target == null || IsTargetDead())
            {
                return false;
            }

            if (!ignoreCooldown && _attackCooldownTimer > 0f)
            {
                return false;
            }

            float distToTarget = HorizontalDistance(transform.position, _target.position);

            if (IsAlpha)
            {
                if (_pendingPhase2Howl || (_commandHowlCooldownTimer <= 0f && (_isPhase2 || distToTarget <= bossShockwaveRadius + 2.2f)))
                {
                    EnterAlphaCommandHowl();
                    return true;
                }

                if (!HasClearLineToTarget())
                {
                    return false;
                }

                if (distToTarget <= alphaDoubleBiteRange)
                {
                    EnterTelegraphForAttack(JackalAttackType.AlphaDoubleMaul);
                    return true;
                }

                if (distToTarget <= alphaLeapMaxRange)
                {
                    EnterTelegraphForAttack(JackalAttackType.AlphaLeapingMaul);
                    return true;
                }

                return false;
            }

            if (!HasClearLineToTarget())
            {
                return false;
            }

            if (distToTarget <= quickBiteRange)
            {
                if (JackalPackCoordinator.TryAcquireAttackToken(this, _target))
                {
                    EnterTelegraphForAttack(JackalAttackType.QuickJawSnap);
                    return true;
                }

                return false;
            }

            if (distToTarget <= pounceMaxRange)
            {
                if (JackalPackCoordinator.TryAcquireAttackToken(this, _target))
                {
                    EnterTelegraphForAttack(JackalAttackType.PredatorPounce);
                    return true;
                }

                return false;
            }

            return false;
        }

        private void EnterTelegraphForAttack(JackalAttackType attackType)
        {
            _pendingAttack = attackType;
            _state = JackalState.Telegraph;
            SetPatrolVariant(0);

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }

            _lungeDirection = GetDirectionToTarget();
            _visualRig?.SetFacing(_lungeDirection);

            // 0.28s close jaw pullback, 0.40-0.45s full haunch-coil pounce telegraph
            switch (attackType)
            {
                case JackalAttackType.QuickJawSnap:
                    _stateDuration = 0.28f;
                    break;
                case JackalAttackType.PredatorPounce:
                    _stateDuration = Mathf.Clamp(BaseTelegraphDuration, 0.38f, 0.45f);
                    break;
                case JackalAttackType.AlphaDoubleMaul:
                    _stateDuration = 0.36f * PhaseSpeedScale;
                    break;
                case JackalAttackType.AlphaLeapingMaul:
                    _stateDuration = 0.44f * PhaseSpeedScale;
                    break;
                default:
                    _stateDuration = 0.42f;
                    break;
            }

            _stateTimer = _stateDuration;

            // Layer 1: Natural crouch/coil Animator state + LateUpdate procedural haunch coil
            _visualRig?.SetTelegraphing(true);

            // Layer 2: 3D rising snarl audio cue right at wind-up start
            AudioManager.Instance?.PlayWolfSnarlTelegraph(transform.position, IsAlpha);

            // Layer 3: Subtle Bloom-safe paw dust puff as rear paws dig into forest dirt
            int dustCount = (attackType == JackalAttackType.PredatorPounce || attackType == JackalAttackType.AlphaLeapingMaul) ? 6 : 4;
            EmitPawDustBurst(dustCount, IsAlpha && _isPhase2);

            // Layer 4: Brief Bloom-safe MaterialPropertyBlock eye glint
            TriggerEyeGlint(Mathf.Min(0.24f, _stateDuration * 0.72f));
        }

        private void UpdateTelegraph()
        {
            if (_target == null || IsTargetDead())
            {
                _visualRig?.SetTelegraphing(false);
                EnterPatrol();
                return;
            }

            float dt = Time.deltaTime;
            _stateTimer -= dt;
            float progress = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.01f, _stateDuration));

            // Track target softly during the first 55% of pounce wind-up, then lock direction for fair dodging.
            bool isCloseBite = _pendingAttack == JackalAttackType.QuickJawSnap ||
                               _pendingAttack == JackalAttackType.AlphaDoubleMaul;
            if (isCloseBite || progress < 0.55f)
            {
                _lungeDirection = GetDirectionToTarget();
            }

            _visualRig?.SetFacing(_lungeDirection);

            // Layer 1 weight-shift: subtle 0.22-0.30m backward coil step during wind-up!
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh && progress < 0.75f)
            {
                float totalCoilDist = isCloseBite ? 0.18f : 0.28f;
                float coilSpeed = totalCoilDist / Mathf.Max(0.12f, _stateDuration * 0.75f);
                _agent.Move(-_lungeDirection * (coilSpeed * dt));
            }

            if (_stateTimer <= 0f)
            {
                _visualRig?.SetTelegraphing(false);

                switch (_pendingAttack)
                {
                    case JackalAttackType.QuickJawSnap:
                        EnterQuickJawSnap();
                        break;
                    case JackalAttackType.AlphaDoubleMaul:
                        EnterDoubleMaul();
                        break;
                    default:
                        EnterPredatorPounce();
                        break;
                }
            }
        }

        // =====================================================================
        // State: QuickJawSnap (<= 2.2m Close Bite, Narrow Jaw Cone)
        // =====================================================================

        private void EnterQuickJawSnap()
        {
            _state = JackalState.QuickJawSnap;
            _stateDuration = 0.34f;
            _stateTimer = _stateDuration;
            _biteStepHitDealt = false;
            _biteSnapSfxPlayed = false;
            _lungeDirection = GetDirectionToTarget();
            _stretchWeight = 0.55f;

            _visualRig?.SetFacing(_lungeDirection);
            _visualRig?.TriggerAttackSwing();
        }

        private void UpdateQuickJawSnap()
        {
            float dt = Time.deltaTime;
            _stateTimer -= dt;
            float elapsed = _stateDuration - _stateTimer;

            // Crisp 0.85m forward lunge during the opening 0.16s
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh && elapsed < 0.16f)
            {
                float stepSpeed = (0.85f / 0.16f) * EffectiveSpeedMultiplier;
                MoveBoundedTowardTarget(_lungeDirection, stepSpeed * dt);
            }

            // Jaw closes at ~0.14s (aligned with Attack clip @ 1.45x)
            if (!_biteSnapSfxPlayed && elapsed >= 0.13f)
            {
                _biteSnapSfxPlayed = true;
                AudioManager.Instance?.PlayWolfBiteSnap(transform.position, IsAlpha);
            }

            if (!_biteStepHitDealt && elapsed >= 0.14f)
            {
                _biteStepHitDealt = true;
                TryDealJawConeHit(BaseAttackDamage, 1.32f * VisualScale, maxHalfAngleDeg: 55f, cameraShakeIntensity: 0.14f);
            }

            if (_stateTimer <= 0f)
            {
                EnterRecoilHop(shortCooldown: true);
            }
        }

        // =====================================================================
        // State: PredatorPounce (Curved Leap + EaseOutCubic + SkidRecovery)
        // =====================================================================

        private void EnterPredatorPounce()
        {
            _state = JackalState.PredatorPounce;
            bool isAlphaLeap = _pendingAttack == JackalAttackType.AlphaLeapingMaul;
            _stateDuration = isAlphaLeap ? 0.36f * PhaseSpeedScale : 0.32f;
            _stateTimer = _stateDuration;
            _pounceHasHit = false;
            _pounceSnapSfxPlayed = false;
            _pouncePrevEase = 0f;
            _pouncePrevLateral = 0f;
            _pounceCurveSign = _strafeSign >= 0f ? 1f : -1f;
            _stretchWeight = 1.0f;

            if (_lungeDirection.sqrMagnitude < 0.001f)
            {
                _lungeDirection = transform.forward;
            }

            float targetDist = _target != null
                ? HorizontalDistance(transform.position, _target.position)
                : 3.4f;
            float maxDist = isAlphaLeap ? 4.8f : 3.9f;
            _pounceTravelDistance = Mathf.Clamp(targetDist + 0.35f, 2.2f, maxDist);

            _visualRig?.SetFacing(_lungeDirection);
            _visualRig?.TriggerLunge();
            AudioManager.Instance?.PlayWolfPounceWhoosh(transform.position, IsAlpha);
            EmitPawDustBurst(5, IsAlpha && _isPhase2);
        }

        private void UpdatePredatorPounce()
        {
            bool isAlphaLeap = _pendingAttack == JackalAttackType.AlphaLeapingMaul;
            _stateTimer -= Time.deltaTime;
            float t = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.01f, _stateDuration));

            // EaseOutCubic: fast launch, natural mid-air deceleration (zero negative-base Pow!)
            float inv = Mathf.Clamp01(1f - t);
            float ease = 1f - (inv * inv * inv);
            float deltaForward = (ease - _pouncePrevEase) * _pounceTravelDistance * EffectiveSpeedMultiplier;
            _pouncePrevEase = ease;

            // Subtle natural curved approach arc (+/- 0.25m lateral arc along sine wave)
            float arcSin = Mathf.Clamp01(Mathf.Sin(t * Mathf.PI));
            float lateralNow = _pounceCurveSign * (isAlphaLeap ? 0.30f : 0.24f) * arcSin;
            float deltaLateral = lateralNow - _pouncePrevLateral;
            _pouncePrevLateral = lateralNow;

            // Parabolic leap height applied purely on the visual rig in LateUpdate so NavMesh stays grounded!
            _visualArcY = (isAlphaLeap ? 0.50f : 0.42f) * 4f * t * (1f - t);

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                Vector3 right = new Vector3(_lungeDirection.z, 0f, -_lungeDirection.x);
                MoveBoundedTowardTarget(_lungeDirection, deltaForward);
                if (Mathf.Abs(deltaLateral) > 0.0001f)
                {
                    _agent.Move(right * deltaLateral);
                }
            }

            if (!_pounceHasHit && t >= 0.22f)
            {
                int dmg = isAlphaLeap
                    ? 24
                    : Mathf.Max(16, Mathf.RoundToInt(BaseAttackDamage * 1.33f));
                float shake = isAlphaLeap ? 0.28f : 0.16f;
                if (TryDealJawConeHit(dmg, lungeHitRadius * VisualScale, maxHalfAngleDeg: 68f, cameraShakeIntensity: shake))
                {
                    _pounceHasHit = true;
                    if (!_pounceSnapSfxPlayed)
                    {
                        _pounceSnapSfxPlayed = true;
                        AudioManager.Instance?.PlayWolfBiteSnap(transform.position, IsAlpha);
                    }
                }
            }

            if (!_pounceSnapSfxPlayed && t >= 0.62f)
            {
                _pounceSnapSfxPlayed = true;
                AudioManager.Instance?.PlayWolfBiteSnap(transform.position, IsAlpha);
            }

            if (_stateTimer <= 0f)
            {
                _visualArcY = 0f;
                if (_pounceHasHit)
                {
                    EnterRecoilHop(shortCooldown: false);
                }
                else
                {
                    // Player dodged the leap -> overshoot skid recovery punish window (0.36s)!
                    EnterSkidRecovery();
                }
            }
        }

        // =====================================================================
        // State: SkidRecovery (0.36s Overshoot Braking Window When Alp Dodges)
        // =====================================================================

        private void EnterSkidRecovery()
        {
            _state = JackalState.SkidRecovery;
            _stateDuration = 0.36f * PhaseSpeedScale;
            _stateTimer = _stateDuration;
            _visualArcY = 0f;
            JackalPackCoordinator.ReleaseAttackToken(this);

            TriggerWolfLand();
            EmitPawDustBurst(6, IsAlpha && _isPhase2);
            AudioManager.Instance?.PlayWolfPawFootstep(transform.position, IsAlpha, isSkid: true);
        }

        private void UpdateSkidRecovery()
        {
            float dt = Time.deltaTime;
            _stateTimer -= dt;
            float t = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.01f, _stateDuration));

            // Smooth decelerating 0.65m overshoot skid along leap momentum
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                float skidSpeed = (0.65f * 2f * Mathf.Clamp01(1f - t)) / Mathf.Max(0.1f, _stateDuration);
                MoveBoundedTowardTarget(_lungeDirection, skidSpeed * EffectiveSpeedMultiplier * dt);
            }

            if (_stateTimer <= 0f)
            {
                _attackCooldownTimer = IsAlpha
                    ? UnityEngine.Random.Range(0.75f, 1.10f) * PhaseSpeedScale
                    : UnityEngine.Random.Range(1.05f, 1.55f);

                if (_target != null && !IsTargetDead() && HorizontalDistance(transform.position, _target.position) < 2.3f && !IsAlpha)
                {
                    EnterRecoilHop(shortCooldown: true);
                }
                else
                {
                    EnterStalkOrbit();
                }
            }
        }

        // =====================================================================
        // State: Alpha DoubleMaul (Left-Right Curved Double Bite)
        // =====================================================================

        private void EnterDoubleMaul()
        {
            _state = JackalState.DoubleMaul;
            _doubleMaulStep = 0;
            _subActionTimer = 0.30f * PhaseSpeedScale;
            _biteStepHitDealt = false;
            _biteSnapSfxPlayed = false;
            _lungeDirection = GetDirectionToTarget();
            _stretchWeight = 0.65f;

            _visualRig?.SetFacing(_lungeDirection);
            _visualRig?.TriggerAttackSwing();
        }

        private void UpdateDoubleMaul()
        {
            float dt = Time.deltaTime;
            _subActionTimer -= dt;

            if (_doubleMaulStep == 0)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh && _subActionTimer > 0.12f)
                {
                    Vector3 leftCurve = (_lungeDirection - new Vector3(_lungeDirection.z, 0f, -_lungeDirection.x) * 0.25f).normalized;
                    MoveBoundedTowardTarget(leftCurve, 4.8f * EffectiveSpeedMultiplier * dt);
                }

                if (!_biteSnapSfxPlayed && _subActionTimer <= 0.18f)
                {
                    _biteSnapSfxPlayed = true;
                    AudioManager.Instance?.PlayWolfBiteSnap(transform.position, true);
                }

                if (!_biteStepHitDealt && _subActionTimer <= 0.17f)
                {
                    _biteStepHitDealt = true;
                    TryDealJawConeHit(16, 1.55f * VisualScale, maxHalfAngleDeg: 65f, cameraShakeIntensity: 0.20f);
                }

                if (_subActionTimer <= 0f)
                {
                    // Second deeper right-curved bite re-aimed at Alp!
                    _doubleMaulStep = 1;
                    _subActionTimer = 0.32f * PhaseSpeedScale;
                    _biteStepHitDealt = false;
                    _biteSnapSfxPlayed = false;
                    _lungeDirection = GetDirectionToTarget();
                    _stretchWeight = 0.75f;
                    _visualRig?.SetFacing(_lungeDirection);
                    _visualRig?.TriggerAttackSwing();
                }
            }
            else
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh && _subActionTimer > 0.14f)
                {
                    Vector3 rightCurve = (_lungeDirection + new Vector3(_lungeDirection.z, 0f, -_lungeDirection.x) * 0.25f).normalized;
                    MoveBoundedTowardTarget(rightCurve, 6.0f * EffectiveSpeedMultiplier * dt);
                }

                if (!_biteSnapSfxPlayed && _subActionTimer <= 0.19f)
                {
                    _biteSnapSfxPlayed = true;
                    AudioManager.Instance?.PlayWolfBiteSnap(transform.position, true);
                }

                if (!_biteStepHitDealt && _subActionTimer <= 0.18f)
                {
                    _biteStepHitDealt = true;
                    TryDealJawConeHit(18, 1.65f * VisualScale, maxHalfAngleDeg: 68f, cameraShakeIntensity: 0.26f);
                }

                if (_subActionTimer <= 0f)
                {
                    EnterRecoilHop(shortCooldown: false);
                }
            }
        }

        // =====================================================================
        // State: RecoilHop (Hit-and-Run Spring Back & Pack Relay)
        // =====================================================================

        private void EnterRecoilHop(bool shortCooldown)
        {
            _state = JackalState.RecoilHop;
            _stateDuration = 0.30f * PhaseSpeedScale;
            _stateTimer = _stateDuration;
            _visualArcY = 0f;
            JackalPackCoordinator.ReleaseAttackToken(this);
            ResetStuckWatchdog();

            _attackCooldownTimer = IsAlpha
                ? UnityEngine.Random.Range(0.70f, 1.05f) * PhaseSpeedScale
                : (shortCooldown ? UnityEngine.Random.Range(0.85f, 1.25f) : UnityEngine.Random.Range(1.10f, 1.65f));

            Vector3 awayFromPlayer = _target != null
                ? (transform.position - _target.position)
                : -transform.forward;
            awayFromPlayer.y = 0f;
            if (awayFromPlayer.sqrMagnitude < 0.001f)
            {
                awayFromPlayer = -transform.forward;
            }

            awayFromPlayer.Normalize();
            Vector3 lateral = new Vector3(awayFromPlayer.z, 0f, -awayFromPlayer.x) * (_strafeSign * 0.42f);
            _recoilDir = (awayFromPlayer + lateral).normalized;
            _recoilDistance = IsAlpha ? 1.55f : UnityEngine.Random.Range(1.45f, 1.85f);

            if (_target != null)
            {
                // Rotate to a new sector so a packmate can step into the opening.
                JackalPackCoordinator.ReserveFlankSlot(this, _target, StalkRingDistance, forceNewSlot: true);
            }

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }

            TriggerWolfLand();
            AudioManager.Instance?.PlayWolfPounceWhoosh(transform.position, IsAlpha);
            EmitPawDustBurst(4, IsAlpha && _isPhase2);
        }

        private void UpdateRecoilHop()
        {
            if (_target == null || IsTargetDead())
            {
                _visualArcY = 0f;
                EnterPatrol();
                return;
            }

            if (IsAlpha && _pendingPhase2Howl)
            {
                _visualArcY = 0f;
                EnterAlphaCommandHowl();
                return;
            }

            float dt = Time.deltaTime;
            _stateTimer -= dt;
            float t = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.01f, _stateDuration));

            // Keep eyes locked on Alp while hopping backward-diagonally
            FaceTarget();
            _visualArcY = 0.22f * 4f * t * (1f - t);

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                float hopSpeed = (_recoilDistance / Mathf.Max(0.1f, _stateDuration)) * Mathf.Lerp(1.35f, 0.55f, t);
                _agent.Move(_recoilDir * (hopSpeed * EffectiveSpeedMultiplier * dt));
            }

            if (_stateTimer <= 0f)
            {
                _visualArcY = 0f;
                float distToTarget = HorizontalDistance(transform.position, _target.position);
                if (distToTarget <= StalkRingDistance + 2.0f)
                {
                    EnterStalkOrbit();
                }
                else
                {
                    EnterFlankApproach(forceNewSlot: false);
                }
            }
        }

        // =====================================================================
        // Alpha Boss: AlphaCommandHowl + Phase 2 AlphaGroundSlam (ZERO Red Ring!)
        // =====================================================================

        private void EnterAlphaCommandHowl()
        {
            _state = JackalState.AlphaCommandHowl;
            bool isPhase2Burst = _pendingPhase2Howl;
            _pendingPhase2Howl = false;
            _commandHowlCooldownTimer = bossCommandHowlCooldown;
            _stateDuration = 0.85f * PhaseSpeedScale;
            _stateTimer = _stateDuration;
            _alphaHowlTriggeredBuff = false;
            _visualArcY = 0f;

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }

            _visualRig?.SetTelegraphing(false);
            // Use Idle_2 body base + LateUpdate skyward Neck/Head tilt (-38 deg)!
            SetPatrolVariant(1);
            FaceTarget();
            TriggerEyeGlint(0.55f);
            AudioManager.Instance?.PlayAlphaHowlCommand(transform.position, true);

            // First Phase 2 Command Howl summons 2 reinforcement Normal Jackals cleanly on NavMesh!
            if ((isPhase2Burst || _isPhase2) && !_hasSummonedReinforcements)
            {
                _hasSummonedReinforcements = true;
                SpawnBossReinforcements(2);
            }
        }

        private void UpdateAlphaCommandHowl()
        {
            FaceTarget();
            _stateTimer -= Time.deltaTime;
            float progress = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.01f, _stateDuration));

            if (!_alphaHowlTriggeredBuff && progress >= 0.35f)
            {
                _alphaHowlTriggeredBuff = true;
                JackalPackCoordinator.BroadcastAlphaCommandBuff(
                    transform.position,
                    radius: 22f,
                    duration: 6.0f,
                    speedMultiplier: 1.15f,
                    target: _target,
                    alphaSource: this);
            }

            if (_stateTimer <= 0f)
            {
                SetPatrolVariant(0);

                // In Phase 2 (<= 50% HP), chain directly into natural AlphaGroundSlam!
                if (_isPhase2 && _target != null && !IsTargetDead())
                {
                    EnterAlphaGroundSlam();
                }
                else
                {
                    EnterStalkOrbit();
                }
            }
        }

        private void EnterAlphaGroundSlam()
        {
            _state = JackalState.AlphaGroundSlam;
            _stateDuration = Mathf.Max(0.55f, bossShockwaveTelegraph) * PhaseSpeedScale;
            _stateTimer = _stateDuration;
            _alphaSlamReleased = false;
            _alphaGatherDustTimer = 0f;
            _visualArcY = 0f;
            SetPatrolVariant(0);

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }

            FaceTarget();
            _visualRig?.SetTelegraphing(true);
            TriggerEyeGlint(0.42f);
            AudioManager.Instance?.PlayWolfSnarlTelegraph(transform.position, true);
            EmitPawDustBurst(7, useEmberTint: true);
        }

        private void UpdateAlphaGroundSlam()
        {
            FaceTarget();
            float dt = Time.deltaTime;
            _stateTimer -= dt;

            if (!_alphaSlamReleased)
            {
                // Natural wind-up: swirling dust/earth puffs around Alpha's paws instead of a red arcade circle
                _alphaGatherDustTimer -= dt;
                if (_alphaGatherDustTimer <= 0f)
                {
                    _alphaGatherDustTimer = 0.14f;
                    EmitPawDustBurst(4, useEmberTint: true);
                }

                if (_stateTimer <= 0f)
                {
                    _alphaSlamReleased = true;
                    ExecuteAlphaGroundSlamImpact();
                    _stateTimer = 0.38f * PhaseSpeedScale;
                }
            }
            else if (_stateTimer <= 0f)
            {
                _visualRig?.SetTelegraphing(false);
                EnterRecoilHop(shortCooldown: false);
            }
        }

        private void ExecuteAlphaGroundSlamImpact()
        {
            _visualRig?.SetTelegraphing(false);
            // Trigger Jump_ToIdle heavy front-paw slam clip!
            TriggerWolfSlam();
            EmitAlphaGroundSlamBurst();

            AudioManager.Instance?.PlayBossShockwave(transform.position);
            CameraFollow3D.Instance?.Shake(0.36f, 0.22f);

            if (_target != null && !IsTargetDead())
            {
                float dist = HorizontalDistance(transform.position, _target.position);
                if (dist <= bossShockwaveRadius)
                {
                    IDamageable damageable = _target.GetComponentInParent<IDamageable>();
                    if (damageable != null)
                    {
                        Vector3 pushDir = _target.position - transform.position;
                        pushDir.y = 0f;
                        if (pushDir.sqrMagnitude < 0.001f)
                        {
                            pushDir = transform.forward;
                        }

                        damageable.TakeDamage(bossShockwaveDamage, pushDir.normalized, gameObject);
                    }
                }
            }
        }

        private void SpawnBossReinforcements(int count)
        {
            if (reinforcementPrefab == null)
            {
                return;
            }

            float baseAngle = UnityEngine.Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                float angleRad = (baseAngle + i * (360f / count) + UnityEngine.Random.Range(-20f, 20f)) * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(angleRad), 0f, Mathf.Sin(angleRad)) * UnityEngine.Random.Range(5.2f, 7.2f);
                Vector3 candidate = transform.position + offset;

                Vector3 spawnPos = transform.position + offset.normalized * 2.5f;
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 4.0f, NavMesh.AllAreas))
                {
                    spawnPos = hit.position;
                }
                else if (NavMesh.SamplePosition(transform.position, out NavMeshHit fallbackHit, 3.0f, NavMesh.AllAreas))
                {
                    spawnPos = fallbackHit.position;
                }

                GameObject spawned = Instantiate(reinforcementPrefab, spawnPos, Quaternion.identity);
                JackalAI spawnedAI = spawned.GetComponent<JackalAI>();
                if (spawnedAI != null && _target != null)
                {
                    spawnedAI.ReceivePackAlert(_target);
                }
            }
        }

        // =====================================================================
        // Damage, Directional Hit Reactions (HitSide L/R), Stagger & Death
        // =====================================================================

        private void UpdateStagger()
        {
            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
            {
                if (IsAlpha && _pendingPhase2Howl)
                {
                    EnterAlphaCommandHowl();
                    return;
                }

                if (_target != null && !IsTargetDead())
                {
                    float dist = HorizontalDistance(transform.position, _target.position);
                    // Hit-and-run: after heavy combo pressure or when cornered up close, spring back into the pack ring!
                    if (!IsAlpha && (dist < 2.2f || _recentHitCount >= 2 || _lastHitWasHeavy))
                    {
                        _recentHitCount = 0;
                        _lastHitWasHeavy = false;
                        EnterRecoilHop(shortCooldown: true);
                    }
                    else
                    {
                        EnterStalkOrbit();
                    }
                }
                else
                {
                    EnterPatrol();
                }
            }
        }

        private void HandleDamaged(int amount, Vector3 hitDirection, GameObject source)
        {
            if (IsDead)
            {
                return;
            }

            AudioManager.Instance?.PlayWolfHitYelp(transform.position, IsAlpha);

            if (_target == null)
            {
                ResolveTarget();
            }

            if (!_hasAlertedPack && _target != null)
            {
                _hasAlertedPack = true;
                JackalPackCoordinator.AlertNearby(transform.position, packAlertRadius, _target, this);
            }

            // Track heavy combo pressure so pack wolves recoil-hop out instead of face-tanking 3 hits.
            _recentHitCount++;
            _recentHitWindowTimer = 1.15f;
            if (amount >= 30)
            {
                _lastHitWasHeavy = true;
            }

            // Trigger Alpha Boss Phase 2 at <= 50% HP!
            if (IsAlpha && !_isPhase2 && _health != null && _health.NormalizedHealth <= 0.5f)
            {
                _isPhase2 = true;
                _pendingPhase2Howl = true;
                GameManager.Instance?.ShowToast("Kara Çakal öfkelendi — Sürü çağrısı!");
            }

            Vector3 knockDir = hitDirection;
            knockDir.y = 0f;
            if (knockDir.sqrMagnitude > 0.001f && _agent != null && _agent.enabled && _agent.isOnNavMesh && !_isTraversingOffMeshLink)
            {
                float knockAmount = IsAlpha ? 0.16f : 0.42f;
                _agent.Move(knockDir.normalized * knockAmount);
            }

            // Alpha resists stagger during active heavy attacks / command howl / ground slam.
            if (_isTraversingOffMeshLink ||
                (IsAlpha && (_state == JackalState.PredatorPounce ||
                             _state == JackalState.DoubleMaul ||
                             _state == JackalState.AlphaCommandHowl ||
                             _state == JackalState.AlphaGroundSlam)))
            {
                return;
            }

            // Compute directional HitSide (< 0 = Idle_HitReact_Left, >= 0 = Idle_HitReact_Right)
            Vector3 visualForward = _visualRig != null && _visualRig.CurrentFacingWorld.sqrMagnitude > 0.001f
                ? _visualRig.CurrentFacingWorld
                : transform.forward;
            Vector3 visualRight = new Vector3(visualForward.z, 0f, -visualForward.x);
            float hitSide = knockDir.sqrMagnitude > 0.001f
                ? Vector3.Dot(knockDir.normalized, visualRight)
                : (UnityEngine.Random.value < 0.5f ? -1f : 1f);
            SetWolfHitSide(hitSide);

            JackalPackCoordinator.ReleaseAttackToken(this);
            _visualArcY = 0f;
            SetPatrolVariant(0);
            _visualRig?.SetTelegraphing(false);
            _visualRig?.TriggerHitReact();

            _state = JackalState.Stagger;
            _stateTimer = IsAlpha ? staggerDuration * 0.55f : staggerDuration;
            JackalPackCoordinator.NotifyCombatStateChanged();

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
        }

        private void HandleDied()
        {
            if (_state == JackalState.Dead)
            {
                return;
            }

            _state = JackalState.Dead;
            _visualArcY = 0f;
            _delayedFollowerGrowlTimer = 0f;
            ClearEyeGlint();
            JackalPackCoordinator.ReleaseFlankSlot(this);
            JackalPackCoordinator.ReleaseAttackToken(this);
            JackalPackCoordinator.NotifyCombatStateChanged();

            if (_offMeshLinkRoutine != null)
            {
                StopCoroutine(_offMeshLinkRoutine);
                _offMeshLinkRoutine = null;
                _isTraversingOffMeshLink = false;

                if (NavMesh.SamplePosition(transform.position, out NavMeshHit groundHit, 3.0f, NavMesh.AllAreas))
                {
                    transform.position = groundHit.position;
                }
            }

            SetPatrolVariant(0);
            _visualRig?.SetTelegraphing(false);
            _visualRig?.SetMoveSpeed(0f);
            _visualRig?.TriggerDeath();

            if (_agent != null && _agent.enabled)
            {
                if (_agent.isOnNavMesh)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }

                _agent.enabled = false;
            }

            if (_colliders != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null)
                    {
                        _colliders[i].enabled = false;
                    }
                }
            }

            AudioManager.Instance?.PlayWolfDeathWhimper(transform.position, IsAlpha);
            GameManager.Instance?.NotifyJackalDefeated(IsAlpha);
            SpawnLootDrops();
            StartCoroutine(DeathCleanupRoutine());
        }

        // =====================================================================
        // Procedural Additive Rig Pose, Turn Banking, Howl Tilt & Eye Glint
        // =====================================================================

        private void UpdateProceduralRigPose(float dt)
        {
            if (!_hasPoseTarget || _poseTarget == null)
            {
                return;
            }

            float targetCoil = 0f;
            if (!IsDead)
            {
                if (_state == JackalState.Telegraph)
                {
                    targetCoil = (_pendingAttack == JackalAttackType.QuickJawSnap) ? 0.65f : 1.0f;
                }
                else if (_state == JackalState.AlphaGroundSlam && !_alphaSlamReleased)
                {
                    targetCoil = 1.15f;
                }
                else if (_state == JackalState.FeintStep)
                {
                    targetCoil = 0.40f;
                }
            }

            float targetHowl = (!IsDead && (_state == JackalState.AlphaCommandHowl || _state == JackalState.Alert))
                ? (_state == JackalState.AlphaCommandHowl ? 1.0f : 0.35f)
                : 0f;

            float blend = 1f - Mathf.Exp(-14f * dt);
            _coilWeight = Mathf.Lerp(_coilWeight, targetCoil, blend);
            _stretchWeight = Mathf.Lerp(_stretchWeight, 0f, 1f - Mathf.Exp(-10f * dt));
            _howlHeadWeight = Mathf.Lerp(_howlHeadWeight, targetHowl, 1f - Mathf.Exp(-10f * dt));

            // Turn banking (+/- 10 deg Z roll) during StalkOrbit & FlankApproach
            float targetBank = 0f;
            if (!IsDead && (_state == JackalState.StalkOrbit || _state == JackalState.FlankApproach))
            {
                Vector3 currentFacing = _visualRig != null ? _visualRig.CurrentFacingWorld : transform.forward;
                currentFacing.y = 0f;
                if (currentFacing.sqrMagnitude > 0.001f && _lastFacingForBank.sqrMagnitude > 0.001f && dt > 0.0001f)
                {
                    float signedYaw = Vector3.SignedAngle(_lastFacingForBank, currentFacing.normalized, Vector3.up);
                    float yawRate = signedYaw / dt;
                    targetBank = Mathf.Clamp(-yawRate * 0.045f, -10f, 10f);
                }

                if (currentFacing.sqrMagnitude > 0.001f)
                {
                    _lastFacingForBank = currentFacing.normalized;
                }
            }
            _turnBankAngle = Mathf.Lerp(_turnBankAngle, targetBank, 1f - Mathf.Exp(-9f * dt));

            if (IsDead)
            {
                _poseTarget.localPosition = Vector3.Lerp(_poseTarget.localPosition, _poseRestLocalPos, blend);
                _poseTarget.localRotation = Quaternion.Slerp(_poseTarget.localRotation, _poseRestLocalRot, blend);
                _poseTarget.localScale = Vector3.Lerp(_poseTarget.localScale, _poseRestLocalScale, blend);
                return;
            }

            // Layer 1 squash/stretch & haunch coil offset (never fights NavMesh or CharacterVisualRig yaw!)
            float coilClamped = Mathf.Clamp(_coilWeight, 0f, 1.2f);
            float stretchClamped = Mathf.Clamp01(_stretchWeight);

            float scaleX = 1f + 0.06f * coilClamped - 0.06f * stretchClamped + 0.04f * _howlHeadWeight;
            float scaleY = 1f - 0.18f * coilClamped + 0.08f * stretchClamped + 0.05f * _howlHeadWeight;
            float scaleZ = 1f + 0.09f * coilClamped + 0.12f * stretchClamped;

            Vector3 localPos = _poseRestLocalPos;
            localPos.z -= 0.20f * coilClamped;
            localPos.y += _visualArcY;

            float pitchDeg = 10f * coilClamped - 8f * stretchClamped - 6f * _howlHeadWeight;
            Quaternion additiveRot = Quaternion.Euler(pitchDeg, 0f, _turnBankAngle);

            _poseTarget.localPosition = localPos;
            _poseTarget.localRotation = _poseRestLocalRot * additiveRot;
            _poseTarget.localScale = new Vector3(
                _poseRestLocalScale.x * scaleX,
                _poseRestLocalScale.y * scaleY,
                _poseRestLocalScale.z * scaleZ);

            // Skyward neck/head additive bone tilt during AlphaCommandHowl (runs post-Animator in LateUpdate!)
            if (_howlHeadWeight > 0.01f)
            {
                if (_neckBone != null)
                {
                    _neckBone.localRotation *= Quaternion.Euler(-22f * _howlHeadWeight, 0f, 0f);
                }

                if (_headBone != null)
                {
                    _headBone.localRotation *= Quaternion.Euler(-16f * _howlHeadWeight, 0f, 0f);
                }
            }
        }

        private void TriggerEyeGlint(float duration)
        {
            if (_eyeSlots.Count == 0)
            {
                return;
            }

            _eyeGlintDuration = Mathf.Max(0.10f, duration);
            _eyeGlintTimer = _eyeGlintDuration;
            _eyeGlintActive = true;
        }

        private void UpdateEyeGlint(float dt)
        {
            if (!_eyeGlintActive)
            {
                return;
            }

            _eyeGlintTimer -= dt;
            if (_eyeGlintTimer <= 0f || IsDead)
            {
                ClearEyeGlint();
                return;
            }

            float t = 1f - Mathf.Clamp01(_eyeGlintTimer / Mathf.Max(0.01f, _eyeGlintDuration));
            // Guardrail #3: always Clamp01(Sin) and strictly RGB <= 0.65
            float pulse = Mathf.Clamp01(Mathf.Sin(t * Mathf.PI));

            Color baseEye = IsAlpha
                ? new Color(0.45f, 0.09f, 0.06f, 1f)
                : new Color(0.32f, 0.22f, 0.06f, 1f);
            Color peakEye = IsAlpha
                ? new Color(0.65f, 0.16f, 0.10f, 1f)
                : new Color(0.64f, 0.44f, 0.12f, 1f);

            Color glintColor = Color.Lerp(baseEye, peakEye, pulse);
            glintColor.r = Mathf.Clamp(glintColor.r, 0f, MaxSafeBloomRgb);
            glintColor.g = Mathf.Clamp(glintColor.g, 0f, MaxSafeBloomRgb);
            glintColor.b = Mathf.Clamp(glintColor.b, 0f, MaxSafeBloomRgb);
            glintColor.a = 1f;

            for (int i = 0; i < _eyeSlots.Count; i++)
            {
                EyeMaterialSlot slot = _eyeSlots[i];
                if (slot.Renderer == null)
                {
                    continue;
                }

                slot.Renderer.GetPropertyBlock(_eyeGlintMpb, slot.MaterialIndex);
                _eyeGlintMpb.SetColor(EmissionColorId, glintColor);
                _eyeGlintMpb.SetColor(BaseColorId, glintColor);
                slot.Renderer.SetPropertyBlock(_eyeGlintMpb, slot.MaterialIndex);
            }
        }

        private void ClearEyeGlint()
        {
            if (!_eyeGlintActive)
            {
                return;
            }

            _eyeGlintActive = false;
            _eyeGlintTimer = 0f;

            for (int i = 0; i < _eyeSlots.Count; i++)
            {
                EyeMaterialSlot slot = _eyeSlots[i];
                if (slot.Renderer != null)
                {
                    slot.Renderer.SetPropertyBlock(null, slot.MaterialIndex);
                }
            }
        }

        // =====================================================================
        // Natural Bloom-Safe VFX (Paw Dust + Alpha Ground Slam Earth/Stone Burst)
        // =====================================================================

        private void CreateNaturalVfxSystems()
        {
            Material dustMat = GetOrCreateDustMaterial();

            // Layer 3: Rear-paw dirt/dust puff
            GameObject dustGo = new GameObject("WolfPawDustVFX");
            dustGo.transform.SetParent(transform, false);
            dustGo.transform.localPosition = new Vector3(0f, 0.06f, -0.18f);
            _pawDustPs = dustGo.AddComponent<ParticleSystem>();
            ConfigureBaseParticleSystem(_pawDustPs, dustMat, maxParticles: 24);

            var main = _pawDustPs.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.42f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.42f);
            main.gravityModifier = 0.25f;
            main.startColor = new Color(0.38f, 0.36f, 0.32f, 0.35f);

            var shape = _pawDustPs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 42f;
            shape.radius = 0.22f;
            shape.rotation = new Vector3(-72f, 0f, 0f);

            var sizeOverLife = _pawDustPs.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.55f),
                new Keyframe(0.4f, 1.0f),
                new Keyframe(1f, 0.15f)));

            var colOverLife = _pawDustPs.colorOverLifetime;
            colOverLife.enabled = true;
            Color safeGradTint = new Color(MaxSafeBloomRgb, MaxSafeBloomRgb, MaxSafeBloomRgb, 1f);
            Gradient fadeGrad = new Gradient();
            fadeGrad.SetKeys(
                new[] { new GradientColorKey(safeGradTint, 0f), new GradientColorKey(safeGradTint, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = fadeGrad;

            if (!IsAlpha)
            {
                return;
            }

            // Alpha Phase 2 Ground Slam: natural radial dust/mist shockwave (ZERO red arcade circle!)
            GameObject slamDustGo = new GameObject("AlphaGroundSlamDustVFX");
            slamDustGo.transform.SetParent(transform, false);
            slamDustGo.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            _alphaSlamDustPs = slamDustGo.AddComponent<ParticleSystem>();
            ConfigureBaseParticleSystem(_alphaSlamDustPs, dustMat, maxParticles: 48);

            var slamMain = _alphaSlamDustPs.main;
            slamMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.72f);
            slamMain.startSpeed = new ParticleSystem.MinMaxCurve(4.2f, 7.6f);
            slamMain.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            slamMain.gravityModifier = 0.08f;
            // Strictly Bloom-safe earthy mist/ash tint (RGB <= 0.58, alpha <= 0.40)
            slamMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.44f, 0.40f, 0.36f, 0.36f),
                new Color(0.56f, 0.24f, 0.16f, 0.40f));

            var slamShape = _alphaSlamDustPs.shape;
            slamShape.enabled = true;
            slamShape.shapeType = ParticleSystemShapeType.Circle;
            slamShape.radius = 0.55f;
            slamShape.rotation = new Vector3(90f, 0f, 0f);

            var slamDrag = _alphaSlamDustPs.limitVelocityOverLifetime;
            slamDrag.enabled = true;
            slamDrag.dampen = 0.18f;
            slamDrag.limit = 1.6f;

            var slamCol = _alphaSlamDustPs.colorOverLifetime;
            slamCol.enabled = true;
            slamCol.color = fadeGrad;

            // Alpha Phase 2 Ground Slam: flying dark earth/stone debris chips
            GameObject slamStoneGo = new GameObject("AlphaGroundSlamStoneVFX");
            slamStoneGo.transform.SetParent(transform, false);
            slamStoneGo.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            _alphaSlamStonePs = slamStoneGo.AddComponent<ParticleSystem>();
            ConfigureBaseParticleSystem(_alphaSlamStonePs, GetOrCreateStoneChipMaterial(), maxParticles: 24);

            var stoneMain = _alphaSlamStonePs.main;
            stoneMain.startLifetime = new ParticleSystem.MinMaxCurve(0.38f, 0.62f);
            stoneMain.startSpeed = new ParticleSystem.MinMaxCurve(2.8f, 5.4f);
            stoneMain.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.18f);
            stoneMain.gravityModifier = 1.45f;
            stoneMain.startColor = new Color(0.32f, 0.28f, 0.25f, 0.42f);

            var stoneShape = _alphaSlamStonePs.shape;
            stoneShape.enabled = true;
            stoneShape.shapeType = ParticleSystemShapeType.Hemisphere;
            stoneShape.radius = 0.65f;
        }

        private void ConfigureBaseParticleSystem(ParticleSystem ps, Material mat, int maxParticles)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;

            var emission = ps.emission;
            emission.enabled = false;

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = mat;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
        }

        private void EmitPawDustBurst(int count, bool useEmberTint)
        {
            if (_pawDustPs == null || count <= 0)
            {
                return;
            }

            // Align rear-paw dust behind active wolf facing rather than static world -Z
            Vector3 facing = _lungeDirection.sqrMagnitude > 0.01f
                ? _lungeDirection.normalized
                : (_target != null ? (_target.position - transform.position) : transform.forward);
            facing.y = 0f;
            if (facing.sqrMagnitude > 0.001f)
            {
                facing.Normalize();
                _pawDustPs.transform.position = transform.position - facing * 0.22f + Vector3.up * 0.06f;
                _pawDustPs.transform.rotation = Quaternion.LookRotation(facing, Vector3.up);
            }

            // Strictly Bloom-safe Guardrail #3 colors (RGB <= 0.64, alpha <= 0.42)
            var main = _pawDustPs.main;
            main.startColor = useEmberTint
                ? new Color(0.62f, 0.25f, 0.16f, 0.42f)
                : new Color(0.56f, 0.53f, 0.48f, 0.40f);
            _pawDustPs.Emit(count);
        }

        private void EmitAlphaGroundSlamBurst()
        {
            if (_alphaSlamDustPs != null)
            {
                _alphaSlamDustPs.Emit(28);
            }

            if (_alphaSlamStonePs != null)
            {
                _alphaSlamStonePs.Emit(14);
            }
        }

        private Material GetOrCreateDustMaterial()
        {
            if (_sharedDustParticleMat != null)
            {
                if (softGlowParticleTexture != null && _sharedDustParticleMat.HasProperty("_BaseMap") &&
                    _sharedDustParticleMat.GetTexture("_BaseMap") != softGlowParticleTexture)
                {
                    _sharedDustParticleMat.SetTexture("_BaseMap", softGlowParticleTexture);
                    if (_sharedDustParticleMat.HasProperty("_MainTex"))
                    {
                        _sharedDustParticleMat.SetTexture("_MainTex", softGlowParticleTexture);
                    }
                }

                return _sharedDustParticleMat;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Sprites/Default");
            _sharedDustParticleMat = new Material(shader) { name = "Mat_WolfPawDust_Runtime" };

            Texture2D tex = softGlowParticleTexture != null ? softGlowParticleTexture : GetOrCreateSoftCircleTexture();
            if (tex != null)
            {
                if (_sharedDustParticleMat.HasProperty("_BaseMap"))
                {
                    _sharedDustParticleMat.SetTexture("_BaseMap", tex);
                }

                if (_sharedDustParticleMat.HasProperty("_MainTex"))
                {
                    _sharedDustParticleMat.SetTexture("_MainTex", tex);
                }
            }

            if (_sharedDustParticleMat.HasProperty("_Surface"))
            {
                _sharedDustParticleMat.SetFloat("_Surface", 1f); // Transparent
            }

            if (_sharedDustParticleMat.HasProperty("_Blend"))
            {
                _sharedDustParticleMat.SetFloat("_Blend", 0f); // Alpha blend
            }

            if (_sharedDustParticleMat.HasProperty("_BaseColor"))
            {
                _sharedDustParticleMat.SetColor("_BaseColor", new Color(0.62f, 0.62f, 0.62f, MaxSafeParticleAlpha));
            }

            _sharedDustParticleMat.renderQueue = (int)RenderQueue.Transparent;
            return _sharedDustParticleMat;
        }

        private Material GetOrCreateStoneChipMaterial()
        {
            if (_sharedStoneChipMat != null)
            {
                return _sharedStoneChipMat;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Sprites/Default");
            _sharedStoneChipMat = new Material(shader) { name = "Mat_WolfSlamStone_Runtime" };

            Texture2D tex = softGlowParticleTexture != null ? softGlowParticleTexture : GetOrCreateSoftCircleTexture();
            if (tex != null && _sharedStoneChipMat.HasProperty("_BaseMap"))
            {
                _sharedStoneChipMat.SetTexture("_BaseMap", tex);
            }

            if (_sharedStoneChipMat.HasProperty("_Surface"))
            {
                _sharedStoneChipMat.SetFloat("_Surface", 1f);
            }

            if (_sharedStoneChipMat.HasProperty("_BaseColor"))
            {
                _sharedStoneChipMat.SetColor("_BaseColor", new Color(0.45f, 0.42f, 0.38f, MaxSafeParticleAlpha));
            }

            _sharedStoneChipMat.renderQueue = (int)RenderQueue.Transparent;
            return _sharedStoneChipMat;
        }

        private static Texture2D GetOrCreateSoftCircleTexture()
        {
            if (_fallbackSoftCircleTex != null)
            {
                return _fallbackSoftCircleTex;
            }

            const int size = 32;
            _fallbackSoftCircleTex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "Tex_WolfDustFallback",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - dist);
                    a = a * a;
                    _fallbackSoftCircleTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            _fallbackSoftCircleTex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return _fallbackSoftCircleTex;
        }

        // =====================================================================
        // Rig Discovery & Safe Direct Animator Parameter Helpers
        // =====================================================================

        private void DisableLegacyArcadeMarkers()
        {
            // Null-safe cleanup for pre-rebuild prefabs/scenes that still contain legacy arcade children.
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child == null)
                {
                    continue;
                }

                string n = child.name;
                if (string.Equals(n, "AlertMarker", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, "TelegraphVisual", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, "BossShockwaveRing", StringComparison.OrdinalIgnoreCase))
                {
                    child.gameObject.SetActive(false);
                }
            }
        }

        private void CachePoseAndEyeTargets()
        {
            _eyeSlots.Clear();
            Transform searchRoot = null;

            if (_visualRig != null && _visualRig.placeholder3DRoot != null)
            {
                Transform placeholder = _visualRig.placeholder3DRoot.transform;
                Transform wolfModel = placeholder.Find("WolfModel");
                _poseTarget = wolfModel != null ? wolfModel : placeholder;
                searchRoot = placeholder;
            }
            else
            {
                _poseTarget = transform.Find("VisualRoot");
                searchRoot = _poseTarget != null ? _poseTarget : transform;
            }

            if (_poseTarget != null)
            {
                _poseRestLocalPos = _poseTarget.localPosition;
                _poseRestLocalRot = _poseTarget.localRotation;
                _poseRestLocalScale = _poseTarget.localScale;
                _hasPoseTarget = true;

                Transform[] bones = _poseTarget.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < bones.Length; i++)
                {
                    string bn = bones[i].name.ToLowerInvariant();
                    if (_neckBone == null && bn.Contains("neck"))
                    {
                        _neckBone = bones[i];
                    }
                    else if (_headBone == null && bn.Contains("head") && !bn.Contains("end"))
                    {
                        _headBone = bones[i];
                    }
                }
            }

            if (searchRoot == null)
            {
                return;
            }

            Renderer[] renderers = searchRoot.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer rend = renderers[r];
                if (rend == null || rend is SpriteRenderer || rend is ParticleSystemRenderer)
                {
                    continue;
                }

                Material[] mats = rend.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat != null && mat.name.IndexOf("eye", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _eyeSlots.Add(new EyeMaterialSlot { Renderer = rend, MaterialIndex = m });
                    }
                }
            }
        }

        private bool EnsureWolfAnimatorReady()
        {
            Animator anim = _visualRig != null ? _visualRig.optionalAnimator : null;
            if (anim == null || anim.runtimeAnimatorController == null || !anim.isActiveAndEnabled)
            {
                return false;
            }

            if (!_wolfAnimParamsCached || _wolfAnimator != anim || _cachedWolfController != anim.runtimeAnimatorController)
            {
                CacheWolfAnimatorParams();
            }

            return _wolfAnimator != null;
        }

        private void CacheWolfAnimatorParams()
        {
            _wolfAnimParamsCached = true;
            _wolfAnimator = _visualRig != null ? _visualRig.optionalAnimator : null;
            _cachedWolfController = _wolfAnimator != null ? _wolfAnimator.runtimeAnimatorController : null;

            _hasPatrolVariantParam = false;
            _hasHitSideParam = false;
            _hasLandParam = false;
            _hasSlamParam = false;

            if (_wolfAnimator == null || _cachedWolfController == null)
            {
                return;
            }

            AnimatorControllerParameter[] parameters = _wolfAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter p = parameters[i];
                if (p.nameHash == PatrolVariantHash && p.type == AnimatorControllerParameterType.Int)
                {
                    _hasPatrolVariantParam = true;
                }
                else if (p.nameHash == HitSideHash && p.type == AnimatorControllerParameterType.Float)
                {
                    _hasHitSideParam = true;
                }
                else if (p.nameHash == LandHash && p.type == AnimatorControllerParameterType.Trigger)
                {
                    _hasLandParam = true;
                }
                else if (p.nameHash == SlamHash && p.type == AnimatorControllerParameterType.Trigger)
                {
                    _hasSlamParam = true;
                }
            }
        }

        private void SetPatrolVariant(int variant)
        {
            _currentPatrolVariant = variant;
            if (EnsureWolfAnimatorReady() && _hasPatrolVariantParam)
            {
                _wolfAnimator.SetInteger(PatrolVariantHash, variant);
            }
        }

        private void SetWolfHitSide(float hitSide)
        {
            if (EnsureWolfAnimatorReady() && _hasHitSideParam)
            {
                _wolfAnimator.SetFloat(HitSideHash, hitSide);
            }
        }

        private void TriggerWolfLand()
        {
            if (EnsureWolfAnimatorReady() && _hasLandParam)
            {
                _wolfAnimator.SetTrigger(LandHash);
            }
        }

        private void TriggerWolfSlam()
        {
            if (EnsureWolfAnimatorReady())
            {
                if (_hasSlamParam)
                {
                    _wolfAnimator.SetTrigger(SlamHash);
                }
                else if (_hasLandParam)
                {
                    _wolfAnimator.SetTrigger(LandHash);
                }
                else
                {
                    _visualRig?.TriggerAttackSwing();
                }
            }
        }

        // =====================================================================
        // Combat Hit Checks, Movement & Utility Helpers
        // =====================================================================

        private void MoveBoundedTowardTarget(Vector3 direction, float stepDistance)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || stepDistance <= 0f)
            {
                return;
            }

            if (_target != null)
            {
                Vector3 toPlayer = _target.position - transform.position;
                toPlayer.y = 0f;
                float stopRadius = stopBeforePlayerRadius * VisualScale;
                if (toPlayer.sqrMagnitude <= stopRadius * stopRadius &&
                    Vector3.Dot(toPlayer, direction) > 0f)
                {
                    return;
                }
            }

            _agent.Move(direction * stepDistance);
        }

        private bool TryDealJawConeHit(int damageAmount, float hitRadius, float maxHalfAngleDeg, float cameraShakeIntensity)
        {
            Vector3 forward = _lungeDirection.sqrMagnitude > 0.001f ? _lungeDirection.normalized : transform.forward;
            Vector3 probeCenter = transform.position + forward * (0.65f * VisualScale) + Vector3.up * 0.6f;

            int hitCount = Physics.OverlapSphereNonAlloc(
                probeCenter,
                hitRadius,
                _hitBuffer,
                ~0,
                QueryTriggerInteraction.Ignore);

            float minDot = Mathf.Cos(Mathf.Clamp(maxHalfAngleDeg, 15f, 175f) * Mathf.Deg2Rad);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _hitBuffer[i];
                if (col == null || col.transform.IsChildOf(transform) || col.transform == transform)
                {
                    continue;
                }

                if (!col.CompareTag("Player") && (_target == null || !col.transform.IsChildOf(_target)))
                {
                    continue;
                }

                // Realistic forward jaw cone check (skip hits behind or far to the side of the snout)
                Vector3 toCol = col.transform.position - transform.position;
                toCol.y = 0f;
                if (toCol.sqrMagnitude > 0.12f)
                {
                    float dot = Vector3.Dot(forward, toCol.normalized);
                    if (dot < minDot)
                    {
                        continue;
                    }
                }

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable != null)
                {
                    bool dealt = damageable.TakeDamage(damageAmount, forward, gameObject);
                    if (dealt)
                    {
                        CameraFollow3D.Instance?.Shake(cameraShakeIntensity, 0.13f);
                        return true;
                    }

                    break;
                }
            }

            return false;
        }

        private void ReturnHome()
        {
            _state = JackalState.Patrol;
            _leashReturnTimer = 2.2f;
            _patrolWaitTimer = 0f;
            _hasRolledPatrolVariant = false;
            _hasAlertedPack = false;
            _hasCompletedInitialOrbit = false;
            _visualArcY = 0f;
            JackalPackCoordinator.ReleaseFlankSlot(this);
            JackalPackCoordinator.ReleaseAttackToken(this);
            JackalPackCoordinator.NotifyCombatStateChanged();

            SetPatrolVariant(0);
            _visualRig?.SetTelegraphing(false);
            ResetStuckWatchdog();

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                RefreshAgentSpeed();
                Vector3 dest = NavMesh.SamplePosition(_homePosition, out NavMeshHit homeHit, 3.0f, NavMesh.AllAreas)
                    ? homeHit.position
                    : _homePosition;
                _agent.SetDestination(dest);
            }
        }

        private void SpawnLootDrops()
        {
            if (lootPickupPrefab == null)
            {
                return;
            }

            if (IsAlpha)
            {
                if (relicItem != null)
                {
                    SpawnSinglePickup(relicItem, new Vector3(-0.45f, 0f, 0f));
                }

                if (potionItem != null)
                {
                    SpawnSinglePickup(potionItem, new Vector3(0.45f, 0f, 0.2f));
                }
            }
            else
            {
                if (fangItem != null)
                {
                    SpawnSinglePickup(fangItem, Vector3.zero);
                }

                if (potionItem != null && UnityEngine.Random.value <= DropPotionChance)
                {
                    SpawnSinglePickup(potionItem, new Vector3(0.55f, 0f, 0.25f));
                }
            }
        }

        private void SpawnSinglePickup(LootItemSO itemData, Vector3 offset)
        {
            Vector3 desiredPos = transform.position + offset;
            Vector3 spawnPos = desiredPos;

            if (NavMesh.SamplePosition(desiredPos, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
            {
                spawnPos = hit.position;
            }

            GameObject instance = Instantiate(lootPickupPrefab, spawnPos, Quaternion.identity);
            LootPickup pickup = instance.GetComponent<LootPickup>();
            if (pickup != null)
            {
                pickup.Initialize(itemData);
            }
        }

        private IEnumerator DeathCleanupRoutine()
        {
            yield return new WaitForSeconds(1.15f);

            Vector3 startPos = transform.position;
            Vector3 sinkPos = startPos + Vector3.down * 0.65f;
            float duration = 0.55f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                transform.position = Vector3.Lerp(startPos, sinkPos, t * t);
                yield return null;
            }

            Destroy(gameObject);
        }

        private Vector3 ComputeStrikeApproachPoint()
        {
            if (_target == null)
            {
                return transform.position;
            }

            Vector3 fromPlayer = transform.position - _target.position;
            fromPlayer.y = 0f;
            if (fromPlayer.sqrMagnitude < 0.01f)
            {
                fromPlayer = Vector3.forward;
            }

            float desiredRange = IsAlpha ? alphaDoubleBiteRange * 0.85f : quickBiteRange * 0.85f;
            return _target.position + fromPlayer.normalized * Mathf.Max(1.35f, desiredRange);
        }

        private bool HasClearLineToTarget()
        {
            if (_target == null)
            {
                return false;
            }

            if (_obstacleLayerMask == 0)
            {
                return true;
            }

            Vector3 origin = transform.position + Vector3.up * 0.8f;
            Vector3 dest = _target.position + Vector3.up * 0.8f;
            return !Physics.Linecast(origin, dest, _obstacleLayerMask, QueryTriggerInteraction.Ignore);
        }

        private bool CanDetectTarget()
        {
            if (_leashReturnTimer > 0f || _target == null || IsTargetDead())
            {
                return false;
            }

            return HorizontalDistance(transform.position, _target.position) <= DetectionRange;
        }

        private bool IsTargetDead()
        {
            if (GameManager.Instance != null && GameManager.Instance.PlayerHealth != null)
            {
                return GameManager.Instance.PlayerHealth.IsDead;
            }

            return false;
        }

        private void ResolveTarget()
        {
            if (_target != null)
            {
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.PlayerTransform != null)
            {
                _target = GameManager.Instance.PlayerTransform;
                return;
            }

            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
            {
                _target = playerObj.transform;
            }
        }

        private void UpdateMovementFacing()
        {
            Vector3 vel = (_agent != null && _agent.enabled && _agent.isOnNavMesh) ? _agent.velocity : Vector3.zero;
            vel.y = 0f;
            if (vel.sqrMagnitude > 0.04f)
            {
                _visualRig?.SetFacing(vel.normalized);
            }
        }

        private void FaceTarget()
        {
            Vector3 dir = GetDirectionToTarget();
            if (dir.sqrMagnitude > 0.001f)
            {
                _visualRig?.SetFacing(dir);
            }
        }

        private Vector3 GetDirectionToTarget()
        {
            if (_target == null)
            {
                return transform.forward;
            }

            Vector3 dir = _target.position - transform.position;
            dir.y = 0f;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
