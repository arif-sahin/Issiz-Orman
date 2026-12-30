using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using IssizOrman.Core;
using IssizOrman.Data;
using IssizOrman.Player;

namespace IssizOrman.Visuals
{
    /// <summary>
    /// Foolproof visual container for Player (3-view animated 2.5D low-poly sprite or 3D fallback)
    /// and Enemies (12-clip 3D skeletal WolfAnimatorController or 3D/2D fallback).
    /// Guarantees characters can never be invisible: if neither a custom 2D Sprite nor a custom 3D Model
    /// is assigned, placeholder3DRoot is forced active.
    /// Automatically caches Animator parameters so missing parameters never log Unity warnings,
    /// disables procedural walk-bob whenever a real AnimatorController is active,
    /// and drives multi-directional FacingDir (0=South, 1=Side, 2=North) + MoveX/MoveY cleanly.
    /// </summary>
    public class CharacterVisualRig : MonoBehaviour
    {
        public const int FacingSouth = 0;
        public const int FacingSide = 1;
        public const int FacingNorth = 2;

        [Header("Visual Slots (Drop Custom Art Here)")]
        [Tooltip("Default visible 3D low-poly placeholder root. Forced active whenever custom art is unassigned.")]
        public GameObject placeholder3DRoot;

        [Tooltip("Child SpriteRenderer used when customSprite is assigned.")]
        public SpriteRenderer customSpriteRenderer;

        [Tooltip("Mount point for an optional custom 3D model prefab.")]
        public Transform customModelMount;

        [Tooltip("Assign a 2D Sprite here to swap from the 3D placeholder to a 2.5D sprite in seconds.")]
        public Sprite customSprite;

        [Tooltip("Assign a 3D prefab here to swap from the 3D placeholder to a custom 3D model.")]
        public GameObject custom3DModelPrefab;

        [Header("Animation & Weapon Pivots")]
        [Tooltip("Optional sword pivot on the 3D hero placeholder for visible swing animation (used only when no AnimatorController is active).")]
        public Transform swordPivot;

        [Tooltip("Optional Animator for Alp3DAnimatorController, AlpSpriteController, or WolfAnimatorController. Parameters are validated safely on startup.")]
        public Animator optionalAnimator;

        [Header("3D Skeletal Shadows & Weapon Sockets")]
        [Tooltip("Enforces ShadowCastingMode.On across 3D SkinnedMeshRenderer/MeshRenderer children (excludes GroundShadow).")]
        public bool castDynamicShadows = true;
        public bool receiveShadows = true;

        [Tooltip("Weapon/blade tip socket transform from 3D FBX (auto-discovered if unassigned).")]
        public Transform swordTipSocket;

        [Tooltip("Weapon/blade base (hilt) socket transform from 3D FBX (auto-discovered if unassigned).")]
        public Transform swordBaseSocket;

        [Tooltip("Right-hand modular weapon mount socket (auto-resolved to RightHand/WeaponSocket).")]
        public Transform weaponMountSocket;

        [Tooltip("Left-hand modular off-hand / shield mount socket (auto-resolved to LeftHand/OffHandSocket).")]
        public Transform offHandMountSocket;

        [Tooltip("Optional slash/skill origin socket (falls back to forward torso offset if unassigned).")]
        public Transform slashOriginTransform;

        [Tooltip("Fallback local offset for SwordTip relative to active 3D root when no socket transform is present.")]
        public Vector3 fallbackSwordTipLocalOffset = new Vector3(0.42f, 1.08f, 1.15f);

        [Tooltip("Fallback local offset for SwordBase (hilt) relative to active 3D root when no socket transform is present.")]
        public Vector3 fallbackSwordBaseLocalOffset = new Vector3(0.30f, 1.00f, 0.36f);

        [Tooltip("Fallback local offset for Slash/Skill origin relative to active 3D root.")]
        public Vector3 fallbackSlashOriginLocalOffset = new Vector3(0f, 1.02f, 0.30f);

        [Header("Procedural Motion (Fallback Only When Unanimated)")]
        public float turnSpeed = 16f;
        public float walkBobAmplitude = 0.06f;
        public float walkBobFrequency = 11f;
        public float swingDuration = 0.24f;
        public float swingStartAngle = -75f;
        public float swingEndAngle = 85f;

        [Header("Hit Flash")]
        public Color hitFlashColor = new Color(1f, 0.42f, 0.38f, 1f);
        public float hitFlashDuration = 0.08f;

        private const float MaxSafeBloomRgb = 0.65f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color WarmIvoryHitPulse = new Color(0.45f, 0.36f, 0.30f, 1f);

        private static readonly string[] DefaultSwordTipSocketNames =
        {
            "SwordTip",
            "Sword_Tip",
            "WeaponTip",
            "Weapon_Tip",
            "BladeTip",
            "Blade_Tip",
            "SwordTipSocket",
            "WeaponSocket"
        };

        private static readonly string[] DefaultSwordBaseSocketNames =
        {
            "SwordBase",
            "Sword_Base",
            "WeaponBase",
            "Weapon_Base",
            "BladeBase",
            "Blade_Base",
            "SwordHilt",
            "HiltSocket",
            "WeaponSocket"
        };

        private static readonly string[] DefaultOffHandSocketNames =
        {
            "OffHandSocket",
            "ShieldSocket",
            "LeftHandSocket",
            "Hand_L_Socket"
        };

        private GameObject _spawnedWeaponInstance;
        private GameObject _spawnedOffHandInstance;
        private RuntimeAnimatorController _baseRuntimeController;
        private WeaponDefinition _activeWeaponDef;
        private OffHandDefinition _activeOffHandDef;
        private Transform _runtimeDynamicSwordBase;
        private Transform _runtimeDynamicSwordTip;

        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsDashingHash = Animator.StringToHash("IsDashing");
        private static readonly int IsTelegraphingHash = Animator.StringToHash("IsTelegraphing");
        private static readonly int FacingDirHash = Animator.StringToHash("FacingDir");
        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveYHash = Animator.StringToHash("MoveY");
        private static readonly int ComboStepHash = Animator.StringToHash("ComboStep");
        private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");
        private static readonly int CanMoveCancelHash = Animator.StringToHash("CanMoveCancel");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int AttackTriggerHash = Animator.StringToHash("AttackTrigger");
        private static readonly int LungeHash = Animator.StringToHash("Lunge");
        private static readonly int HitHash = Animator.StringToHash("Hit");
        private static readonly int HitTriggerHash = Animator.StringToHash("HitTrigger");
        private static readonly int DieHash = Animator.StringToHash("Die");
        private static readonly int DeathTriggerHash = Animator.StringToHash("DeathTrigger");
        private static readonly int SkillHash = Animator.StringToHash("Skill");
        private static readonly int SkillTriggerHash = Animator.StringToHash("SkillTrigger");

        private static Material _sharedSafeSpriteMaterial;

        private readonly List<Renderer> _renderers = new List<Renderer>();
        private MaterialPropertyBlock _mpb;
        private HealthComponent _health;
        private PlayerCombat _ownerCombat;
        private HeroAnimationEventRelay _animationEventRelay;
        private Transform _runtimeFallbackSwordTip;

        private GameObject _spawnedCustomModel;
        private GameObject _spawnedCustomModelSource;

        private Vector3 _targetFacing = Vector3.forward;
        private bool _hasFacingTarget;
        private Vector3 _evadeLeanWorldDir = Vector3.zero;
        private float _evadeLeanTarget;
        private float _evadeLeanCurrent;
        private int _currentFacingDir = FacingSouth;
        private Vector2 _currentScreenFacing = new Vector2(0f, -1f);
        private bool _lastSideFlipX;
        private bool _isMoving;
        private bool _isDead;
        private float _bobTime;

        private Vector3 _placeholderRestLocalPos;
        private bool _hasPlaceholderRestPos;
        private Vector3 _mountRestLocalPos;
        private bool _hasMountRestPos;
        private Vector3 _spriteRestLocalPos;
        private bool _hasSpriteRestPos;

        private Quaternion _swordRestLocalRot = Quaternion.identity;
        private bool _hasSwordRestRot;
        private float _swingTimer;
        private bool _isSwinging;

        private float _hitFlashTimer;
        private Color _activeFlashColor = Color.white;
        private float _currentAlpha = 1f;

        private bool _animatorChecked;
        private Animator _cachedAnimatorRef;
        private RuntimeAnimatorController _cachedControllerRef;
        private bool _hasIsMovingParam;
        private bool _hasSpeedParam;
        private bool _hasIsDashingParam;
        private bool _hasIsTelegraphingParam;
        private bool _hasFacingDirParam;
        private bool _hasMoveXParam;
        private bool _hasMoveYParam;
        private bool _hasComboStepParam;
        private bool _hasAttackSpeedParam;
        private bool _hasCanMoveCancelParam;
        private bool _hasAttackParam;
        private bool _hasAttackTriggerParam;
        private bool _hasLungeParam;
        private bool _hasHitParam;
        private bool _hasHitTriggerParam;
        private bool _hasDieParam;
        private bool _hasDeathTriggerParam;
        private bool _hasSkillParam;
        private bool _hasSkillTriggerParam;

        /// <summary>
        /// True whenever an Animator with a valid RuntimeAnimatorController is driving this rig.
        /// Procedural walk-bob and fallback sword-pivot swing are automatically disabled when true.
        /// </summary>
        public bool HasActiveAnimator =>
            optionalAnimator != null && optionalAnimator.runtimeAnimatorController != null;

        /// <summary>
        /// True when rendering in 3D skeletal/mesh mode rather than legacy 2.5D sprite mode.
        /// </summary>
        public bool IsUsing3DModel => !IsUsingCustomSprite();

        /// <summary>
        /// Current normalized world XZ facing vector of this rig.
        /// </summary>
        public Vector3 CurrentFacingWorld => _targetFacing;

        /// <summary>
        /// Transform of the 3D sword tip socket if present on the model hierarchy (auto-resolved on demand).
        /// </summary>
        public Transform SwordTipTransform
        {
            get
            {
                if (swordTipSocket == null || !swordTipSocket.gameObject.activeInHierarchy)
                    ResolveWeaponSockets();
                return swordTipSocket;
            }
        }

        /// <summary>
        /// Transform of the 3D sword base (hilt) socket if present on the model hierarchy (auto-resolved on demand).
        /// </summary>
        public Transform SwordBaseTransform
        {
            get
            {
                if (swordBaseSocket == null || !swordBaseSocket.gameObject.activeInHierarchy)
                    ResolveWeaponSockets();
                return swordBaseSocket;
            }
        }

        /// <summary>
        /// Active Hero Animator component (auto-resolved on demand, with applyRootMotion strictly disabled).
        /// </summary>
        public Animator HeroAnimator
        {
            get
            {
                if (optionalAnimator == null || !optionalAnimator.gameObject.activeInHierarchy)
                    ResolveAnimatorReference();
                return optionalAnimator;
            }
        }

        /// <summary>
        /// HeroAnimationEventRelay ensured on the Hero Animator GameObject (null on non-hero/wolf rigs).
        /// </summary>
        public HeroAnimationEventRelay AnimationEventRelay
        {
            get
            {
                if (_animationEventRelay == null)
                    EnsureHeroAnimationEventRelay();
                return _animationEventRelay;
            }
        }

        /// <summary>
        /// Optional explicit slash origin transform (may be null; prefer GetSlashOriginWorldPosition()).
        /// </summary>
        public Transform SlashOriginTransform => slashOriginTransform;

        /// <summary>
        /// Discrete camera-space facing direction: 0 = South/Front, 1 = Side (East/West), 2 = North/Back.
        /// </summary>
        public int CurrentFacingDir => _currentFacingDir;

        /// <summary>
        /// Normalized camera-plane facing vector (X = right, Y = forward/up-screen).
        /// </summary>
        public Vector2 CurrentScreenFacing => _currentScreenFacing;

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            _ownerCombat = GetComponentInParent<PlayerCombat>();
            CacheRestTransforms();
            ApplyVisualMode(allowRuntimeInstantiate: true);
            ResolveAnimatorReference();
            EnsureHeroAnimationEventRelay();
            ResolveWeaponSockets();
            RefreshRenderers();
            CacheAnimatorParams();
        }

        private void Start()
        {
            VerifyAndHealHeroAnimator();
            ApplyDirectionalAnimatorParams();
        }

        private void VerifyAndHealHeroAnimator()
        {
            if (!Application.isPlaying || _ownerCombat == null)
                return;

            ResolveAnimatorReference();
            if (optionalAnimator == null)
            {
                Debug.LogWarning("[CharacterVisualRig] Hero Animator is NULL at Start!");
                return;
            }

            bool needsRebind = false;
            if (!optionalAnimator.enabled)
            {
                optionalAnimator.enabled = true;
                needsRebind = true;
            }

            optionalAnimator.speed = 1f;
            optionalAnimator.applyRootMotion = false;
            optionalAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

#if UNITY_EDITOR
            if (optionalAnimator.avatar == null || !optionalAnimator.avatar.isValid || !optionalAnimator.isHuman)
            {
                UnityEngine.Object[] fbxAssets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(
                    "Assets/_Project/Art/Models/Hero/CustomHero/Alp_Hero.fbx");
                if (fbxAssets != null)
                {
                    for (int i = 0; i < fbxAssets.Length; i++)
                    {
                        if (fbxAssets[i] is Avatar av && av.isValid)
                        {
                            optionalAnimator.avatar = av;
                            needsRebind = true;
                            break;
                        }
                    }
                }
            }

            if (optionalAnimator.runtimeAnimatorController == null)
            {
                RuntimeAnimatorController ctrl = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                    "Assets/_Project/Animations/Hero/Alp3DAnimatorController_Humanoid.controller");
                if (ctrl != null)
                {
                    optionalAnimator.runtimeAnimatorController = ctrl;
                    needsRebind = true;
                }
            }
#endif

            if (needsRebind || !optionalAnimator.isInitialized)
            {
                optionalAnimator.Rebind();
                optionalAnimator.Update(0f);
                _animatorChecked = false;
                CacheAnimatorParams();
            }

            // Force Base Layer into Locomotion if initialized controller failed to enter default state
            if (optionalAnimator.runtimeAnimatorController != null && optionalAnimator.isInitialized && optionalAnimator.layerCount > 0)
            {
                AnimatorStateInfo st = optionalAnimator.GetCurrentAnimatorStateInfo(0);
                if (st.fullPathHash == 0)
                {
                    optionalAnimator.Rebind();
                    optionalAnimator.Update(0f);
                }
            }
        }

        private void OnEnable()
        {
            _health = GetComponentInParent<HealthComponent>();
            if (_health != null)
            {
                _health.OnDamaged += HandleDamaged;
            }
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.OnDamaged -= HandleDamaged;
            }
        }

        private void OnValidate()
        {
            ApplyVisualMode(allowRuntimeInstantiate: false);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            UpdateFacingRotation(dt);

            if (!HasActiveAnimator)
            {
                UpdateWalkBob(dt);
                UpdateSwordSwing(dt);
            }

            UpdateHitFlash(dt);
        }

        /// <summary>
        /// Sets the visual facing direction in world XZ space.
        /// In 3D mode, smoothly rotates the active 3D root on Y.
        /// In 2D sprite mode, computes camera-space FacingDir (0=South, 1=Side, 2=North) + MoveX/MoveY,
        /// driving optional multi-directional Animator parameters and clean flipX (Side-only when FacingDir is active).
        /// </summary>
        public void SetFacing(Vector3 worldDirection)
        {
            if (_isDead)
                return;

            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 0.0001f)
                return;

            _targetFacing = worldDirection.normalized;
            _hasFacingTarget = true;

            bool useSprite = IsUsingCustomSprite();
            bool animatorReady = EnsureAnimatorReady();
            bool needsDirectionalParams = useSprite ||
                                          (animatorReady && (_hasFacingDirParam || _hasMoveXParam || _hasMoveYParam));

            if (!needsDirectionalParams)
                return;

            Camera cam = Camera.main;
            Vector3 camRight = cam != null ? cam.transform.right : Vector3.right;
            Vector3 camForward = cam != null ? cam.transform.forward : Vector3.forward;
            camRight.y = 0f;
            camForward.y = 0f;
            camRight = camRight.sqrMagnitude > 0.0001f ? camRight.normalized : Vector3.right;
            camForward = camForward.sqrMagnitude > 0.0001f ? camForward.normalized : Vector3.forward;

            float screenX = Vector3.Dot(_targetFacing, camRight);
            float screenY = Vector3.Dot(_targetFacing, camForward);
            _currentScreenFacing = new Vector2(screenX, screenY);

            float absX = Mathf.Abs(screenX);
            float absY = Mathf.Abs(screenY);

            // Hysteresis around 45-degree diagonals prevents sprite view flickering.
            if (absY > 0.45f && absY > absX * 1.15f)
            {
                _currentFacingDir = screenY < 0f ? FacingSouth : FacingNorth;
            }
            else if (absX >= absY * 0.95f || absY <= 0.35f)
            {
                _currentFacingDir = FacingSide;
            }

            if (absX > 0.06f)
            {
                _lastSideFlipX = screenX < 0f;
            }

            if (animatorReady)
            {
                ApplyDirectionalAnimatorParams();
            }

            if (useSprite)
            {
                if (animatorReady && _hasFacingDirParam)
                {
                    // Multi-directional 3-view sprite mode: flipX ONLY in Side view so sword hand stays consistent in Front/Back.
                    customSpriteRenderer.flipX = (_currentFacingDir == FacingSide) && _lastSideFlipX;
                }
                else
                {
                    // Legacy single-view fallback: classic left/right flip.
                    customSpriteRenderer.flipX = _lastSideFlipX;
                }
            }
        }

        /// <summary>
        /// Immediately snaps the 3D rig yaw rotation to face worldDirection on the XZ plane.
        /// </summary>
        public void SetFacingImmediate(Vector3 worldDirection)
        {
            SetFacing(worldDirection);
            if (!_hasFacingTarget || _isDead || IsUsingCustomSprite())
                return;

            Transform root3D = GetActive3DRoot();
            if (root3D != null)
            {
                root3D.rotation = Quaternion.LookRotation(_targetFacing, Vector3.up);
            }
        }

        /// <summary>
        /// Returns the world-space position of the 3D sword blade tip (socket if present, else local fallback offset).
        /// </summary>
        public Vector3 GetSwordTipWorldPosition()
        {
            Transform tip = SwordTipTransform;
            if (tip != null && tip.gameObject.activeInHierarchy)
            {
                return tip.position;
            }

            Transform root3D = GetActive3DRoot();
            if (root3D != null)
            {
                return root3D.TransformPoint(fallbackSwordTipLocalOffset);
            }

            Quaternion facingRot = _targetFacing.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(_targetFacing, Vector3.up)
                : transform.rotation;
            return transform.position + facingRot * fallbackSwordTipLocalOffset;
        }

        /// <summary>
        /// Returns the world-space position of the 3D sword blade base/hilt (socket or RightHand fallback).
        /// </summary>
        public Vector3 GetSwordBaseWorldPosition()
        {
            Transform bladeBase = SwordBaseTransform;
            if (bladeBase != null && bladeBase.gameObject.activeInHierarchy)
            {
                return bladeBase.position;
            }

            Transform root3D = GetActive3DRoot();
            if (root3D != null)
            {
                return root3D.TransformPoint(fallbackSwordBaseLocalOffset);
            }

            Quaternion facingRot = _targetFacing.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(_targetFacing, Vector3.up)
                : transform.rotation;
            return transform.position + facingRot * fallbackSwordBaseLocalOffset;
        }

        /// <summary>
        /// Returns the world-space origin for slash crescents and Kut active skill shockwaves.
        /// </summary>
        public Vector3 GetSlashOriginWorldPosition()
        {
            if (slashOriginTransform != null && slashOriginTransform.gameObject.activeInHierarchy)
            {
                return slashOriginTransform.position;
            }

            Transform root3D = GetActive3DRoot();
            if (root3D != null)
            {
                return root3D.TransformPoint(fallbackSlashOriginLocalOffset);
            }

            Quaternion facingRot = _targetFacing.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(_targetFacing, Vector3.up)
                : transform.rotation;
            return transform.position + facingRot * fallbackSlashOriginLocalOffset;
        }

        /// <summary>
        /// Drives optional Animator 'IsMoving' bool (and fallback walk bob only if no AnimatorController is active).
        /// </summary>
        public void SetMoving(bool moving)
        {
            _isMoving = !_isDead && moving;

            if (EnsureAnimatorReady() && _hasIsMovingParam)
            {
                optionalAnimator.SetBool(IsMovingHash, _isMoving);
            }
        }

        /// <summary>
        /// Sets Animator 'Speed' float (for 1D locomotion BlendTrees like Wolf Idle/Walk/Gallop)
        /// and syncs 'IsMoving' bool automatically.
        /// </summary>
        public void SetMoveSpeed(float speed)
        {
            float clampedSpeed = _isDead ? 0f : Mathf.Max(0f, speed);
            _isMoving = clampedSpeed > 0.1f;

            if (EnsureAnimatorReady())
            {
                if (_hasSpeedParam)
                    optionalAnimator.SetFloat(SpeedHash, clampedSpeed);

                if (_hasIsMovingParam)
                    optionalAnimator.SetBool(IsMovingHash, _isMoving);
            }
        }

        /// <summary>
        /// Applies a nimble Witcher-style sidestep torso lean (0..1) along evadeWorldDir while
        /// keeping Alp upright in sword guard facing the combat target.
        /// </summary>
        public void SetEvadeLean(Vector3 evadeWorldDir, float amount)
        {
            evadeWorldDir.y = 0f;
            if (evadeWorldDir.sqrMagnitude > 0.001f)
            {
                _evadeLeanWorldDir = evadeWorldDir.normalized;
            }
            _evadeLeanTarget = _isDead ? 0f : Mathf.Clamp01(amount);
        }

        /// <summary>
        /// Sets Animator 'IsDashing' bool for hero dash/roll animations.
        /// Clears any latched Attack/Skill triggers and locks movement cancel while dashing.
        /// </summary>
        public void SetDashing(bool dashing)
        {
            bool active = !_isDead && dashing;
            if (EnsureAnimatorReady())
            {
                if (active)
                {
                    ResetCombatTriggersInternal();
                    if (_hasCanMoveCancelParam)
                        optionalAnimator.SetBool(CanMoveCancelHash, false);
                }

                if (_hasIsDashingParam)
                    optionalAnimator.SetBool(IsDashingHash, active);
            }
        }

        /// <summary>
        /// Clears latched Attack and Skill Animator triggers so stale triggers can never fire
        /// after a dash-cancel, stagger, weapon swap, or transition boundary.
        /// </summary>
        public void ResetCombatTriggers()
        {
            if (EnsureAnimatorReady())
            {
                ResetCombatTriggersInternal();
            }
        }

        /// <summary>
        /// Sets the Animator 'AttackSpeed' float multiplier (driven by WeaponDefinition.attackSpeedScale).
        /// </summary>
        public void SetAttackSpeed(float speedScale)
        {
            float clamped = Mathf.Clamp(speedScale, 0.5f, 2.0f);
            if (EnsureAnimatorReady() && _hasAttackSpeedParam)
            {
                optionalAnimator.SetFloat(AttackSpeedHash, clamped);
            }
        }

        /// <summary>
        /// Sets Animator 'CanMoveCancel' bool so recovery states exit cleanly to Locomotion on WASD input
        /// with zero foot-sliding.
        /// </summary>
        public void SetCanMoveCancel(bool canCancel)
        {
            bool active = !_isDead && canCancel;
            if (EnsureAnimatorReady() && _hasCanMoveCancelParam)
            {
                optionalAnimator.SetBool(CanMoveCancelHash, active);
            }
        }

        /// <summary>
        /// Returns the current Layer-0 Animator state shortNameHash (0 if unavailable).
        /// </summary>
        public int GetCurrentAnimatorStateHash()
        {
            if (!EnsureAnimatorReady() || !optionalAnimator.isInitialized || optionalAnimator.layerCount <= 0)
                return 0;

            return optionalAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        }

        private void ResetCombatTriggersInternal()
        {
            if (_hasAttackParam) optionalAnimator.ResetTrigger(AttackHash);
            if (_hasAttackTriggerParam) optionalAnimator.ResetTrigger(AttackTriggerHash);
            if (_hasSkillParam) optionalAnimator.ResetTrigger(SkillHash);
            if (_hasSkillTriggerParam) optionalAnimator.ResetTrigger(SkillTriggerHash);
        }

        /// <summary>
        /// Sets Animator 'IsTelegraphing' bool for wolf crouch/snarl telegraph states.
        /// </summary>
        public void SetTelegraphing(bool telegraphing)
        {
            bool active = !_isDead && telegraphing;
            if (EnsureAnimatorReady() && _hasIsTelegraphingParam)
            {
                optionalAnimator.SetBool(IsTelegraphingHash, active);
            }
        }

        /// <summary>
        /// Sets Animator 'Attack' trigger (Step 1), or plays fallback 3D sword pivot arc when no AnimatorController is active.
        /// </summary>
        public void TriggerAttackSwing()
        {
            TriggerAttackSwing(1);
        }

        /// <summary>
        /// Sets optional Animator 'ComboStep' int + 'Attack' trigger, or plays fallback 3D sword pivot arc
        /// when no AnimatorController is active.
        /// </summary>
        public void TriggerAttackSwing(int comboStep)
        {
            if (_isDead)
                return;

            int clampedStep = Mathf.Clamp(comboStep, 1, 3);

            if (EnsureAnimatorReady())
            {
                ResetCombatTriggersInternal();
                if (_hasCanMoveCancelParam)
                    optionalAnimator.SetBool(CanMoveCancelHash, false);
                if (_hasComboStepParam)
                    optionalAnimator.SetInteger(ComboStepHash, clampedStep);
                if (_hasAttackParam)
                    optionalAnimator.SetTrigger(AttackHash);
                if (_hasAttackTriggerParam)
                    optionalAnimator.SetTrigger(AttackTriggerHash);
                return;
            }

            if (swordPivot != null)
            {
                if (!_hasSwordRestRot)
                {
                    _swordRestLocalRot = swordPivot.localRotation;
                    _hasSwordRestRot = true;
                }

                _isSwinging = true;
                _swingTimer = swingDuration;
            }
        }

        /// <summary>
        /// Sets Animator 'Lunge' trigger (for wolf lunge & NavMeshLink leap animations).
        /// </summary>
        public void TriggerLunge()
        {
            if (_isDead)
                return;

            if (EnsureAnimatorReady() && _hasLungeParam)
            {
                optionalAnimator.SetTrigger(LungeHash);
            }
        }

        /// <summary>
        /// Triggers the unlockable Kut active skill animation ('Skill' / 'SkillTrigger'),
        /// falling back to the heavy finisher swing (ComboStep 3) if the active controller lacks a Skill parameter.
        /// </summary>
        public void TriggerSkill()
        {
            if (_isDead)
                return;

            if (EnsureAnimatorReady())
            {
                if (_hasSkillParam || _hasSkillTriggerParam)
                {
                    ResetCombatTriggersInternal();
                    if (_hasCanMoveCancelParam)
                        optionalAnimator.SetBool(CanMoveCancelHash, false);
                    if (_hasSkillParam)
                        optionalAnimator.SetTrigger(SkillHash);
                    if (_hasSkillTriggerParam)
                        optionalAnimator.SetTrigger(SkillTriggerHash);
                    return;
                }
            }

            TriggerAttackSwing(3);
        }

        /// <summary>
        /// Sets Animator 'Hit' / 'HitTrigger' for stagger/hit-react animations.
        /// </summary>
        public void TriggerHitReact()
        {
            if (_isDead)
                return;

            if (EnsureAnimatorReady())
            {
                ResetCombatTriggersInternal();
                if (_hasCanMoveCancelParam)
                    optionalAnimator.SetBool(CanMoveCancelHash, false);
                if (_hasHitParam)
                    optionalAnimator.SetTrigger(HitHash);
                if (_hasHitTriggerParam)
                    optionalAnimator.SetTrigger(HitTriggerHash);
            }
        }

        /// <summary>
        /// Sets Animator 'Die' / 'DeathTrigger' and halts locomotion/telegraph states cleanly.
        /// </summary>
        public void TriggerDeath()
        {
            if (_isDead)
                return;

            _isDead = true;
            _isMoving = false;
            _isSwinging = false;

            if (EnsureAnimatorReady())
            {
                if (_hasSpeedParam)
                    optionalAnimator.SetFloat(SpeedHash, 0f);
                if (_hasIsMovingParam)
                    optionalAnimator.SetBool(IsMovingHash, false);
                if (_hasIsDashingParam)
                    optionalAnimator.SetBool(IsDashingHash, false);
                if (_hasIsTelegraphingParam)
                    optionalAnimator.SetBool(IsTelegraphingHash, false);
                if (_hasCanMoveCancelParam)
                    optionalAnimator.SetBool(CanMoveCancelHash, false);
                if (_hasAttackSpeedParam)
                    optionalAnimator.SetFloat(AttackSpeedHash, _activeWeaponDef != null ? Mathf.Clamp(_activeWeaponDef.attackSpeedScale, 0.5f, 2.0f) : 1f);
                if (_hasDieParam)
                    optionalAnimator.SetTrigger(DieHash);
                if (_hasDeathTriggerParam)
                    optionalAnimator.SetTrigger(DeathTriggerHash);
            }
        }

        /// <summary>
        /// Resets runtime visual flags, hit-flash, alpha, and locomotion Animator parameters cleanly on run restart,
        /// including exiting the terminal Death state on in-place resets.
        /// </summary>
        public void ResetVisualState()
        {
            _isDead = false;
            _isMoving = false;
            _isSwinging = false;
            _evadeLeanTarget = 0f;
            _evadeLeanCurrent = 0f;
            _swingTimer = 0f;
            _hitFlashTimer = 0f;
            _currentAlpha = 1f;

            if (EnsureAnimatorReady())
            {
                if (_hasAttackParam) optionalAnimator.ResetTrigger(AttackHash);
                if (_hasAttackTriggerParam) optionalAnimator.ResetTrigger(AttackTriggerHash);
                if (_hasSkillParam) optionalAnimator.ResetTrigger(SkillHash);
                if (_hasSkillTriggerParam) optionalAnimator.ResetTrigger(SkillTriggerHash);
                if (_hasHitParam) optionalAnimator.ResetTrigger(HitHash);
                if (_hasHitTriggerParam) optionalAnimator.ResetTrigger(HitTriggerHash);
                if (_hasDieParam) optionalAnimator.ResetTrigger(DieHash);
                if (_hasDeathTriggerParam) optionalAnimator.ResetTrigger(DeathTriggerHash);

                if (_hasSpeedParam)
                    optionalAnimator.SetFloat(SpeedHash, 0f);
                if (_hasIsMovingParam)
                    optionalAnimator.SetBool(IsMovingHash, false);
                if (_hasIsDashingParam)
                    optionalAnimator.SetBool(IsDashingHash, false);
                if (_hasIsTelegraphingParam)
                    optionalAnimator.SetBool(IsTelegraphingHash, false);
                if (_hasCanMoveCancelParam)
                    optionalAnimator.SetBool(CanMoveCancelHash, false);
                if (_hasAttackSpeedParam)
                    optionalAnimator.SetFloat(AttackSpeedHash, _activeWeaponDef != null ? Mathf.Clamp(_activeWeaponDef.attackSpeedScale, 0.5f, 2.0f) : 1f);

                if (optionalAnimator.isInitialized && optionalAnimator.layerCount > 0)
                {
                    optionalAnimator.Play("Locomotion", 0, 0f);
                    optionalAnimator.Update(0f);
                }
            }

            ApplyRendererVisualState();
        }

        /// <summary>
        /// Immediately snaps the active 3D model's yaw to face the given world direction
        /// (prevents sharp-turn sword/slash-arc visual desync at attack initiation).
        /// </summary>
        public void SnapFacingImmediate(Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 0.0001f)
                return;

            Vector3 dir = worldDirection.normalized;
            _targetFacing = dir;
            _hasFacingTarget = true;

            if (!_isDead && !IsUsingCustomSprite())
            {
                Transform root3D = GetActive3DRoot();
                if (root3D != null)
                {
                    root3D.rotation = Quaternion.LookRotation(dir, Vector3.up);
                }
            }
        }

        /// <summary>
        /// Modularly equips a WeaponDefinition onto RightHand/WeaponSocket and hot-swaps
        /// its full-body AnimatorOverrideController cleanly (supports Unarmed -> 1H Sword -> future weapons).
        /// </summary>
        public void EquipWeaponVisual(WeaponDefinition weapon)
        {
            _activeWeaponDef = weapon;
            ResolveAnimatorReference();
            EnsureModularHandSockets();

            // Destroy previously spawned modular weapon instance
            if (_spawnedWeaponInstance != null)
            {
                if (Application.isPlaying)
                    Destroy(_spawnedWeaponInstance);
                else
                    DestroyImmediate(_spawnedWeaponInstance);
                _spawnedWeaponInstance = null;
            }

            // Hide any legacy pre-baked child weapons inside WeaponSocket (e.g., Alp_GreatSword)
            if (weaponMountSocket != null)
            {
                for (int i = 0; i < weaponMountSocket.childCount; i++)
                {
                    Transform child = weaponMountSocket.GetChild(i);
                    if (child == null)
                        continue;
                    if (child.name.IndexOf("Sword", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        child.name.IndexOf("Weapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        child.name.IndexOf("Blade", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        child.gameObject.SetActive(false);
                    }
                }
            }

            if (weapon != null && weapon.isArmed && weapon.weaponModelPrefab != null && weaponMountSocket != null)
            {
                _spawnedWeaponInstance = Instantiate(weapon.weaponModelPrefab, weaponMountSocket);
                _spawnedWeaponInstance.name = $"Equipped_{weapon.weaponId}";
                _spawnedWeaponInstance.transform.localPosition = weapon.handLocalPosition;
                _spawnedWeaponInstance.transform.localRotation = Quaternion.Euler(weapon.handLocalEuler);
                _spawnedWeaponInstance.transform.localScale = weapon.handLocalScale == Vector3.zero ? Vector3.one : weapon.handLocalScale;

                // Ensure no physics colliders ever ride on an equipped weapon visual
                Collider[] cols = _spawnedWeaponInstance.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null)
                        cols[i].enabled = false;
                }

                // Create/refresh SwordBase and SwordTip sockets directly on the equipped weapon
                _runtimeDynamicSwordBase = EnsureSocketChild(_spawnedWeaponInstance.transform, "SwordBase", weapon.swordBaseLocalOffset);
                _runtimeDynamicSwordTip = EnsureSocketChild(_spawnedWeaponInstance.transform, "SwordTip", weapon.swordTipLocalOffset);
                swordBaseSocket = _runtimeDynamicSwordBase;
                swordTipSocket = _runtimeDynamicSwordTip;
            }
            else if (weapon == null || !weapon.isArmed)
            {
                // Unarmed: align sockets back to right hand bone (no blade visual)
                if (weaponMountSocket != null)
                {
                    swordBaseSocket = weaponMountSocket;
                    swordTipSocket = weaponMountSocket;
                }
            }

            // If weapon disallows shield, clear off-hand visual
            if (weapon != null && !weapon.allowOffHandShield && _activeOffHandDef != null && _activeOffHandDef.category == OffHandCategory.Shield)
            {
                EquipOffHandVisual(null);
            }

            ApplyActiveAnimatorOverride();
            SetAttackSpeed(weapon != null ? weapon.attackSpeedScale : 1f);
            RefreshRenderers();
            ApplyRendererVisualState();
        }

        /// <summary>
        /// Modularly equips an OffHandDefinition (e.g., Kalkan Shield or Torch) onto LeftHand/OffHandSocket.
        /// </summary>
        public void EquipOffHandVisual(OffHandDefinition offHand)
        {
            _activeOffHandDef = offHand;
            ResolveAnimatorReference();
            EnsureModularHandSockets();

            if (_spawnedOffHandInstance != null)
            {
                if (Application.isPlaying)
                    Destroy(_spawnedOffHandInstance);
                else
                    DestroyImmediate(_spawnedOffHandInstance);
                _spawnedOffHandInstance = null;
            }

            if (offHand != null && offHand.offHandModelPrefab != null && offHandMountSocket != null)
            {
                _spawnedOffHandInstance = Instantiate(offHand.offHandModelPrefab, offHandMountSocket);
                _spawnedOffHandInstance.name = $"EquippedOffHand_{offHand.offHandId}";
                _spawnedOffHandInstance.transform.localPosition = offHand.handLocalPosition;
                _spawnedOffHandInstance.transform.localRotation = Quaternion.Euler(offHand.handLocalEuler);
                _spawnedOffHandInstance.transform.localScale = offHand.handLocalScale == Vector3.zero ? Vector3.one : offHand.handLocalScale;

                Collider[] cols = _spawnedOffHandInstance.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null)
                        cols[i].enabled = false;
                }
            }

            ApplyActiveAnimatorOverride();
            SetAttackSpeed(_activeWeaponDef != null ? _activeWeaponDef.attackSpeedScale : 1f);
            RefreshRenderers();
            ApplyRendererVisualState();
        }

        private void ApplyActiveAnimatorOverride()
        {
            if (optionalAnimator == null)
                return;

            if (_baseRuntimeController == null && optionalAnimator.runtimeAnimatorController != null)
            {
                _baseRuntimeController = optionalAnimator.runtimeAnimatorController is AnimatorOverrideController aoc && aoc.runtimeAnimatorController != null
                    ? aoc.runtimeAnimatorController
                    : optionalAnimator.runtimeAnimatorController;
            }

            RuntimeAnimatorController targetController = null;
            if (_activeOffHandDef != null && _activeOffHandDef.optionalAnimatorOverride != null)
                targetController = _activeOffHandDef.optionalAnimatorOverride;
            else if (_activeWeaponDef != null && _activeWeaponDef.animatorOverrideController != null)
                targetController = _activeWeaponDef.animatorOverrideController;
            else
                targetController = _baseRuntimeController;

            if (targetController != null && optionalAnimator.runtimeAnimatorController != targetController)
            {
                float prevSpeed = _hasSpeedParam ? optionalAnimator.GetFloat(SpeedHash) : 0f;
                bool prevMoving = _hasIsMovingParam && optionalAnimator.GetBool(IsMovingHash);
                bool prevDashing = _hasIsDashingParam && optionalAnimator.GetBool(IsDashingHash);
                float targetAtkSpeed = _activeWeaponDef != null ? Mathf.Clamp(_activeWeaponDef.attackSpeedScale, 0.5f, 2.0f) : 1f;

                optionalAnimator.runtimeAnimatorController = targetController;
                _animatorChecked = false;
                CacheAnimatorParams();
                EnsureHeroAnimationEventRelay();

                if (optionalAnimator.isInitialized)
                {
                    if (_hasSpeedParam) optionalAnimator.SetFloat(SpeedHash, prevSpeed);
                    if (_hasIsMovingParam) optionalAnimator.SetBool(IsMovingHash, prevMoving);
                    if (_hasIsDashingParam) optionalAnimator.SetBool(IsDashingHash, prevDashing);
                    if (_hasAttackSpeedParam) optionalAnimator.SetFloat(AttackSpeedHash, targetAtkSpeed);
                    if (_hasCanMoveCancelParam) optionalAnimator.SetBool(CanMoveCancelHash, false);
                    optionalAnimator.Update(0f);
                }
            }
        }

        private static Transform EnsureSocketChild(Transform parent, string childName, Vector3 localOffset)
        {
            Transform existing = parent.Find(childName);
            if (existing == null)
            {
                GameObject obj = new GameObject(childName);
                existing = obj.transform;
                existing.SetParent(parent, false);
            }
            existing.localPosition = localOffset;
            existing.localRotation = Quaternion.identity;
            existing.localScale = Vector3.one;
            return existing;
        }

        private void EnsureModularHandSockets()
        {
            Transform activeRoot = GetActive3DRoot();
            Transform searchRoot = activeRoot != null ? activeRoot : transform;

            if (weaponMountSocket == null)
            {
                weaponMountSocket = FindChildByAnyName(searchRoot, new[] { "WeaponSocket", "RightHandSocket", "Hand_R_Socket" });
            }

            if (offHandMountSocket == null)
            {
                offHandMountSocket = FindChildByAnyName(searchRoot, DefaultOffHandSocketNames);
            }

            if (Application.isPlaying && optionalAnimator != null && optionalAnimator.isHuman)
            {
                if (weaponMountSocket == null)
                {
                    Transform rightHand = optionalAnimator.GetBoneTransform(HumanBodyBones.RightHand);
                    if (rightHand != null)
                    {
                        weaponMountSocket = EnsureSocketChild(rightHand, "WeaponSocket", Vector3.zero);
                    }
                }

                if (offHandMountSocket == null)
                {
                    Transform leftHand = optionalAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
                    if (leftHand != null)
                    {
                        offHandMountSocket = EnsureSocketChild(leftHand, "OffHandSocket", Vector3.zero);
                    }
                }
            }
        }

        /// <summary>
        /// Adjusts visual opacity / subtle dash fade across sprites and 3D renderers without jarring solid color overrides.
        /// </summary>
        public void SetAlpha(float alpha)
        {
            _currentAlpha = Mathf.Clamp01(alpha);
            ApplyRendererVisualState();
        }

        /// <summary>
        /// Triggers default hit flash (also compatible with SendMessage).
        /// </summary>
        public void TriggerHitFlashDefault()
        {
            TriggerHitFlash(hitFlashColor, hitFlashDuration);
        }

        /// <summary>
        /// Triggers a crisp MaterialPropertyBlock hit flash across all active renderers.
        /// </summary>
        public void TriggerHitFlash(Color color, float duration)
        {
            _activeFlashColor = color;
            _hitFlashTimer = Mathf.Max(0.02f, duration);
            ApplyRendererVisualState();
        }

        /// <summary>
        /// Caches valid Animator parameter hashes so setting a parameter absent on a controller
        /// never logs a Unity Animator warning.
        /// </summary>
        public void CacheAnimatorParams()
        {
            _animatorChecked = true;
            _cachedAnimatorRef = optionalAnimator;
            _cachedControllerRef = optionalAnimator != null ? optionalAnimator.runtimeAnimatorController : null;

            _hasIsMovingParam = false;
            _hasSpeedParam = false;
            _hasIsDashingParam = false;
            _hasIsTelegraphingParam = false;
            _hasFacingDirParam = false;
            _hasMoveXParam = false;
            _hasMoveYParam = false;
            _hasComboStepParam = false;
            _hasAttackSpeedParam = false;
            _hasCanMoveCancelParam = false;
            _hasAttackParam = false;
            _hasAttackTriggerParam = false;
            _hasLungeParam = false;
            _hasHitParam = false;
            _hasHitTriggerParam = false;
            _hasDieParam = false;
            _hasDeathTriggerParam = false;
            _hasSkillParam = false;
            _hasSkillTriggerParam = false;

            if (optionalAnimator == null || optionalAnimator.runtimeAnimatorController == null)
                return;

            AnimatorControllerParameter[] parameters = optionalAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter p = parameters[i];
                if (p.nameHash == IsMovingHash && p.type == AnimatorControllerParameterType.Bool)
                    _hasIsMovingParam = true;
                else if (p.nameHash == SpeedHash && p.type == AnimatorControllerParameterType.Float)
                    _hasSpeedParam = true;
                else if (p.nameHash == IsDashingHash && p.type == AnimatorControllerParameterType.Bool)
                    _hasIsDashingParam = true;
                else if (p.nameHash == IsTelegraphingHash && p.type == AnimatorControllerParameterType.Bool)
                    _hasIsTelegraphingParam = true;
                else if (p.nameHash == FacingDirHash && p.type == AnimatorControllerParameterType.Int)
                    _hasFacingDirParam = true;
                else if (p.nameHash == MoveXHash && p.type == AnimatorControllerParameterType.Float)
                    _hasMoveXParam = true;
                else if (p.nameHash == MoveYHash && p.type == AnimatorControllerParameterType.Float)
                    _hasMoveYParam = true;
                else if (p.nameHash == ComboStepHash && p.type == AnimatorControllerParameterType.Int)
                    _hasComboStepParam = true;
                else if (p.nameHash == AttackSpeedHash && p.type == AnimatorControllerParameterType.Float)
                    _hasAttackSpeedParam = true;
                else if (p.nameHash == CanMoveCancelHash && p.type == AnimatorControllerParameterType.Bool)
                    _hasCanMoveCancelParam = true;
                else if (p.nameHash == AttackHash && p.type == AnimatorControllerParameterType.Trigger)
                    _hasAttackParam = true;
                else if (p.nameHash == AttackTriggerHash && p.type == AnimatorControllerParameterType.Trigger)
                    _hasAttackTriggerParam = true;
                else if (p.nameHash == LungeHash && p.type == AnimatorControllerParameterType.Trigger)
                    _hasLungeParam = true;
                else if (p.nameHash == HitHash && p.type == AnimatorControllerParameterType.Trigger)
                    _hasHitParam = true;
                else if (p.nameHash == HitTriggerHash && p.type == AnimatorControllerParameterType.Trigger)
                    _hasHitTriggerParam = true;
                else if (p.nameHash == DieHash && p.type == AnimatorControllerParameterType.Trigger)
                    _hasDieParam = true;
                else if (p.nameHash == DeathTriggerHash && p.type == AnimatorControllerParameterType.Trigger)
                    _hasDeathTriggerParam = true;
                else if (p.nameHash == SkillHash && p.type == AnimatorControllerParameterType.Trigger)
                    _hasSkillParam = true;
                else if (p.nameHash == SkillTriggerHash && p.type == AnimatorControllerParameterType.Trigger)
                    _hasSkillTriggerParam = true;
            }
        }

        /// <summary>
        /// Enforces the foolproof fallback hierarchy so the character is never invisible.
        /// </summary>
        public void ApplyVisualMode(bool allowRuntimeInstantiate = true)
        {
            bool useSprite = customSprite != null && customSpriteRenderer != null;
            bool useCustom3D = !useSprite && custom3DModelPrefab != null;

            if (useSprite)
            {
                if (placeholder3DRoot != null)
                    placeholder3DRoot.SetActive(false);

                if (customModelMount != null)
                    customModelMount.gameObject.SetActive(false);

                customSpriteRenderer.gameObject.SetActive(true);
                customSpriteRenderer.sprite = customSprite;
                EnsureSafeSpriteMaterial();
            }
            else if (useCustom3D)
            {
                if (customSpriteRenderer != null)
                    customSpriteRenderer.gameObject.SetActive(false);

                if (customModelMount != null)
                    customModelMount.gameObject.SetActive(true);

                if (allowRuntimeInstantiate && Application.isPlaying)
                {
                    if (_spawnedCustomModel != null && _spawnedCustomModelSource != custom3DModelPrefab)
                    {
                        Destroy(_spawnedCustomModel);
                        _spawnedCustomModel = null;
                        _spawnedCustomModelSource = null;
                    }

                    if (_spawnedCustomModel == null)
                    {
                        Transform parent = customModelMount != null ? customModelMount : transform;
                        _spawnedCustomModel = Instantiate(custom3DModelPrefab, parent);
                        _spawnedCustomModel.transform.localPosition = Vector3.zero;
                        _spawnedCustomModel.transform.localRotation = Quaternion.identity;
                        _spawnedCustomModel.transform.localScale = Vector3.one;
                        _spawnedCustomModelSource = custom3DModelPrefab;

                        Animator customAnim = _spawnedCustomModel.GetComponentInChildren<Animator>();
                        if (customAnim != null)
                        {
                            optionalAnimator = customAnim;
                            optionalAnimator.applyRootMotion = false;
                            _animatorChecked = false;
                        }
                    }

                    if (placeholder3DRoot != null)
                        placeholder3DRoot.SetActive(false);
                }
                else
                {
                    bool hasExistingCustomChild = customModelMount != null && customModelMount.childCount > 0;
                    if (placeholder3DRoot != null)
                        placeholder3DRoot.SetActive(!hasExistingCustomChild);
                }
            }
            else
            {
                // Guaranteed fallback: NEVER invisible.
                if (customSpriteRenderer != null)
                    customSpriteRenderer.gameObject.SetActive(false);

                if (_spawnedCustomModel != null && Application.isPlaying)
                {
                    Destroy(_spawnedCustomModel);
                    _spawnedCustomModel = null;
                    _spawnedCustomModelSource = null;
                }

                if (placeholder3DRoot != null)
                    placeholder3DRoot.SetActive(true);
            }

            if (Application.isPlaying && allowRuntimeInstantiate)
            {
                ResolveAnimatorReference();
                EnsureHeroAnimationEventRelay();
                ResolveWeaponSockets();
                RefreshRenderers();
                CacheAnimatorParams();
            }
        }

        private void ApplyDirectionalAnimatorParams()
        {
            if (!EnsureAnimatorReady())
                return;

            if (_hasFacingDirParam)
                optionalAnimator.SetInteger(FacingDirHash, _currentFacingDir);
            if (_hasMoveXParam)
                optionalAnimator.SetFloat(MoveXHash, _currentScreenFacing.x);
            if (_hasMoveYParam)
                optionalAnimator.SetFloat(MoveYHash, _currentScreenFacing.y);
        }

        private void HandleDamaged(int amount, Vector3 hitDirection, GameObject source)
        {
            TriggerHitFlash(hitFlashColor, hitFlashDuration);
        }

        private void ResolveAnimatorReference()
        {
            if (optionalAnimator != null &&
                optionalAnimator.runtimeAnimatorController != null &&
                optionalAnimator.gameObject.activeInHierarchy)
            {
                optionalAnimator.applyRootMotion = false;
                return;
            }

            if (IsUsingCustomSprite() && customSpriteRenderer != null)
            {
                Animator spriteAnim = customSpriteRenderer.GetComponent<Animator>();
                if (spriteAnim != null && spriteAnim.runtimeAnimatorController != null)
                {
                    optionalAnimator = spriteAnim;
                    optionalAnimator.applyRootMotion = false;
                    _animatorChecked = false;
                    return;
                }
            }

            if (_spawnedCustomModel != null && _spawnedCustomModel.activeInHierarchy)
            {
                Animator modelAnim = _spawnedCustomModel.GetComponentInChildren<Animator>();
                if (modelAnim != null && modelAnim.runtimeAnimatorController != null)
                {
                    optionalAnimator = modelAnim;
                    optionalAnimator.applyRootMotion = false;
                    _animatorChecked = false;
                    return;
                }
            }

            if (customModelMount != null && customModelMount.gameObject.activeInHierarchy && customModelMount.childCount > 0)
            {
                Animator mountAnim = customModelMount.GetComponentInChildren<Animator>();
                if (mountAnim != null && mountAnim.runtimeAnimatorController != null)
                {
                    optionalAnimator = mountAnim;
                    optionalAnimator.applyRootMotion = false;
                    _animatorChecked = false;
                    return;
                }
            }

            if (placeholder3DRoot != null && placeholder3DRoot.activeInHierarchy)
            {
                Animator placeholderAnim = placeholder3DRoot.GetComponentInChildren<Animator>();
                if (placeholderAnim != null && placeholderAnim.runtimeAnimatorController != null)
                {
                    optionalAnimator = placeholderAnim;
                    optionalAnimator.applyRootMotion = false;
                    _animatorChecked = false;
                }
            }
        }

        private void EnsureHeroAnimationEventRelay()
        {
            if (!Application.isPlaying)
                return;

            if (_ownerCombat == null)
                _ownerCombat = GetComponentInParent<PlayerCombat>();

            // Only attach HeroAnimationEventRelay on hero rigs (never on wolves/enemies).
            if (_ownerCombat == null)
                return;

            if (optionalAnimator == null || !optionalAnimator.gameObject.activeInHierarchy)
                ResolveAnimatorReference();

            if (optionalAnimator == null)
                return;

            optionalAnimator.applyRootMotion = false;

            HeroAnimationEventRelay relay = optionalAnimator.GetComponent<HeroAnimationEventRelay>();
            if (relay == null)
            {
                relay = optionalAnimator.gameObject.AddComponent<HeroAnimationEventRelay>();
            }

            relay.BindCombat(_ownerCombat);
            _animationEventRelay = relay;
        }

        private bool EnsureAnimatorReady()
        {
            if (optionalAnimator == null || !optionalAnimator.gameObject.activeInHierarchy)
                ResolveAnimatorReference();

            if (optionalAnimator == null || optionalAnimator.runtimeAnimatorController == null)
                return false;

            if (!optionalAnimator.isActiveAndEnabled)
                return false;

            if (optionalAnimator.applyRootMotion)
                optionalAnimator.applyRootMotion = false;

            if (!_animatorChecked ||
                _cachedAnimatorRef != optionalAnimator ||
                _cachedControllerRef != optionalAnimator.runtimeAnimatorController)
            {
                CacheAnimatorParams();
                EnsureHeroAnimationEventRelay();
            }

            return true;
        }

        private void EnsureSafeSpriteMaterial()
        {
            if (customSpriteRenderer == null)
                return;

            Material current = customSpriteRenderer.sharedMaterial;
            bool needsReplacement = current == null ||
                                    current.shader == null ||
                                    current.shader.name.Contains("Sprite-Lit");

            if (!needsReplacement)
                return;

            if (_sharedSafeSpriteMaterial == null)
            {
                Shader safeShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (safeShader == null)
                    safeShader = Shader.Find("Sprites/Default");

                if (safeShader != null)
                {
                    _sharedSafeSpriteMaterial = new Material(safeShader)
                    {
                        name = "SafeSpriteUnlit_Runtime"
                    };
                }
            }

            if (_sharedSafeSpriteMaterial != null)
            {
                customSpriteRenderer.sharedMaterial = _sharedSafeSpriteMaterial;
            }
        }

        private void CacheRestTransforms()
        {
            if (placeholder3DRoot != null)
            {
                _placeholderRestLocalPos = placeholder3DRoot.transform.localPosition;
                _hasPlaceholderRestPos = true;
            }

            if (customModelMount != null)
            {
                _mountRestLocalPos = customModelMount.localPosition;
                _hasMountRestPos = true;
            }

            if (customSpriteRenderer != null)
            {
                _spriteRestLocalPos = customSpriteRenderer.transform.localPosition;
                _hasSpriteRestPos = true;
            }

            if (swordPivot != null)
            {
                _swordRestLocalRot = swordPivot.localRotation;
                _hasSwordRestRot = true;
            }
        }

        private void RefreshRenderers()
        {
            _renderers.Clear();
            GetComponentsInChildren(true, _renderers);
            for (int i = 0; i < _renderers.Count; i++)
            {
                GpuResidentOptOut.Exclude(_renderers[i]);
            }
            ApplyShadowSettings();
        }

        private void ApplyShadowSettings()
        {
            for (int i = 0; i < _renderers.Count; i++)
            {
                Renderer r = _renderers[i];
                if (r == null || r is SpriteRenderer)
                    continue;

                if (r.gameObject.name.IndexOf("GroundShadow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.gameObject.name.IndexOf("SlashArc", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.gameObject.name.IndexOf("SwordRibbon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.gameObject.name.IndexOf("Shockwave", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                if (r is SkinnedMeshRenderer || r is MeshRenderer)
                {
                    r.shadowCastingMode = castDynamicShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    r.receiveShadows = receiveShadows;
                }
            }
        }

        private void ResolveWeaponSockets()
        {
            EnsureModularHandSockets();
            Transform activeRoot = GetActive3DRoot();
            Transform searchRoot = activeRoot != null ? activeRoot : transform;

            if (swordTipSocket == null || !swordTipSocket.gameObject.activeInHierarchy)
            {
                swordTipSocket = FindChildByAnyName(searchRoot, DefaultSwordTipSocketNames);
                if (swordTipSocket == null && searchRoot != transform)
                {
                    swordTipSocket = FindChildByAnyName(transform, DefaultSwordTipSocketNames);
                }
            }

            if (swordBaseSocket == null || !swordBaseSocket.gameObject.activeInHierarchy)
            {
                swordBaseSocket = FindChildByAnyName(searchRoot, DefaultSwordBaseSocketNames);
                if (swordBaseSocket == null && searchRoot != transform)
                {
                    swordBaseSocket = FindChildByAnyName(transform, DefaultSwordBaseSocketNames);
                }
            }

            // Humanoid RightHand bone fallback (only when explicit sockets are absent on hero Humanoid models).
            if (optionalAnimator != null && optionalAnimator.isHuman)
            {
                Transform rightHand = optionalAnimator.GetBoneTransform(HumanBodyBones.RightHand);
                if (rightHand != null)
                {
                    if (swordBaseSocket == null || !swordBaseSocket.gameObject.activeInHierarchy)
                    {
                        Transform foundBase = FindChildByAnyName(rightHand, DefaultSwordBaseSocketNames);
                        swordBaseSocket = foundBase != null ? foundBase : rightHand;
                    }

                    if (swordTipSocket == null || !swordTipSocket.gameObject.activeInHierarchy)
                    {
                        swordTipSocket = FindChildByAnyName(rightHand, DefaultSwordTipSocketNames);

                        if (swordTipSocket == null && Application.isPlaying)
                        {
                            if (_ownerCombat == null)
                                _ownerCombat = GetComponentInParent<PlayerCombat>();

                            if (_ownerCombat != null)
                            {
                                if (_runtimeFallbackSwordTip == null)
                                {
                                    GameObject fallbackTipObj = new GameObject("SwordTip_AutoFallback");
                                    Transform parent = swordBaseSocket != null ? swordBaseSocket : rightHand;
                                    fallbackTipObj.transform.SetParent(parent, false);
                                    fallbackTipObj.transform.localPosition = new Vector3(0f, 1.05f, 0f);
                                    fallbackTipObj.transform.localRotation = Quaternion.identity;
                                    _runtimeFallbackSwordTip = fallbackTipObj.transform;
                                }
                                swordTipSocket = _runtimeFallbackSwordTip;
                            }
                        }
                    }
                }
            }
        }

        private static Transform FindChildByAnyName(Transform root, string[] candidateNames)
        {
            if (root == null || candidateNames == null)
                return null;

            Transform[] children = root.GetComponentsInChildren<Transform>(true);
            for (int n = 0; n < candidateNames.Length; n++)
            {
                string target = candidateNames[n];
                for (int i = 0; i < children.Length; i++)
                {
                    if (string.Equals(children[i].name, target, StringComparison.OrdinalIgnoreCase))
                        return children[i];
                }
            }

            return null;
        }

        private bool IsUsingCustomSprite()
        {
            return customSprite != null &&
                   customSpriteRenderer != null &&
                   customSpriteRenderer.gameObject.activeInHierarchy;
        }

        private Transform GetActive3DRoot()
        {
            if (IsUsingCustomSprite())
                return null;

            if (custom3DModelPrefab != null && customModelMount != null && customModelMount.gameObject.activeInHierarchy)
                return customModelMount;

            if (placeholder3DRoot != null && placeholder3DRoot.activeInHierarchy)
                return placeholder3DRoot.transform;

            return transform;
        }

        private void UpdateFacingRotation(float dt)
        {
            if (!_hasFacingTarget || _isDead || IsUsingCustomSprite())
                return;

            Transform root3D = GetActive3DRoot();
            if (root3D == null)
                return;

            _evadeLeanCurrent = Mathf.MoveTowards(_evadeLeanCurrent, _evadeLeanTarget, dt * 11f);
            Quaternion targetRot = Quaternion.LookRotation(_targetFacing, Vector3.up);
            if (_evadeLeanCurrent > 0.001f && _evadeLeanWorldDir.sqrMagnitude > 0.001f)
            {
                Vector3 localEvade = Quaternion.Inverse(targetRot) * _evadeLeanWorldDir;
                float pitchTilt = Mathf.Clamp(localEvade.z, -1f, 1f) * 14f * _evadeLeanCurrent;
                float rollTilt = -Mathf.Clamp(localEvade.x, -1f, 1f) * 18f * _evadeLeanCurrent;
                targetRot *= Quaternion.Euler(pitchTilt, 0f, rollTilt);
            }

            float t = 1f - Mathf.Exp(-turnSpeed * dt);
            root3D.rotation = Quaternion.Slerp(root3D.rotation, targetRot, t);

            if (customModelMount != null && customModelMount.gameObject.activeInHierarchy && _hasMountRestPos && HasActiveAnimator)
            {
                float crouchDip = -0.10f * _evadeLeanCurrent;
                Vector3 targetPos = _mountRestLocalPos + new Vector3(0f, crouchDip, 0f);
                customModelMount.localPosition = Vector3.Lerp(customModelMount.localPosition, targetPos, 1f - Mathf.Exp(-22f * dt));
            }
        }

        private void UpdateWalkBob(float dt)
        {
            if (HasActiveAnimator || walkBobAmplitude <= 0.0001f)
                return;

            if (_isMoving)
            {
                _bobTime += dt * walkBobFrequency;
            }
            else
            {
                _bobTime = 0f;
            }

            float yOffset = _isMoving ? Mathf.Abs(Mathf.Sin(_bobTime)) * walkBobAmplitude : 0f;
            float lerpT = 1f - Mathf.Exp(-18f * dt);

            if (IsUsingCustomSprite() && _hasSpriteRestPos)
            {
                Vector3 target = _spriteRestLocalPos + new Vector3(0f, yOffset, 0f);
                customSpriteRenderer.transform.localPosition = Vector3.Lerp(customSpriteRenderer.transform.localPosition, target, lerpT);
            }
            else if (placeholder3DRoot != null && placeholder3DRoot.activeInHierarchy && _hasPlaceholderRestPos)
            {
                Vector3 target = _placeholderRestLocalPos + new Vector3(0f, yOffset, 0f);
                placeholder3DRoot.transform.localPosition = Vector3.Lerp(placeholder3DRoot.transform.localPosition, target, lerpT);
            }
            else if (customModelMount != null && customModelMount.gameObject.activeInHierarchy && _hasMountRestPos)
            {
                Vector3 target = _mountRestLocalPos + new Vector3(0f, yOffset, 0f);
                customModelMount.localPosition = Vector3.Lerp(customModelMount.localPosition, target, lerpT);
            }
        }

        private void UpdateSwordSwing(float dt)
        {
            if (!_isSwinging || swordPivot == null)
                return;

            _swingTimer -= dt;
            float duration = Mathf.Max(0.05f, swingDuration);
            float progress = 1f - Mathf.Clamp01(_swingTimer / duration);

            if (progress < 0.7f)
            {
                float arcT = Mathf.Clamp01(progress / 0.7f);
                float eased = 1f - Mathf.Pow(Mathf.Clamp01(1f - arcT), 3f);
                float angle = Mathf.Lerp(swingStartAngle, swingEndAngle, eased);
                swordPivot.localRotation = _swordRestLocalRot * Quaternion.Euler(18f, angle, -12f);
            }
            else
            {
                float returnT = Mathf.Clamp01((progress - 0.7f) / 0.3f);
                Quaternion endRot = _swordRestLocalRot * Quaternion.Euler(18f, swingEndAngle, -12f);
                swordPivot.localRotation = Quaternion.Slerp(endRot, _swordRestLocalRot, returnT);
            }

            if (_swingTimer <= 0f)
            {
                _isSwinging = false;
                swordPivot.localRotation = _swordRestLocalRot;
            }
        }

        private void UpdateHitFlash(float dt)
        {
            if (_hitFlashTimer <= 0f)
                return;

            _hitFlashTimer -= dt;
            if (_hitFlashTimer <= 0f)
            {
                _hitFlashTimer = 0f;
                ApplyRendererVisualState();
            }
        }

        private void ApplyRendererVisualState()
        {
            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();

            if (_renderers.Count == 0)
                RefreshRenderers();

            bool isFlashing = _hitFlashTimer > 0f;
            bool isFaded = _currentAlpha < 0.99f;

            for (int i = 0; i < _renderers.Count; i++)
            {
                Renderer r = _renderers[i];
                if (r == null)
                    continue;

                if (r is SpriteRenderer sr)
                {
                    if (isFlashing)
                    {
                        // Soft warm-rose/white flash keeps sprite details readable.
                        Color flashTint = Color.Lerp(Color.white, _activeFlashColor, 0.72f);
                        flashTint.a = _currentAlpha;
                        sr.color = flashTint;
                    }
                    else
                    {
                        sr.color = new Color(1f, 1f, 1f, _currentAlpha);
                    }
                    continue;
                }

                if (isFlashing)
                {
                    // Crisp Bloom-safe (RGB <= 0.65) warm-ivory/tinted emission pulse preserves sculpted
                    // low-poly fur/armor shading under moonlight & campfire URP/Lit lighting.
                    Color blended = Color.Lerp(WarmIvoryHitPulse, _activeFlashColor * 0.55f, 0.35f);
                    Color safeEmission = new Color(
                        Mathf.Clamp(blended.r, 0f, MaxSafeBloomRgb),
                        Mathf.Clamp(blended.g, 0f, MaxSafeBloomRgb),
                        Mathf.Clamp(blended.b, 0f, MaxSafeBloomRgb),
                        1f);

                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor(EmissionColorId, safeEmission);

                    // Fallback tint if the URP/Lit material hasn't enabled _EMISSION keyword.
                    Material mat = r.sharedMaterial;
                    if (mat != null && !mat.IsKeywordEnabled("_EMISSION") && mat.HasProperty(BaseColorId))
                    {
                        Color orig = mat.GetColor(BaseColorId);
                        Color flashBase = Color.Lerp(orig, safeEmission, 0.45f);
                        flashBase.r = Mathf.Clamp(flashBase.r, 0f, MaxSafeBloomRgb);
                        flashBase.g = Mathf.Clamp(flashBase.g, 0f, MaxSafeBloomRgb);
                        flashBase.b = Mathf.Clamp(flashBase.b, 0f, MaxSafeBloomRgb);
                        flashBase.a = orig.a;
                        _mpb.SetColor(BaseColorId, flashBase);
                    }

                    r.SetPropertyBlock(_mpb);
                }
                else if (isFaded)
                {
                    // Gentle Bloom-safe moonlit shimmer during dash instead of jarring solid color block.
                    r.GetPropertyBlock(_mpb);
                    float shimmer = Mathf.Clamp01(1f - _currentAlpha) * 0.28f;
                    Color dashTint = new Color(
                        Mathf.Min(shimmer * 0.9f, MaxSafeBloomRgb),
                        Mathf.Min(shimmer * 0.98f, MaxSafeBloomRgb),
                        Mathf.Min(shimmer * 1.15f, MaxSafeBloomRgb),
                        1f);
                    _mpb.SetColor(EmissionColorId, dashTint);

                    Material mat = r.sharedMaterial;
                    if (mat != null && !mat.IsKeywordEnabled("_EMISSION") && mat.HasProperty(BaseColorId))
                    {
                        Color orig = mat.GetColor(BaseColorId);
                        Color blended = Color.Lerp(orig, new Color(0.45f, 0.56f, 0.62f, orig.a), Mathf.Clamp01(1f - _currentAlpha) * 0.45f);
                        _mpb.SetColor(BaseColorId, blended);
                    }
                    r.SetPropertyBlock(_mpb);
                }
                else
                {
                    r.SetPropertyBlock(null);
                }
            }
        }
    }
}
