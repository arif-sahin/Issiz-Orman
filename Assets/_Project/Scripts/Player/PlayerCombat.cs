using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using IssizOrman.Visuals;

namespace IssizOrman.Player
{
    /// <summary>
    /// Handles Alp's 4-stage AnimationEvent-driven 3-hit Great Sword combo (Sweep -> Backhand -> Heavy Finisher),
    /// soft-magnet aim assist (+/-18 deg), 2-layer SwordBase-to-SwordTip Bloom-safe ribbon + sweeping crescent VFX,
    /// directional hit sparks, deferred post-HitStop enemy knockback, Kut Blessing modifiers,
    /// and the unlockable active skill Kut Darbesi (RMB / F).
    /// </summary>
    public class PlayerCombat : MonoBehaviour
    {
        [Header("Base Sword Stats")]
        public int damage = 24;
        public float cooldown = 0.30f;
        public float attackDuration = 0.15f;
        public float range = 2.75f;
        public float arcDegrees = 115f;
        public float closeGraceRadius = 0.85f;
        public LayerMask hitLayerMask = ~0;

        [Header("3-Hit Combo & Aim Assist")]
        public float comboResetWindow = 0.62f;
        public float inputBufferWindow = 0.34f;
        [Tooltip("Soft target-magnet cone half-angle in degrees toward the nearest in-range enemy ahead.")]
        public float softMagnetMaxAngle = 18f;

        [Header("Modular Equipment (v2.0 D07)")]
        [Tooltip("Optional starting weapon (leave null in legacy scenes for backwards-compatible armed sword; assign Weapon_Unarmed for awakening scenes).")]
        public WeaponDefinition startingWeapon;
        [Tooltip("Optional starting off-hand item (e.g., OffHand_KalkanShield on Hand_L socket).")]
        public OffHandDefinition startingOffHand;
        [Tooltip("Textured URP crescent alpha map (auto-loads Resources/VFX/Tex_SlashCrescent_URP if unassigned).")]
        public Texture2D slashCrescentTexture;
        [Tooltip("Textured URP sword ribbon alpha map (auto-loads Resources/VFX/Tex_SlashRibbon_URP if unassigned).")]
        public Texture2D slashRibbonTexture;

        [Header("Unlockable Active Skill — Kut Darbesi (RMB / F)")]
        public int activeSkillBaseDamage = 62;
        public float activeSkillCooldown = 5.5f;
        public float activeSkillCastDuration = 0.48f;
        public float activeSkillMoveLockDuration = 0.30f;
        public float activeSkillRange = 5.2f;
        public float activeSkillArcDegrees = 115f;
        public float activeSkillCloseGraceRadius = 1.35f;
        public float activeSkillKnockbackScale = 2.6f;
        public float activeSkillVisualDuration = 0.36f;

        [Header("Slash & Trail Visuals (Bloom-Safe Orhun Palette)")]
        [Tooltip("Optional child transform displaying the slash arc. Auto-generated if unassigned.")]
        public Transform slashArcTransform;
        [Tooltip("Outer visual radius of the procedural crescent (~1.35x hero silhouette).")]
        public float slashVisualOuterRadius = 1.38f;
        public float slashVisualInnerRadius = 1.06f;
        [Tooltip("Optional soft radial glow texture (Tex_SoftGlowParticle) for directional hit sparks.")]
        public Texture2D softGlowParticleTexture;
        [Tooltip("Moonlight steel tint for Steps 1-2 (strictly capped RGB <= 0.65, alpha <= 0.45).")]
        public Color slashArcColor = new Color(0.58f, 0.55f, 0.48f, 0.40f);
        [Tooltip("Ancient ember gold tint for Step 3 Heavy Finisher (strictly capped RGB <= 0.65, alpha <= 0.45).")]
        public Color finisherSlashColor = new Color(0.65f, 0.50f, 0.26f, 0.45f);
        [Tooltip("Rune turquoise tint for Kut Darbesi (strictly capped RGB <= 0.65, alpha <= 0.45).")]
        public Color kutSkillWaveColor = new Color(0.30f, 0.64f, 0.60f, 0.45f);
        [Tooltip("Rune turquoise tint during Yel Adımı post-dash surge (strictly capped RGB <= 0.65, alpha <= 0.45).")]
        public Color yelSurgeSlashColor = new Color(0.30f, 0.64f, 0.60f, 0.45f);

        [Header("References")]
        public CharacterVisualRig visualRig;

        public bool IsAttacking { get; private set; }
        public bool IsCastingSkill => _skillCastTimer > 0f;
        public int CurrentComboStep { get; private set; }
        public float DamageMultiplier { get; set; } = 1f;
        public Vector3 LastAimDirection { get; private set; } = Vector3.forward;

        public int ActiveAttackToken => _hasArmedAttack ? _activeAttackToken : 0;
        public bool CanDashCancel => !_hasArmedAttack || _comboCancelOpened;

        public WeaponDefinition EquippedWeapon => _equippedWeapon;
        public OffHandDefinition EquippedOffHand => _equippedOffHand;
        public bool HasArmedWeapon => _equippedWeapon == null || _equippedWeapon.isArmed;
        public bool HasWeaponSlashVfx => _equippedWeapon == null || _equippedWeapon.hasSlashVfx;
        public float OffHandDamageReduction => _equippedOffHand != null ? Mathf.Clamp(_equippedOffHand.passiveDamageReduction, 0f, 0.65f) : 0f;

        public KutBlessingType ActiveKutBlessing { get; private set; } = KutBlessingType.None;
        public bool IsActiveSkillUnlocked { get; private set; }
        public bool IsActiveSkillReady => IsActiveSkillUnlocked && _activeSkillCooldownTimer <= 0f;
        public float ActiveSkillCooldownRemaining => _activeSkillCooldownTimer;
        public float ActiveSkillCooldownDuration => activeSkillCooldown;
        public float ActiveSkillCooldownNormalized => activeSkillCooldown > 0.001f
            ? Mathf.Clamp01(_activeSkillCooldownTimer / activeSkillCooldown)
            : 0f;
        public bool HasPostDashSurge => _postDashDamageTimer > 0f;
        public int FangDamageBonusCount { get; private set; }

        public event Action<KutBlessingType> OnKutBlessingChanged;
        public event Action<bool> OnActiveSkillUnlockedChanged;
        public event Action<float, float> OnActiveSkillCooldownChanged;
        public event Action OnActiveSkillCast;
        public event Action<WeaponDefinition> OnWeaponEquipped;
        public event Action<OffHandDefinition> OnOffHandEquipped;

        private const float MaxSafeRgbChannel = 0.65f;
        private const float MaxSafeSparkRgbChannel = 0.62f;
        private const float MaxSafeAlpha = 0.45f;

        private const int SlashArcSegments = 18;
        private const int MaxRibbonSamples = 16;
        private const float SwordRibbonLifetime = 0.105f;
        private const float SwordRibbonMinStepDistance = 0.03f;
        private const float SwordRibbonMaxSingleFrameJump = 1.65f;
        private const int MaxPendingKnockbacks = 12;

        private static readonly Color WarmIvoryHitFlashColor = new Color(0.62f, 0.56f, 0.46f, 1f);

        private struct ComboStepSpec
        {
            public int BaseDamage;
            public float ArcDegrees;
            public float Cooldown;
            public float VisualDuration;
            public float SweepSign;
            public float LungeDistance;
            public float LungeDuration;
            public float HitStopDuration;
            public float CameraBumpMagnitude;
            public float ShakeIntensity;
            public float ShakeDuration;
            public float KnockbackScale;
            public float DeferredKnockbackDist;
            public float RangeBonus;
            public float FallbackSwingStart;
            public float FallbackHitImpact;
            public float FallbackSwingEnd;
            public float FallbackComboCancel;
            public float MaxDuration;
            public bool IsFinisher;
        }

        private static readonly ComboStepSpec[] ComboSpecs =
        {
            // Step 1: Great Sword Horizontal Sweep (Right -> Left)
            new ComboStepSpec
            {
                BaseDamage = 24,
                ArcDegrees = 115f,
                Cooldown = 0.30f,
                VisualDuration = 0.15f,
                SweepSign = 1f,
                LungeDistance = 0.25f,
                LungeDuration = 0.085f,
                HitStopDuration = 0.040f,
                CameraBumpMagnitude = 0.12f,
                ShakeIntensity = 0.11f,
                ShakeDuration = 0.09f,
                KnockbackScale = 1.0f,
                DeferredKnockbackDist = 0.24f,
                RangeBonus = 0f,
                FallbackSwingStart = 0.06f,
                FallbackHitImpact = 0.12f,
                FallbackSwingEnd = 0.19f,
                FallbackComboCancel = 0.22f,
                MaxDuration = 0.48f,
                IsFinisher = false
            },
            // Step 2: Great Sword Backhand Sweep (Left -> Right)
            new ComboStepSpec
            {
                BaseDamage = 28,
                ArcDegrees = 130f,
                Cooldown = 0.32f,
                VisualDuration = 0.155f,
                SweepSign = -1f,
                LungeDistance = 0.30f,
                LungeDuration = 0.090f,
                HitStopDuration = 0.048f,
                CameraBumpMagnitude = 0.15f,
                ShakeIntensity = 0.14f,
                ShakeDuration = 0.10f,
                KnockbackScale = 1.15f,
                DeferredKnockbackDist = 0.32f,
                RangeBonus = 0.10f,
                FallbackSwingStart = 0.07f,
                FallbackHitImpact = 0.14f,
                FallbackSwingEnd = 0.21f,
                FallbackComboCancel = 0.24f,
                MaxDuration = 0.52f,
                IsFinisher = false
            },
            // Step 3: Heavy Finisher Cleave (Ancient Ember Gold)
            new ComboStepSpec
            {
                BaseDamage = 44,
                ArcDegrees = 155f,
                Cooldown = 0.48f,
                VisualDuration = 0.18f,
                SweepSign = 1f,
                LungeDistance = 0.45f,
                LungeDuration = 0.100f,
                HitStopDuration = 0.070f,
                CameraBumpMagnitude = 0.21f,
                ShakeIntensity = 0.20f,
                ShakeDuration = 0.14f,
                KnockbackScale = 1.85f,
                DeferredKnockbackDist = 0.62f,
                RangeBonus = 0.30f,
                FallbackSwingStart = 0.11f,
                FallbackHitImpact = 0.20f,
                FallbackSwingEnd = 0.31f,
                FallbackComboCancel = 0.35f,
                MaxDuration = 0.70f,
                IsFinisher = true
            }
        };

        private struct RibbonSlice
        {
            public Vector3 BaseWorld;
            public Vector3 TipWorld;
            public float Age;
        }

        private struct PendingKnockback
        {
            public NavMeshAgent Agent;
            public HealthComponent Health;
            public Vector3 Direction;
            public float TotalDistance;
            public float Duration;
            public float Elapsed;
            public float Moved;
            public bool Active;
        }

        private Texture2D _fallbackSparkTexture;
        private Material _sharedSparkMaterial;
        private Material _crescentVfxMaterial;
        private Material _ribbonVfxMaterial;

        private WeaponDefinition _equippedWeapon;
        private OffHandDefinition _equippedOffHand;

        private readonly Collider[] _hitBuffer = new Collider[64];
        private readonly HashSet<IDamageable> _hitTargetsThisSwing = new HashSet<IDamageable>();
        private readonly PendingKnockback[] _pendingKnockbacks = new PendingKnockback[MaxPendingKnockbacks];

        // Dynamic sweeping crescent buffers (zero-GC)
        private readonly Color[] _slashDynamicColors = new Color[(SlashArcSegments + 1) * 2];

        // 2-Layer SwordBase <-> SwordTip ribbon buffers (zero-GC)
        private readonly RibbonSlice[] _ribbonSlices = new RibbonSlice[MaxRibbonSamples];
        private readonly Vector3[] _ribbonVerts = new Vector3[MaxRibbonSamples * 2];
        private readonly Vector2[] _ribbonUvs = new Vector2[MaxRibbonSamples * 2];
        private readonly Color[] _ribbonColors = new Color[MaxRibbonSamples * 2];
        private readonly int[] _ribbonTris = new int[(MaxRibbonSamples - 1) * 6];
        private int _ribbonSliceCount;

        private HealthComponent _health;
        private PlayerController _playerController;
        private MeshFilter _slashMeshFilter;
        private Renderer _slashRenderer;
        private Mesh[] _comboSlashMeshes;
        private Mesh _activeSlashMesh;
        private Material _sharedVfxMaterial;
        private MaterialPropertyBlock _slashMpb;

        private Transform _swordRibbonTransform;
        private Mesh _swordRibbonMesh;
        private MeshRenderer _swordRibbonRenderer;
        private bool _swordRibbonEmitting;
        private Color _swordRibbonTint = new Color(0.58f, 0.55f, 0.48f, 0.40f);

        private Transform _skillWaveTransform;
        private Renderer _skillWaveRenderer;
        private Mesh _skillWaveMesh;
        private MaterialPropertyBlock _skillWaveMpb;
        private Vector3 _skillWaveStartWorldPos;
        private Vector3 _skillWaveDirection = Vector3.forward;
        private float _skillWaveTimer;

        private ParticleSystem _hitSparksPs;
        private TrailRenderer _swordTipTrail;
        private Transform _boundSwordTip;

        // Cached AnimationEvent detection on active AnimatorController (zero per-frame allocations)
        private RuntimeAnimatorController _checkedEventController;
        private bool _controllerHasCombatAnimEvents;

        // 4-stage armed attack lifecycle state
        private int _nextAttackToken;
        private int _activeAttackToken;
        private bool _hasArmedAttack;
        private bool _armedIsSkill;
        private int _armedComboStep;
        private Vector3 _armedAimDirection = Vector3.forward;
        private float _armedElapsed;
        private bool _swingStarted;
        private bool _hitImpactFired;
        private bool _swingEnded;
        private bool _comboCancelOpened;
        private float _fallbackSwingStartTime;
        private float _fallbackHitImpactTime;
        private float _fallbackSwingEndTime;
        private float _fallbackComboCancelTime;
        private float _maxArmedDuration;

        // Slash visual sweep timers (decoupled from attack arming so crescent plays cleanly at HitImpact!)
        private float _slashVisualTimer;
        private float _activeVisualDuration = 0.15f;
        private float _slashSweepSign = 1f;
        private bool _slashIsFinisher;
        private Color _activeSlashTint = new Color(0.58f, 0.55f, 0.48f, 0.40f);

        // Cooldowns, combo window & input buffer
        private float _cooldownTimer;
        private float _comboResetTimer;
        private float _bufferedAttackTimer;
        private Vector3 _bufferedAimDirection = Vector3.forward;

        private float _activeSkillCooldownTimer;
        private float _skillCastTimer;
        private float _lastCooldownToastTime = -10f;

        private float _postDashDamageTimer;
        private float _postDashEvasionTimer;
        private bool _ownsEvasionInvulnerability;

        private bool _subscribedToGameManager;
        private bool _subscribedToController;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            _health = GetComponent<HealthComponent>();
            _playerController = GetComponent<PlayerController>();
            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();

            _slashMpb = new MaterialPropertyBlock();
            _skillWaveMpb = new MaterialPropertyBlock();

            EnsureSlashArcVisual();
            EnsureSwordRibbonVisual();
            EnsureSkillWaveVisual();
            EnsureHitSparksSystem();
            HideSlashArc();
            HideSkillWave();
        }

        private void OnEnable()
        {
            TrySubscribeGameManager();
            TrySubscribeController();
            if (_health != null)
            {
                _health.OnDamaged += HandleOwnerDamaged;
            }
        }

        private void Start()
        {
            TrySubscribeGameManager();
            TrySubscribeController();

            if (startingWeapon != null && _equippedWeapon == null)
            {
                EquipWeapon(startingWeapon, playFeedback: false);
            }
            if (startingOffHand != null && _equippedOffHand == null)
            {
                EquipOffHand(startingOffHand, playFeedback: false);
            }

            EnsureSwordTipTrail();
            RefreshControllerAnimEventSupport();
        }

        /// <summary>
        /// Modularly equips a WeaponDefinition (Unarmed, 1H Sword, etc.), swapping full-body
        /// AnimatorOverrideController, right-hand visual socket, combat timings, and slash palette.
        /// </summary>
        public void EquipWeapon(WeaponDefinition weapon, bool playFeedback = true)
        {
            DisarmActiveAttack();
            ClearSwordTrails();
            CurrentComboStep = 0;
            _comboResetTimer = 0f;

            _equippedWeapon = weapon;
            if (weapon != null)
            {
                damage = Mathf.Max(1, weapon.baseDamage);
                range = Mathf.Max(1.0f, weapon.baseRange);
                closeGraceRadius = Mathf.Max(0.4f, weapon.closeGraceRadius);
                comboResetWindow = Mathf.Max(0.25f, weapon.comboResetWindow);
                slashArcColor = ClampSafeVfxColor(weapon.slashArcColor, MaxSafeAlpha);
                finisherSlashColor = ClampSafeVfxColor(weapon.finisherSlashColor, MaxSafeAlpha);
            }

            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();

            visualRig?.EquipWeaponVisual(weapon);

            // Force re-binding of AnimationEvent support and SwordTip TrailRenderer on new weapon
            _checkedEventController = null;
            _boundSwordTip = null;
            _swordTipTrail = null;
            RefreshControllerAnimEventSupport();
            EnsureSwordTipTrail();

            if (playFeedback && weapon != null && weapon.isArmed)
            {
                if (weapon.equipClip != null)
                {
                    AudioManager.Instance?.PlayOneShotExternal(weapon.equipClip, 0.85f, 1.0f);
                }
                else
                {
                    AudioManager.Instance?.PlayWeaponEquip();
                }
            }

            OnWeaponEquipped?.Invoke(weapon);
        }

        /// <summary>
        /// Modularly equips an off-hand item (e.g., Kalkan Shield) onto LeftHand/OffHandSocket.
        /// </summary>
        public void EquipOffHand(OffHandDefinition offHand, bool playFeedback = true)
        {
            if (offHand != null && offHand.category == OffHandCategory.Shield &&
                _equippedWeapon != null && !_equippedWeapon.allowOffHandShield)
            {
                return;
            }

            _equippedOffHand = offHand;
            if (_health != null)
            {
                _health.DamageReduction = OffHandDamageReduction;
            }

            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();

            visualRig?.EquipOffHandVisual(offHand);
            _checkedEventController = null;
            RefreshControllerAnimEventSupport();

            if (playFeedback && offHand != null)
            {
                if (offHand.equipClip != null)
                    AudioManager.Instance?.PlayOneShotExternal(offHand.equipClip, 0.82f, 1.0f);
                else
                    AudioManager.Instance?.PlayWeaponEquip();
            }

            OnOffHandEquipped?.Invoke(offHand);
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.OnDamaged -= HandleOwnerDamaged;
            }

            ClearPostDashEvasion();
            DisarmActiveAttack();
            ClearPendingKnockbacks();

            if (_subscribedToGameManager && GameManager.Instance != null)
            {
                GameManager.Instance.OnKutDamageMultiplierGranted -= HandleKutDamageMultiplierGranted;
                GameManager.Instance.OnRunStarted -= HandleRunStarted;
            }
            _subscribedToGameManager = false;

            if (_subscribedToController && _playerController != null)
            {
                _playerController.OnDashEnded -= HandleDashEnded;
            }
            _subscribedToController = false;
        }

        private void OnDestroy()
        {
            if (_sharedVfxMaterial != null)
            {
                Destroy(_sharedVfxMaterial);
                _sharedVfxMaterial = null;
            }
            if (_crescentVfxMaterial != null)
            {
                Destroy(_crescentVfxMaterial);
                _crescentVfxMaterial = null;
            }
            if (_ribbonVfxMaterial != null)
            {
                Destroy(_ribbonVfxMaterial);
                _ribbonVfxMaterial = null;
            }
            if (_sharedSparkMaterial != null)
            {
                Destroy(_sharedSparkMaterial);
                _sharedSparkMaterial = null;
            }
            if (_fallbackSparkTexture != null)
            {
                Destroy(_fallbackSparkTexture);
                _fallbackSparkTexture = null;
            }
            if (_comboSlashMeshes != null)
            {
                for (int i = 0; i < _comboSlashMeshes.Length; i++)
                {
                    if (_comboSlashMeshes[i] != null)
                        Destroy(_comboSlashMeshes[i]);
                }
                _comboSlashMeshes = null;
            }
            if (_swordRibbonMesh != null)
            {
                Destroy(_swordRibbonMesh);
                _swordRibbonMesh = null;
            }
            if (_skillWaveMesh != null)
            {
                Destroy(_skillWaveMesh);
                _skillWaveMesh = null;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            if (_cooldownTimer > 0f)
                _cooldownTimer = Mathf.Max(0f, _cooldownTimer - dt);

            if (_skillCastTimer > 0f)
                _skillCastTimer = Mathf.Max(0f, _skillCastTimer - dt);

            if (_activeSkillCooldownTimer > 0f)
            {
                _activeSkillCooldownTimer = Mathf.Max(0f, _activeSkillCooldownTimer - dt);
                OnActiveSkillCooldownChanged?.Invoke(_activeSkillCooldownTimer, ActiveSkillCooldownNormalized);
            }

            if (_postDashDamageTimer > 0f)
                _postDashDamageTimer = Mathf.Max(0f, _postDashDamageTimer - dt);

            if (_postDashEvasionTimer > 0f)
            {
                _postDashEvasionTimer -= dt;
                if (_postDashEvasionTimer <= 0f)
                {
                    ClearPostDashEvasion();
                }
            }

            if (_comboResetTimer > 0f && !_hasArmedAttack)
            {
                _comboResetTimer -= dt;
                if (_comboResetTimer <= 0f)
                {
                    _comboResetTimer = 0f;
                    CurrentComboStep = 0;
                }
            }

            UpdateArmedAttackFallbackTimers(dt);
            UpdateDeferredKnockbacks(dt);

            if (_slashVisualTimer > 0f)
            {
                _slashVisualTimer -= dt;
                UpdateSlashArcVisual();

                if (_slashVisualTimer <= 0f)
                {
                    _slashVisualTimer = 0f;
                    HideSlashArc();
                }
            }

            if (_skillWaveTimer > 0f)
            {
                _skillWaveTimer -= dt;
                UpdateSkillWaveVisual();

                if (_skillWaveTimer <= 0f)
                {
                    _skillWaveTimer = 0f;
                    HideSkillWave();
                }
            }

            if (_bufferedAttackTimer > 0f)
            {
                _bufferedAttackTimer -= dt;
                // Defensive Dash-Cancel always wins over combo chaining when both are buffered
                bool dashWaiting = _playerController != null && _playerController.HasBufferedDash;
                bool canChainNow = !dashWaiting && (
                    (!_hasArmedAttack && _cooldownTimer <= 0f && !IsCastingSkill) ||
                    (_hasArmedAttack && _comboCancelOpened && !_armedIsSkill));
                if (canChainNow)
                {
                    _bufferedAttackTimer = 0f;
                    ExecuteAttack(_bufferedAimDirection);
                }
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            UpdateSwordRibbonMesh(dt);
        }

        // =====================================================================
        // Kut Blessings & Run Upgrades
        // =====================================================================

        /// <summary>
        /// Applies the player's chosen 1-of-3 Kut Blessing for the current run.
        /// </summary>
        public void ApplyKutBlessing(KutBlessingType blessing)
        {
            if (blessing == KutBlessingType.None)
                return;

            ActiveKutBlessing = blessing;

            switch (blessing)
            {
                case KutBlessingType.BozkurtKeskinligi:
                    ApplyDamageMultiplier(KutBlessingCatalog.BozkurtDamageMultiplier);
                    break;

                case KutBlessingType.YelAdimi:
                    if (_playerController == null)
                        _playerController = GetComponent<PlayerController>();

                    _playerController?.SetAgilityBuff(
                        KutBlessingCatalog.YelAdimiMoveSpeedMultiplier,
                        KutBlessingCatalog.YelAdimiDashCooldownMultiplier
                    );
                    TrySubscribeController();
                    break;

                case KutBlessingType.KutDarbesi:
                    IsActiveSkillUnlocked = true;
                    _activeSkillCooldownTimer = 0f;
                    OnActiveSkillUnlockedChanged?.Invoke(true);
                    OnActiveSkillCooldownChanged?.Invoke(0f, 0f);
                    break;
            }

            OnKutBlessingChanged?.Invoke(ActiveKutBlessing);
        }

        /// <summary>
        /// Applies a repeatable Çakal Dişi sword damage upgrade for the current run.
        /// </summary>
        public void ApplyFangDamageUpgrade(float multiplier = KutBlessingCatalog.DamageExchangeMultiplier)
        {
            if (multiplier <= 0f)
                return;

            FangDamageBonusCount++;
            ApplyDamageMultiplier(multiplier);
        }

        /// <summary>
        /// Resets all run-scoped Kut blessings, active skills, timers, armed attacks, and VFX cleanly.
        /// </summary>
        public void ResetRunCombatState()
        {
            ClearPostDashEvasion();
            DisarmActiveAttack();
            ClearPendingKnockbacks();

            DamageMultiplier = 1f;
            ActiveKutBlessing = KutBlessingType.None;
            IsActiveSkillUnlocked = false;
            FangDamageBonusCount = 0;

            CurrentComboStep = 0;
            IsAttacking = false;
            _cooldownTimer = 0f;
            _slashVisualTimer = 0f;
            _comboResetTimer = 0f;
            _bufferedAttackTimer = 0f;

            _activeSkillCooldownTimer = 0f;
            _skillCastTimer = 0f;
            _skillWaveTimer = 0f;
            _postDashDamageTimer = 0f;
            _postDashEvasionTimer = 0f;

            HideSlashArc();
            HideSkillWave();
            ClearSwordTrails();

            _playerController?.ResetRunBuffs();

            OnKutBlessingChanged?.Invoke(ActiveKutBlessing);
            OnActiveSkillUnlockedChanged?.Invoke(false);
            OnActiveSkillCooldownChanged?.Invoke(0f, 0f);
        }

        /// <summary>
        /// Called by PlayerController when Space dash-cancel triggers so trails stop, stale tokens clear,
        /// and no late swing hit can fire mid-dash.
        /// </summary>
        public void CancelActiveAttackForDash()
        {
            _bufferedAttackTimer = 0f;
            _skillCastTimer = 0f;
            _cooldownTimer = 0f;
            StopSwordTrailEmission();
            DisarmActiveAttack();
        }

        // =====================================================================
        // Primary Combo Attack & Active Skill Entry Points
        // =====================================================================

        /// <summary>
        /// Attempts a sword slash aimed in world XZ aimDirection (falls back to active pointer/mouse projection).
        /// Buffers clicks received during active swing / before ComboCancelOpen for snappy 3-hit chaining.
        /// </summary>
        public void TryAttack(Vector3 aimDirection)
        {
            if (_health != null && _health.IsDead)
                return;

            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            if (IsCastingSkill && !_comboCancelOpened)
                return;

            Vector3 resolvedDir = ResolveAimDirection(aimDirection);

            if (_hasArmedAttack)
            {
                if (_comboCancelOpened && !_armedIsSkill)
                {
                    _bufferedAttackTimer = 0f;
                    ExecuteAttack(resolvedDir);
                    return;
                }

                // Buffer combo click smoothly once swing has started or close to cancel window.
                if (_swingStarted || (_fallbackComboCancelTime - _armedElapsed) <= Mathf.Max(0.18f, inputBufferWindow))
                {
                    _bufferedAttackTimer = Mathf.Max(0.12f, inputBufferWindow);
                    _bufferedAimDirection = resolvedDir;
                }
                return;
            }

            if (_cooldownTimer > 0f)
            {
                if (_cooldownTimer <= Mathf.Max(0.08f, inputBufferWindow))
                {
                    _bufferedAttackTimer = inputBufferWindow;
                    _bufferedAimDirection = resolvedDir;
                }
                return;
            }

            _bufferedAttackTimer = 0f;
            ExecuteAttack(resolvedDir);
        }

        /// <summary>
        /// Attempts to cast the unlockable active skill Kut Darbesi (triggered via RMB / F from PlayerController).
        /// Returns true if the skill successfully activated.
        /// </summary>
        public bool TryActiveSkill(Vector3 aimDirection)
        {
            if (!IsActiveSkillUnlocked || !HasArmedWeapon)
                return false;

            if (_health != null && _health.IsDead)
                return false;

            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return false;

            if (IsCastingSkill || (_hasArmedAttack && !_comboCancelOpened))
                return false;

            if (_activeSkillCooldownTimer > 0f)
            {
                if (Time.unscaledTime - _lastCooldownToastTime >= 1.1f)
                {
                    _lastCooldownToastTime = Time.unscaledTime;
                    GameManager.Instance?.ShowToast($"Kut Darbesi hazırlanıyor ({_activeSkillCooldownTimer:0.0} sn)");
                }
                return false;
            }

            _comboResetTimer = 0f;
            Vector3 resolvedDir = ResolveAimDirection(aimDirection);
            ExecuteActiveSkill(resolvedDir);
            return true;
        }

        /// <summary>
        /// Projects an explicit screen position (from Mouse, Touch, or Device Simulator Pointer)
        /// onto the player's horizontal XZ ground plane.
        /// </summary>
        public Vector3 GetPointerAimDirection(Vector2 screenPos, Vector3 fallbackDirection)
        {
            Camera cam = Camera.main;
            if (cam != null && !float.IsNaN(screenPos.x) && !float.IsNaN(screenPos.y))
            {
                Ray ray = cam.ScreenPointToRay(screenPos);
                Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, transform.position.y, 0f));

                if (groundPlane.Raycast(ray, out float enter) && enter > 0f)
                {
                    Vector3 worldPoint = ray.GetPoint(enter);
                    Vector3 delta = worldPoint - transform.position;
                    delta.y = 0f;
                    if (delta.sqrMagnitude > 0.01f)
                        return delta.normalized;
                }
            }

            fallbackDirection.y = 0f;
            return fallbackDirection.sqrMagnitude > 0.001f ? fallbackDirection.normalized : transform.forward;
        }

        /// <summary>
        /// Projects the current active pointer (Mouse, Touchscreen primaryTouch, or Pointer.current)
        /// onto the player's horizontal XZ plane.
        /// </summary>
        public Vector3 GetMouseAimDirection(Vector3 fallbackDirection)
        {
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
            {
                return GetPointerAimDirection(Touchscreen.current.primaryTouch.position.ReadValue(), fallbackDirection);
            }

            if (Mouse.current != null)
            {
                return GetPointerAimDirection(Mouse.current.position.ReadValue(), fallbackDirection);
            }

            if (Pointer.current != null)
            {
                return GetPointerAimDirection(Pointer.current.position.ReadValue(), fallbackDirection);
            }

            fallbackDirection.y = 0f;
            return fallbackDirection.sqrMagnitude > 0.001f ? fallbackDirection.normalized : transform.forward;
        }

        // =====================================================================
        // AnimationEvent Callbacks (Forwarded by HeroAnimationEventRelay)
        // =====================================================================

        public void HandleAnimEvent_SwingStart() => OnAnimEvent_SwingStart(_activeAttackToken);
        public void HandleAnimEvent_HitImpact() => OnAnimEvent_HitImpact(_activeAttackToken);
        public void HandleAnimEvent_SwingEnd() => OnAnimEvent_SwingEnd(_activeAttackToken);
        public void HandleAnimEvent_ComboCancelOpen() => OnAnimEvent_ComboCancelOpen(_activeAttackToken);

        public void OnAnimEvent_SwingStart(int attackToken)
        {
            if (!_hasArmedAttack || attackToken <= 0 || attackToken != _activeAttackToken || _swingStarted)
                return;

            // Stale cross-fade guard: ignore events arriving within the first 20ms from an outgoing blended-out clip.
            if (_armedElapsed < 0.02f)
                return;

            ExecuteSwingStartInternal();
        }

        public void OnAnimEvent_HitImpact(int attackToken)
        {
            if (!_hasArmedAttack || attackToken <= 0 || attackToken != _activeAttackToken || _hitImpactFired)
                return;

            // Stale cross-fade guard: outgoing blended-out clips cannot trigger an instant hit on frame 0-2.
            if (_armedElapsed < 0.045f)
                return;

            ExecuteHitImpactInternal();
        }

        public void OnAnimEvent_SwingEnd(int attackToken)
        {
            if (!_hasArmedAttack || attackToken <= 0 || attackToken != _activeAttackToken || _swingEnded)
                return;

            // Outgoing clip SwingEnd cannot close a newly armed swing that hasn't even started swinging.
            if (!_swingStarted)
                return;

            ExecuteSwingEndInternal();
        }

        public void OnAnimEvent_ComboCancelOpen(int attackToken)
        {
            if (!_hasArmedAttack || attackToken <= 0 || attackToken != _activeAttackToken || _comboCancelOpened)
                return;

            // Outgoing clip ComboCancelOpen cannot prematurely open cancel before this swing's impact fires.
            if (!_hitImpactFired)
                return;

            ExecuteComboCancelOpenInternal();
        }

        // =====================================================================
        // 4-Stage Attack Arming & Stage Execution
        // =====================================================================

        private ComboStepSpec ResolveComboSpec(int step1Based)
        {
            int idx = Mathf.Clamp(step1Based - 1, 0, ComboSpecs.Length - 1);
            ComboStepSpec fallback = ComboSpecs[idx];

            if (_equippedWeapon != null && _equippedWeapon.comboSteps != null && idx < _equippedWeapon.comboSteps.Length)
            {
                WeaponComboStepSpec w = _equippedWeapon.comboSteps[idx];
                return new ComboStepSpec
                {
                    BaseDamage = Mathf.Max(1, w.baseDamage),
                    ArcDegrees = Mathf.Max(45f, w.arcDegrees),
                    Cooldown = Mathf.Max(0.18f, w.fallbackComboCancel),
                    VisualDuration = idx == 2 ? 0.21f : 0.16f,
                    SweepSign = w.sweepSign >= 0f ? 1f : -1f,
                    LungeDistance = w.lungeDistance,
                    LungeDuration = Mathf.Max(0.05f, w.lungeDuration),
                    HitStopDuration = w.hitStopDuration,
                    CameraBumpMagnitude = idx == 2 ? 0.19f : (idx == 1 ? 0.13f : 0.10f),
                    ShakeIntensity = idx == 2 ? 0.18f : (idx == 1 ? 0.11f : 0.08f),
                    ShakeDuration = idx == 2 ? 0.14f : 0.09f,
                    KnockbackScale = Mathf.Max(0.25f, w.knockbackScale),
                    DeferredKnockbackDist = Mathf.Max(0f, w.deferredKnockbackDistance),
                    RangeBonus = w.rangeBonus,
                    FallbackSwingStart = Mathf.Max(0.03f, w.fallbackSwingStart),
                    FallbackHitImpact = Mathf.Max(0.06f, w.fallbackHitImpact),
                    FallbackSwingEnd = Mathf.Max(0.10f, w.fallbackSwingEnd),
                    FallbackComboCancel = Mathf.Max(0.14f, w.fallbackComboCancel),
                    MaxDuration = Mathf.Max(0.35f, w.maxSafetyDuration),
                    IsFinisher = idx == 2
                };
            }

            // Respect Inspector base damage & arc overrides when no WeaponDefinition is assigned
            float dmgRatio = ComboSpecs[0].BaseDamage > 0 ? (float)damage / ComboSpecs[0].BaseDamage : 1f;
            fallback.BaseDamage = Mathf.Max(1, Mathf.RoundToInt(fallback.BaseDamage * dmgRatio));
            if (idx == 0 && arcDegrees > 20f)
                fallback.ArcDegrees = arcDegrees;
            return fallback;
        }

        private void ExecuteAttack(Vector3 resolvedDir)
        {
            if (_health != null && _health.IsDead)
                return;

            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            bool continuingCombo = (_hasArmedAttack && !_armedIsSkill && CurrentComboStep >= 1 && CurrentComboStep < 3) ||
                                   (_comboResetTimer > 0f && CurrentComboStep >= 1 && CurrentComboStep < 3);
            int nextStep = continuingCombo ? CurrentComboStep + 1 : 1;

            CurrentComboStep = nextStep;
            ComboStepSpec spec = ResolveComboSpec(nextStep);

            Vector3 magnetDir = ApplySoftMagnetAim(resolvedDir, range + spec.RangeBonus);
            LastAimDirection = magnetDir;

            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();

            RefreshControllerAnimEventSupport();
            EnsureSwordTipTrail();

            // Arm attack token and sync to HeroAnimationEventRelay
            int token = ++_nextAttackToken;
            _activeAttackToken = token;
            _hasArmedAttack = true;
            _armedIsSkill = false;
            _armedComboStep = nextStep;
            _armedAimDirection = magnetDir;
            _armedElapsed = 0f;
            _swingStarted = false;
            _hitImpactFired = false;
            _swingEnded = false;
            _comboCancelOpened = false;

            if (_controllerHasCombatAnimEvents)
            {
                // Generous safety fallback timers so real AnimationEvents always drive exact blade frames,
                // while guaranteeing zero soft-locks if a clip is ever missing an event.
                float scale = nextStep == 3 ? 1.25f : (nextStep == 2 ? 1.06f : 1.0f);
                _fallbackSwingStartTime = 0.28f * scale;
                _fallbackHitImpactTime = 0.48f * scale;
                _fallbackSwingEndTime = 0.70f * scale;
                _fallbackComboCancelTime = 0.78f * scale;
                _maxArmedDuration = 1.15f * scale;
            }
            else
            {
                _fallbackSwingStartTime = spec.FallbackSwingStart;
                _fallbackHitImpactTime = spec.FallbackHitImpact;
                _fallbackSwingEndTime = spec.FallbackSwingEnd;
                _fallbackComboCancelTime = spec.FallbackComboCancel;
                _maxArmedDuration = spec.MaxDuration;
            }

            _cooldownTimer = Mathf.Max(spec.Cooldown, _fallbackComboCancelTime);
            _comboResetTimer = nextStep < 3 ? comboResetWindow : 0f;
            IsAttacking = true;

            _slashSweepSign = spec.SweepSign;
            _slashIsFinisher = spec.IsFinisher;
            _activeVisualDuration = spec.VisualDuration;
            _activeSlashTint = ResolveActiveSlashTint(spec.IsFinisher, isSkill: false);

            if (_slashMeshFilter != null && _comboSlashMeshes != null && (nextStep - 1) < _comboSlashMeshes.Length)
            {
                _activeSlashMesh = _comboSlashMeshes[nextStep - 1];
                _slashMeshFilter.sharedMesh = _activeSlashMesh;
            }

            // Stop any lingering trail from a previous swing during wind-up (trail starts on SwingStart!)
            StopSwordTrailEmission();

            // Guardrail #6: Lock facing and plant feet (MoveSpeed = 0f) until ComboCancelOpen releases it.
            _playerController?.ClearAttackLunge();
            _playerController?.LockFacing(magnetDir, _fallbackComboCancelTime);
            _playerController?.ApplyTemporaryMoveLock(_fallbackComboCancelTime);

            visualRig?.AnimationEventRelay?.SetActiveAttackToken(token);
            visualRig?.SnapFacingImmediate(magnetDir);
            visualRig?.SetFacing(magnetDir);
            visualRig?.TriggerAttackSwing(nextStep);
        }

        private void ExecuteActiveSkill(Vector3 resolvedDir)
        {
            Vector3 magnetDir = ApplySoftMagnetAim(resolvedDir, activeSkillRange);
            LastAimDirection = magnetDir;
            _bufferedAttackTimer = 0f;

            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();

            RefreshControllerAnimEventSupport();
            EnsureSwordTipTrail();

            int token = ++_nextAttackToken;
            _activeAttackToken = token;
            _hasArmedAttack = true;
            _armedIsSkill = true;
            _armedComboStep = 3;
            _armedAimDirection = magnetDir;
            _armedElapsed = 0f;
            _swingStarted = false;
            _hitImpactFired = false;
            _swingEnded = false;
            _comboCancelOpened = false;

            if (_controllerHasCombatAnimEvents)
            {
                _fallbackSwingStartTime = 0.44f;
                _fallbackHitImpactTime = 0.72f;
                _fallbackSwingEndTime = 0.98f;
                _fallbackComboCancelTime = 1.08f;
                _maxArmedDuration = 1.45f;
            }
            else
            {
                _fallbackSwingStartTime = 0.12f;
                _fallbackHitImpactTime = 0.22f;
                _fallbackSwingEndTime = 0.34f;
                _fallbackComboCancelTime = 0.38f;
                _maxArmedDuration = 0.68f;
            }

            _activeSkillCooldownTimer = Mathf.Max(0.5f, activeSkillCooldown);
            _skillCastTimer = Mathf.Max(0.24f, _fallbackComboCancelTime);
            _cooldownTimer = Mathf.Max(_cooldownTimer, _skillCastTimer);
            IsAttacking = true;

            _activeSlashTint = ResolveActiveSlashTint(isFinisher: false, isSkill: true);
            StopSwordTrailEmission();

            float lockDur = Mathf.Max(activeSkillMoveLockDuration, _fallbackComboCancelTime);
            _playerController?.ClearAttackLunge();
            _playerController?.LockFacing(magnetDir, lockDur);
            _playerController?.ApplyTemporaryMoveLock(lockDur);

            visualRig?.AnimationEventRelay?.SetActiveAttackToken(token);
            visualRig?.SnapFacingImmediate(magnetDir);
            visualRig?.SetFacing(magnetDir);
            visualRig?.TriggerSkill();

            OnActiveSkillCast?.Invoke();
            OnActiveSkillCooldownChanged?.Invoke(_activeSkillCooldownTimer, 1f);
        }

        private void UpdateArmedAttackFallbackTimers(float dt)
        {
            if (!_hasArmedAttack)
                return;

            _armedElapsed += dt;

            if (!_swingStarted && _armedElapsed >= _fallbackSwingStartTime)
            {
                ExecuteSwingStartInternal();
            }

            if (!_hitImpactFired && _armedElapsed >= _fallbackHitImpactTime)
            {
                ExecuteHitImpactInternal();
            }

            if (!_swingEnded && _armedElapsed >= _fallbackSwingEndTime)
            {
                ExecuteSwingEndInternal();
            }

            if (!_comboCancelOpened && _armedElapsed >= _fallbackComboCancelTime)
            {
                ExecuteComboCancelOpenInternal();
            }

            if (_hasArmedAttack && _armedElapsed >= _maxArmedDuration)
            {
                DisarmActiveAttack();
            }
        }

        private void ExecuteSwingStartInternal()
        {
            if (!_hasArmedAttack || _swingStarted)
                return;

            _swingStarted = true;

            if (HasWeaponSlashVfx || _armedIsSkill)
            {
                Color trailTint = _armedIsSkill
                    ? ResolveActiveSlashTint(false, true)
                    : _activeSlashTint;
                StartSwordTrailEmission(trailTint);
            }

            if (_armedIsSkill)
            {
                AudioManager.Instance?.PlayKutSkillSwing();
                _playerController?.TriggerAttackLunge(_armedAimDirection, 0.20f, 0.09f);
            }
            else
            {
                ComboStepSpec spec = ResolveComboSpec(_armedComboStep);
                if (_equippedWeapon != null && _equippedWeapon.swingClips != null && _equippedWeapon.swingClips.Length > 0)
                {
                    AudioClip clip = _equippedWeapon.swingClips[(_armedComboStep - 1) % _equippedWeapon.swingClips.Length];
                    if (clip != null)
                        AudioManager.Instance?.PlayOneShotExternal(clip, _armedComboStep == 3 ? 0.90f : 0.76f, _armedComboStep == 3 ? 0.90f : UnityEngine.Random.Range(0.95f, 1.07f));
                    else
                        AudioManager.Instance?.PlaySwordSwing(_armedComboStep);
                }
                else
                {
                    AudioManager.Instance?.PlaySwordSwing(_armedComboStep);
                }
                _playerController?.TriggerAttackLunge(_armedAimDirection, spec.LungeDistance, spec.LungeDuration);
            }
        }

        private void ExecuteHitImpactInternal()
        {
            if (!_hasArmedAttack || _hitImpactFired)
                return;

            if (!_swingStarted)
            {
                ExecuteSwingStartInternal();
            }

            _hitImpactFired = true;

            if (_armedIsSkill)
            {
                ShowSkillWave(_armedAimDirection);
                PerformSkillShockwaveHitCheck(_armedAimDirection);
            }
            else
            {
                ComboStepSpec spec = ResolveComboSpec(_armedComboStep);
                if (HasWeaponSlashVfx)
                {
                    ShowSlashArc(_armedAimDirection, spec.IsFinisher);
                }
                PerformSlashHitCheck(_armedAimDirection, spec, _armedComboStep);
            }
        }

        private void ExecuteSwingEndInternal()
        {
            if (!_hasArmedAttack || _swingEnded)
                return;

            if (!_hitImpactFired)
            {
                ExecuteHitImpactInternal();
            }

            _swingEnded = true;
            IsAttacking = false;
            StopSwordTrailEmission();
        }

        private void ExecuteComboCancelOpenInternal()
        {
            if (!_hasArmedAttack || _comboCancelOpened)
                return;

            if (!_swingEnded)
            {
                ExecuteSwingEndInternal();
            }

            _comboCancelOpened = true;
            _cooldownTimer = 0f;
            _skillCastTimer = 0f;
            _comboResetTimer = (!_armedIsSkill && _armedComboStep < 3) ? comboResetWindow : 0f;
            _playerController?.ClearTemporaryMoveLock();
            DisarmActiveAttack();
        }

        private void HandleOwnerDamaged(int amount, Vector3 hitDirection, GameObject source)
        {
            if (!_hasArmedAttack)
                return;

            // Refund 75% of Kut Darbesi cooldown if interrupted before HitImpact actually landed.
            if (_armedIsSkill && !_hitImpactFired && _activeSkillCooldownTimer > 0f)
            {
                _activeSkillCooldownTimer *= 0.25f;
                OnActiveSkillCooldownChanged?.Invoke(_activeSkillCooldownTimer, ActiveSkillCooldownNormalized);
            }

            // AnyState -> Hit interrupts active Attack/Skill state so AnimationEvents will never fire;
            // disarm immediately to prevent 0.86-1.16s movement/attack freeze and phantom ghost swings.
            DisarmActiveAttack();
            _cooldownTimer = Mathf.Min(_cooldownTimer, 0.14f);
            _skillCastTimer = 0f;
            _bufferedAttackTimer = 0f;
            _playerController?.ClearTemporaryMoveLock();
            _playerController?.ClearAttackLunge();
        }

        private void DisarmActiveAttack()
        {
            _hasArmedAttack = false;
            _activeAttackToken = 0;
            _armedIsSkill = false;
            _armedElapsed = 0f;
            _swingStarted = false;
            _hitImpactFired = false;
            _swingEnded = false;
            _comboCancelOpened = false;
            IsAttacking = false;
            StopSwordTrailEmission();
            visualRig?.AnimationEventRelay?.ClearActiveAttackToken();
        }

        private void RefreshControllerAnimEventSupport()
        {
            Animator anim = visualRig != null ? visualRig.HeroAnimator : null;
            RuntimeAnimatorController ctrl = anim != null ? anim.runtimeAnimatorController : null;
            if (ctrl == _checkedEventController)
                return;

            _checkedEventController = ctrl;
            _controllerHasCombatAnimEvents = false;

            if (ctrl == null)
                return;

            AnimationClip[] clips = ctrl.animationClips;
            if (clips == null)
                return;

            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip == null)
                    continue;

                AnimationEvent[] events = clip.events;
                if (events == null)
                    continue;

                for (int e = 0; e < events.Length; e++)
                {
                    if (string.Equals(events[e].functionName, "AnimEvent_HitImpact", StringComparison.Ordinal))
                    {
                        _controllerHasCombatAnimEvents = true;
                        return;
                    }
                }
            }
        }

        // =====================================================================
        // Aim Resolution, Soft Magnet (+/-18 deg) & Hit Detection
        // =====================================================================

        private Vector3 ResolveAimDirection(Vector3 aimDirection)
        {
            Vector3 resolvedDir = aimDirection;
            resolvedDir.y = 0f;
            if (resolvedDir.sqrMagnitude < 0.0001f)
            {
                return GetMouseAimDirection(LastAimDirection);
            }

            return resolvedDir.normalized;
        }

        private Vector3 ApplySoftMagnetAim(Vector3 rawAimDir, float effectiveRange)
        {
            float maxAngle = Mathf.Clamp(softMagnetMaxAngle, 0f, 35f);
            if (maxAngle <= 0.5f)
                return rawAimDir;

            float searchRadius = effectiveRange + 0.65f;
            Vector3 origin = transform.position + Vector3.up * 0.9f;
            int count = Physics.OverlapSphereNonAlloc(
                origin,
                searchRadius,
                _hitBuffer,
                hitLayerMask,
                QueryTriggerInteraction.Ignore
            );

            Vector3 bestDir = rawAimDir;
            float bestScore = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                Collider col = _hitBuffer[i];
                if (col == null || col.transform.IsChildOf(transform))
                    continue;

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable == null)
                    continue;

                HealthComponent targetHealth = col.GetComponentInParent<HealthComponent>();
                if (targetHealth != null && targetHealth.IsDead)
                    continue;

                Vector3 closestPoint = SafeClosestPoint(col, origin);
                Vector3 toTarget = closestPoint - transform.position;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;
                if (dist < 0.15f || dist > searchRadius)
                    continue;

                Vector3 dirToTarget = toTarget / dist;
                float angle = Vector3.Angle(rawAimDir, dirToTarget);
                if (angle > maxAngle)
                    continue;

                // Prefer living enemies (HealthComponent) and closer targets within the +/-18 deg cone.
                float priorityBias = targetHealth != null ? 0f : 1.5f;
                float score = dist + angle * 0.04f + priorityBias;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestDir = dirToTarget;
                }
            }

            return bestDir;
        }

        private void PerformSlashHitCheck(Vector3 aimDir, ComboStepSpec spec, int comboStep)
        {
            _hitTargetsThisSwing.Clear();

            float effectiveRange = range + spec.RangeBonus;
            Vector3 origin = transform.position + Vector3.up * 0.9f;
            int count = Physics.OverlapSphereNonAlloc(
                origin,
                effectiveRange,
                _hitBuffer,
                hitLayerMask,
                QueryTriggerInteraction.Ignore
            );

            float halfArc = spec.ArcDegrees * 0.5f;
            float totalMult = Mathf.Max(0.1f, DamageMultiplier);

            bool bozkurtFinisherCrit = spec.IsFinisher && ActiveKutBlessing == KutBlessingType.BozkurtKeskinligi;
            if (bozkurtFinisherCrit)
            {
                totalMult *= KutBlessingCatalog.BozkurtFinisherBonusMultiplier;
            }

            if (HasPostDashSurge)
            {
                totalMult *= KutBlessingCatalog.YelAdimiPostDashDamageMultiplier;
            }

            int finalDamage = Mathf.Max(1, Mathf.RoundToInt(spec.BaseDamage * totalMult));
            float knockback = bozkurtFinisherCrit ? spec.KnockbackScale * 1.25f : spec.KnockbackScale;
            float deferredKnockDist = bozkurtFinisherCrit ? spec.DeferredKnockbackDist * 1.25f : spec.DeferredKnockbackDist;
            Color sparkTint = ResolveSparkTint(spec.IsFinisher, isSkill: false);

            bool landedAnyHit = false;
            Vector3 averageImpactDir = Vector3.zero;
            int hitCount = 0;

            for (int i = 0; i < count; i++)
            {
                Collider col = _hitBuffer[i];
                if (col == null || col.transform.IsChildOf(transform))
                    continue;

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable == null || _hitTargetsThisSwing.Contains(damageable))
                    continue;

                Vector3 closestPoint = SafeClosestPoint(col, origin);
                Vector3 toTarget = closestPoint - transform.position;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;

                if (dist > closeGraceRadius)
                {
                    float angle = Vector3.Angle(aimDir, toTarget / Mathf.Max(0.0001f, dist));
                    if (angle > halfArc)
                        continue;
                }

                _hitTargetsThisSwing.Add(damageable);
                Vector3 hitDir = dist > 0.01f ? (toTarget / dist) : aimDir;
                if (damageable.TakeDamage(finalDamage, hitDir * knockback, gameObject))
                {
                    landedAnyHit = true;
                    averageImpactDir += hitDir;
                    hitCount++;

                    Vector3 sparkPos = closestPoint;
                    sparkPos.y = Mathf.Clamp(sparkPos.y, transform.position.y + 0.55f, transform.position.y + 1.45f);
                    SpawnDirectionalHitSparks(sparkPos, hitDir, sparkTint);

                    CharacterVisualRig targetRig = col.GetComponentInParent<CharacterVisualRig>();
                    if (targetRig != null)
                    {
                        targetRig.TriggerHitFlash(WarmIvoryHitFlashColor, 0.08f);
                    }

                    EnqueueDeferredKnockback(col, hitDir, deferredKnockDist, 0.075f);
                }
            }

            if (landedAnyHit)
            {
                Vector3 impactDir = hitCount > 0 && averageImpactDir.sqrMagnitude > 0.001f
                    ? averageImpactDir.normalized
                    : aimDir;

                // Layer 2 (+ Layer 3 resonance on Step 3) plays immediately via PlayOneShot unaffected by HitStop timeScale.
                if (_equippedWeapon != null && _equippedWeapon.hitClips != null && _equippedWeapon.hitClips.Length > 0)
                {
                    AudioClip hitClip = _equippedWeapon.hitClips[UnityEngine.Random.Range(0, _equippedWeapon.hitClips.Length)];
                    if (hitClip != null)
                        AudioManager.Instance?.PlayOneShotExternal(hitClip, comboStep == 3 ? 0.92f : 0.80f, UnityEngine.Random.Range(0.92f, 1.08f));
                    if (comboStep >= 3 && HasArmedWeapon)
                        AudioManager.Instance?.PlayFinisherResonance(isKutSkill: false);
                }
                else
                {
                    AudioManager.Instance?.PlayHitImpact(comboStep, isKutSkill: false);
                }

                float hitStop = bozkurtFinisherCrit ? 0.085f : spec.HitStopDuration;
                float bumpMag = bozkurtFinisherCrit ? Mathf.Min(0.22f, spec.CameraBumpMagnitude + 0.02f) : spec.CameraBumpMagnitude;
                float shakeIntensity = bozkurtFinisherCrit ? spec.ShakeIntensity * 1.15f : spec.ShakeIntensity;

                TriggerSafeHitStop(hitStop);
                CameraFollow3D.Instance?.AddImpactFeedback(impactDir, bumpMag, shakeIntensity, spec.ShakeDuration, 0.14f);
            }
        }

        private void PerformSkillShockwaveHitCheck(Vector3 aimDir)
        {
            _hitTargetsThisSwing.Clear();

            Vector3 origin = transform.position + aimDir * 0.65f + Vector3.up * 0.9f;
            int count = Physics.OverlapSphereNonAlloc(
                origin,
                activeSkillRange,
                _hitBuffer,
                hitLayerMask,
                QueryTriggerInteraction.Ignore
            );

            float halfArc = activeSkillArcDegrees * 0.5f;
            float totalMult = Mathf.Max(0.1f, DamageMultiplier);
            if (HasPostDashSurge)
            {
                totalMult *= KutBlessingCatalog.YelAdimiPostDashDamageMultiplier;
            }

            int finalDamage = Mathf.Max(1, Mathf.RoundToInt(activeSkillBaseDamage * totalMult));
            Color sparkTint = ResolveSparkTint(isFinisher: false, isSkill: true);

            bool landedAnyHit = false;
            Vector3 averageImpactDir = Vector3.zero;
            int hitCount = 0;

            for (int i = 0; i < count; i++)
            {
                Collider col = _hitBuffer[i];
                if (col == null || col.transform.IsChildOf(transform))
                    continue;

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable == null || _hitTargetsThisSwing.Contains(damageable))
                    continue;

                Vector3 closestPoint = SafeClosestPoint(col, origin);
                Vector3 toTarget = closestPoint - transform.position;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;

                if (dist > activeSkillRange + 0.55f)
                    continue;

                if (dist > activeSkillCloseGraceRadius)
                {
                    float angle = Vector3.Angle(aimDir, toTarget / Mathf.Max(0.0001f, dist));
                    if (angle > halfArc)
                        continue;
                }

                _hitTargetsThisSwing.Add(damageable);
                Vector3 hitDir = dist > 0.01f ? (toTarget / dist) : aimDir;
                if (damageable.TakeDamage(finalDamage, hitDir * activeSkillKnockbackScale, gameObject))
                {
                    landedAnyHit = true;
                    averageImpactDir += hitDir;
                    hitCount++;

                    Vector3 sparkPos = closestPoint;
                    sparkPos.y = Mathf.Clamp(sparkPos.y, transform.position.y + 0.55f, transform.position.y + 1.45f);
                    SpawnDirectionalHitSparks(sparkPos, hitDir, sparkTint);

                    CharacterVisualRig targetRig = col.GetComponentInParent<CharacterVisualRig>();
                    if (targetRig != null)
                    {
                        targetRig.TriggerHitFlash(WarmIvoryHitFlashColor, 0.08f);
                    }

                    EnqueueDeferredKnockback(col, hitDir, 0.85f, 0.09f);
                }
            }

            if (landedAnyHit)
            {
                Vector3 impactDir = hitCount > 0 && averageImpactDir.sqrMagnitude > 0.001f
                    ? averageImpactDir.normalized
                    : aimDir;

                AudioManager.Instance?.PlayHitImpact(3, isKutSkill: true);
                TriggerSafeHitStop(0.085f);
                CameraFollow3D.Instance?.AddImpactFeedback(impactDir, 0.22f, 0.24f, 0.16f, 0.16f);
            }
            else
            {
                // Even on whiff, give crisp Orhun rune resonance + subtle directional impulse.
                AudioManager.Instance?.PlayFinisherResonance(isKutSkill: true);
                CameraFollow3D.Instance?.AddDirectionalBump(aimDir, 0.14f, 0.14f);
            }
        }

        // =====================================================================
        // Deferred Kinetic Enemy Knockback (Pops Cleanly as HitStop Releases)
        // =====================================================================

        private void EnqueueDeferredKnockback(Collider targetCollider, Vector3 hitDir, float distance, float duration)
        {
            if (targetCollider == null || distance <= 0.01f)
                return;

            NavMeshAgent agent = targetCollider.GetComponentInParent<NavMeshAgent>();
            if (agent == null || !agent.enabled || !agent.isOnNavMesh)
                return;

            HealthComponent targetHealth = targetCollider.GetComponentInParent<HealthComponent>();
            if (targetHealth != null && targetHealth.IsDead)
                return;

            // Heavier boss targets resist excessive pushback.
            bool isBossWeight = targetHealth != null && targetHealth.MaxHealth >= 200;
            float scaledDistance = isBossWeight ? distance * 0.35f : distance;

            hitDir.y = 0f;
            if (hitDir.sqrMagnitude < 0.0001f)
                return;

            // Reuse existing slot for the same agent or pick the first free slot (zero-GC).
            int slotIndex = -1;
            for (int i = 0; i < _pendingKnockbacks.Length; i++)
            {
                if (_pendingKnockbacks[i].Active && _pendingKnockbacks[i].Agent == agent)
                {
                    slotIndex = i;
                    break;
                }
                if (!_pendingKnockbacks[i].Active && slotIndex < 0)
                {
                    slotIndex = i;
                }
            }

            if (slotIndex < 0)
                slotIndex = 0;

            _pendingKnockbacks[slotIndex] = new PendingKnockback
            {
                Agent = agent,
                Health = targetHealth,
                Direction = hitDir.normalized,
                TotalDistance = scaledDistance,
                Duration = Mathf.Max(0.04f, duration),
                Elapsed = 0f,
                Moved = 0f,
                Active = true
            };
        }

        private void UpdateDeferredKnockbacks(float dt)
        {
            // Hold knockback kinetic transfer until HitStop releases so impacts feel locked-in then pop!
            if (HitStopManager.Instance != null && HitStopManager.Instance.IsHitStopping)
                return;

            const float decayRate = 4.5f;
            float normDenom = 1f - Mathf.Exp(-decayRate);

            for (int i = 0; i < _pendingKnockbacks.Length; i++)
            {
                if (!_pendingKnockbacks[i].Active)
                    continue;

                PendingKnockback item = _pendingKnockbacks[i];
                if (item.Agent == null ||
                    !item.Agent.enabled ||
                    !item.Agent.isOnNavMesh ||
                    item.Agent.isOnOffMeshLink ||
                    (item.Health != null && item.Health.IsDead))
                {
                    _pendingKnockbacks[i].Active = false;
                    continue;
                }

                item.Elapsed = Mathf.Min(item.Duration, item.Elapsed + dt);
                float u = Mathf.Clamp01(item.Elapsed / item.Duration);
                float progress = normDenom > 0.0001f ? (1f - Mathf.Exp(-decayRate * u)) / normDenom : 1f;
                float targetMoved = item.TotalDistance * Mathf.Clamp01(progress);
                float step = Mathf.Max(0f, targetMoved - item.Moved);
                item.Moved = targetMoved;

                if (step > 0.0001f)
                {
                    // Guardrail #9: Agent verified enabled & isOnNavMesh immediately above.
                    item.Agent.Move(item.Direction * step);
                }

                if (item.Elapsed >= item.Duration)
                {
                    item.Active = false;
                }

                _pendingKnockbacks[i] = item;
            }
        }

        private void ClearPendingKnockbacks()
        {
            for (int i = 0; i < _pendingKnockbacks.Length; i++)
            {
                _pendingKnockbacks[i].Active = false;
                _pendingKnockbacks[i].Agent = null;
                _pendingKnockbacks[i].Health = null;
            }
        }

        // =====================================================================
        // Event Subscriptions & Multiplier Helpers
        // =====================================================================

        private void ApplyDamageMultiplier(float multiplier)
        {
            if (multiplier <= 0f)
                return;

            TrySubscribeGameManager();
            if (GameManager.Instance != null && _subscribedToGameManager)
            {
                GameManager.Instance.GrantKutBlessing(multiplier);
            }
            else
            {
                DamageMultiplier *= multiplier;
            }
        }

        private void TrySubscribeGameManager()
        {
            if (_subscribedToGameManager || GameManager.Instance == null)
                return;

            GameManager.Instance.OnKutDamageMultiplierGranted += HandleKutDamageMultiplierGranted;
            GameManager.Instance.OnRunStarted += HandleRunStarted;
            _subscribedToGameManager = true;
        }

        private void TrySubscribeController()
        {
            if (_subscribedToController)
                return;

            if (_playerController == null)
                _playerController = GetComponent<PlayerController>();

            if (_playerController == null)
                return;

            _playerController.OnDashEnded += HandleDashEnded;
            _subscribedToController = true;
        }

        private void HandleKutDamageMultiplierGranted(float multiplier)
        {
            if (multiplier > 0f)
            {
                DamageMultiplier *= multiplier;
            }
        }

        private void HandleRunStarted()
        {
            ResetRunCombatState();
        }

        private void HandleDashEnded()
        {
            if (ActiveKutBlessing != KutBlessingType.YelAdimi)
                return;

            if (_health != null && _health.IsDead)
                return;

            _postDashDamageTimer = KutBlessingCatalog.YelAdimiPostDashDamageDuration;
            _postDashEvasionTimer = KutBlessingCatalog.YelAdimiPostDashEvasionDuration;

            if (_health != null)
            {
                _health.IsInvulnerable = true;
                _ownsEvasionInvulnerability = true;
            }
        }

        private void ClearPostDashEvasion()
        {
            _postDashEvasionTimer = 0f;
            if (_ownsEvasionInvulnerability)
            {
                _ownsEvasionInvulnerability = false;
                if (_health != null && (_playerController == null || !_playerController.IsDashing))
                {
                    _health.IsInvulnerable = false;
                }
            }
        }

        // =====================================================================
        // 2-Layer Sword Ribbon (SwordBase <-> SwordTip), Sweeping Arc & Sparks
        // =====================================================================

        private Color ResolveActiveSlashTint(bool isFinisher, bool isSkill)
        {
            if (isSkill)
                return ClampSafeVfxColor(kutSkillWaveColor, MaxSafeAlpha);

            if (isFinisher)
                return ClampSafeVfxColor(finisherSlashColor, MaxSafeAlpha);

            if (HasPostDashSurge)
                return ClampSafeVfxColor(yelSurgeSlashColor, MaxSafeAlpha);

            return ClampSafeVfxColor(slashArcColor, MaxSafeAlpha);
        }

        private Color ResolveSparkTint(bool isFinisher, bool isSkill)
        {
            Color raw = ResolveActiveSlashTint(isFinisher, isSkill);
            return new Color(
                Mathf.Clamp(raw.r, 0f, MaxSafeSparkRgbChannel),
                Mathf.Clamp(raw.g, 0f, MaxSafeSparkRgbChannel),
                Mathf.Clamp(raw.b, 0f, MaxSafeSparkRgbChannel),
                Mathf.Clamp(raw.a, 0f, MaxSafeAlpha)
            );
        }

        private void TriggerSafeHitStop(float duration)
        {
            if (duration <= 0f)
                return;

            HitStopManager manager = HitStopManager.Instance;
            if (manager == null)
            {
                manager = FindFirstObjectByType<HitStopManager>();
            }

            manager?.TriggerHitStop(duration);
        }

        private Vector3 ResolveSlashAnchorWorldPosition()
        {
            Vector3 anchor = visualRig != null
                ? visualRig.GetSlashOriginWorldPosition()
                : transform.position + Vector3.up * 1.10f;

            float minPlaneY = transform.position.y + 1.05f;
            float maxPlaneY = transform.position.y + 1.18f;
            float targetY = transform.position.y + 1.10f;

            if (visualRig != null && visualRig.SwordTipTransform != null)
            {
                float midBladeY = 0.5f * (visualRig.GetSwordBaseWorldPosition().y + visualRig.GetSwordTipWorldPosition().y);
                targetY = Mathf.Clamp(midBladeY, minPlaneY, maxPlaneY);
            }

            anchor.y = Mathf.Clamp(targetY, minPlaneY, maxPlaneY);
            return anchor;
        }

        private void ResolveClampedSwordEndpoints(out Vector3 baseWorld, out Vector3 tipWorld)
        {
            if (visualRig != null)
            {
                baseWorld = visualRig.GetSwordBaseWorldPosition();
                tipWorld = visualRig.GetSwordTipWorldPosition();
            }
            else
            {
                baseWorld = transform.position + Vector3.up * 1.05f;
                tipWorld = baseWorld + _armedAimDirection * 1.10f;
            }

            // Guard against ground-clipping spikes so ribbon stays cleanly above the forest floor.
            float minGroundSafeY = transform.position.y + 0.14f;
            if (baseWorld.y < minGroundSafeY)
                baseWorld.y = minGroundSafeY;
            if (tipWorld.y < minGroundSafeY)
                tipWorld.y = minGroundSafeY;

            // Guard against degenerate zero-length blade if sockets temporarily coincide.
            if ((tipWorld - baseWorld).sqrMagnitude < 0.04f)
            {
                Vector3 dir = _armedAimDirection.sqrMagnitude > 0.001f ? _armedAimDirection : transform.forward;
                tipWorld = baseWorld + dir.normalized * 1.05f;
            }
        }

        private static Vector3 SafeClosestPoint(Collider col, Vector3 point)
        {
            if (col == null)
                return point;
            if (col is MeshCollider mc && !mc.convex)
                return col.bounds.ClosestPoint(point);
            return col.ClosestPoint(point);
        }

        private Material CreateTexturedUrpSlashMaterial(string matName, Texture2D tex)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");

            Material mat = new Material(shader)
            {
                name = matName
            };
            mat.color = Color.white;
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", Color.white);
            if (tex != null)
            {
                mat.mainTexture = tex;
                if (mat.HasProperty("_BaseMap"))
                    mat.SetTexture("_BaseMap", tex);
            }

            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_Cull", 0f);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            return mat;
        }

        private Material GetOrCreateCrescentVfxMaterial()
        {
            if (_crescentVfxMaterial != null)
                return _crescentVfxMaterial;

            if (slashCrescentTexture == null)
                slashCrescentTexture = Resources.Load<Texture2D>("VFX/Tex_SlashCrescent_URP");

            _crescentVfxMaterial = CreateTexturedUrpSlashMaterial("SlashCrescent_URP_TexturedMat", slashCrescentTexture);
            return _crescentVfxMaterial;
        }

        private Material GetOrCreateRibbonVfxMaterial()
        {
            if (_ribbonVfxMaterial != null)
                return _ribbonVfxMaterial;

            if (slashRibbonTexture == null)
                slashRibbonTexture = Resources.Load<Texture2D>("VFX/Tex_SlashRibbon_URP");

            _ribbonVfxMaterial = CreateTexturedUrpSlashMaterial("SlashRibbon_URP_TexturedMat", slashRibbonTexture);
            return _ribbonVfxMaterial;
        }

        private Material GetOrCreateSafeVfxMaterial()
        {
            if (_sharedVfxMaterial != null)
                return _sharedVfxMaterial;

            _sharedVfxMaterial = CreateTexturedUrpSlashMaterial("SlashArc_MoonlitBronze_RuntimeMat", null);
            return _sharedVfxMaterial;
        }

        private void EnsureSwordRibbonVisual()
        {
            if (_swordRibbonTransform != null)
                return;

            GameObject ribbonObj = new GameObject("SwordRibbonVisual");
            ribbonObj.transform.SetParent(transform, false);
            ribbonObj.transform.localPosition = Vector3.zero;
            ribbonObj.transform.localRotation = Quaternion.identity;
            ribbonObj.transform.localScale = Vector3.one;

            _swordRibbonMesh = new Mesh { name = "ProceduralSwordRibbon_Safe" };
            _swordRibbonMesh.MarkDynamic();

            MeshFilter mf = ribbonObj.AddComponent<MeshFilter>();
            mf.sharedMesh = _swordRibbonMesh;

            MeshRenderer mr = ribbonObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetOrCreateRibbonVfxMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _swordRibbonTransform = ribbonObj.transform;
            _swordRibbonRenderer = mr;
            _swordRibbonRenderer.enabled = false;
        }

        private void EnsureSwordTipTrail()
        {
            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();

            Transform tip = visualRig != null ? visualRig.SwordTipTransform : null;
            if (tip == null || tip == _boundSwordTip)
                return;

            _boundSwordTip = tip;
            _swordTipTrail = tip.GetComponent<TrailRenderer>();
            if (_swordTipTrail == null)
            {
                _swordTipTrail = tip.gameObject.AddComponent<TrailRenderer>();
            }

            _swordTipTrail.time = 0.10f;
            _swordTipTrail.minVertexDistance = 0.04f;
            _swordTipTrail.startWidth = 0.14f;
            _swordTipTrail.endWidth = 0.01f;
            _swordTipTrail.numCornerVertices = 2;
            _swordTipTrail.numCapVertices = 2;
            _swordTipTrail.shadowCastingMode = ShadowCastingMode.Off;
            _swordTipTrail.receiveShadows = false;
            _swordTipTrail.sharedMaterial = GetOrCreateRibbonVfxMaterial();
            _swordTipTrail.emitting = false;
            ApplyTrailColor(slashArcColor);
        }

        private void ApplyTrailColor(Color sourceColor)
        {
            if (_swordTipTrail == null)
                return;

            Color safeStart = ClampSafeVfxColor(sourceColor, MaxSafeAlpha);
            Color safeEnd = new Color(safeStart.r * 0.72f, safeStart.g * 0.72f, safeStart.b * 0.72f, 0f);

            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(safeStart, 0f), new GradientColorKey(safeEnd, 1f) },
                new[] { new GradientAlphaKey(safeStart.a, 0f), new GradientAlphaKey(0f, 1f) }
            );
            _swordTipTrail.colorGradient = grad;
        }

        private void StartSwordTrailEmission(Color tint)
        {
            EnsureSwordTipTrail();
            EnsureSwordRibbonVisual();

            Color safeTint = ClampSafeVfxColor(tint, MaxSafeAlpha);
            _swordRibbonTint = safeTint;

            // Reset & clear both trails completely before enabling emission so no spike stretches
            // from an earlier swing, dash, or idle pose!
            _ribbonSliceCount = 0;
            if (_swordRibbonMesh != null)
                _swordRibbonMesh.Clear();
            if (_swordRibbonRenderer != null)
                _swordRibbonRenderer.enabled = false;

            // Seed slice 0 at the exact current SwingStart blade pose.
            ResolveClampedSwordEndpoints(out Vector3 baseWorld, out Vector3 tipWorld);
            _ribbonSlices[0] = new RibbonSlice
            {
                BaseWorld = baseWorld,
                TipWorld = tipWorld,
                Age = 0f
            };
            _ribbonSliceCount = 1;
            _swordRibbonEmitting = true;

            if (_swordTipTrail != null)
            {
                _swordTipTrail.emitting = false;
                _swordTipTrail.Clear();
                ApplyTrailColor(safeTint);
                _swordTipTrail.emitting = true;
            }
        }

        private void StopSwordTrailEmission()
        {
            _swordRibbonEmitting = false;
            if (_swordTipTrail != null)
            {
                _swordTipTrail.emitting = false;
            }
        }

        private void ClearSwordTrails()
        {
            _swordRibbonEmitting = false;
            _ribbonSliceCount = 0;
            if (_swordRibbonMesh != null)
                _swordRibbonMesh.Clear();
            if (_swordRibbonRenderer != null)
                _swordRibbonRenderer.enabled = false;
            if (_swordTipTrail != null)
            {
                _swordTipTrail.emitting = false;
                _swordTipTrail.Clear();
            }
        }

        private void UpdateSwordRibbonMesh(float dt)
        {
            if (_swordRibbonMesh == null || _swordRibbonRenderer == null || _swordRibbonTransform == null)
                return;

            // Age existing ribbon slices and compact expired ones in-place (zero-GC).
            int writeIdx = 0;
            for (int i = 0; i < _ribbonSliceCount; i++)
            {
                RibbonSlice s = _ribbonSlices[i];
                s.Age += dt;
                if (s.Age < SwordRibbonLifetime)
                {
                    _ribbonSlices[writeIdx++] = s;
                }
            }
            _ribbonSliceCount = writeIdx;

            if (_swordRibbonEmitting && visualRig != null)
            {
                ResolveClampedSwordEndpoints(out Vector3 baseWorld, out Vector3 tipWorld);

                // Guard against large single-frame cross-fade/teleport jumps drawing a straight spike.
                if (_ribbonSliceCount > 0)
                {
                    float jumpSqr = (tipWorld - _ribbonSlices[_ribbonSliceCount - 1].TipWorld).sqrMagnitude;
                    if (jumpSqr > SwordRibbonMaxSingleFrameJump * SwordRibbonMaxSingleFrameJump)
                    {
                        _ribbonSlices[0] = new RibbonSlice
                        {
                            BaseWorld = baseWorld,
                            TipWorld = tipWorld,
                            Age = 0f
                        };
                        _ribbonSliceCount = 1;
                        _swordRibbonRenderer.enabled = false;
                        return;
                    }
                }

                bool shouldPush = _ribbonSliceCount == 0 ||
                                  (tipWorld - _ribbonSlices[_ribbonSliceCount - 1].TipWorld).sqrMagnitude >=
                                  (SwordRibbonMinStepDistance * SwordRibbonMinStepDistance);

                if (shouldPush)
                {
                    if (_ribbonSliceCount >= MaxRibbonSamples)
                    {
                        for (int i = 1; i < MaxRibbonSamples; i++)
                        {
                            _ribbonSlices[i - 1] = _ribbonSlices[i];
                        }
                        _ribbonSliceCount = MaxRibbonSamples - 1;
                    }

                    _ribbonSlices[_ribbonSliceCount++] = new RibbonSlice
                    {
                        BaseWorld = baseWorld,
                        TipWorld = tipWorld,
                        Age = 0f
                    };
                }
            }

            if (_ribbonSliceCount < 2)
            {
                _swordRibbonRenderer.enabled = false;
                return;
            }

            Color safeTint = ClampSafeVfxColor(_swordRibbonTint, MaxSafeAlpha);
            int sliceCount = _ribbonSliceCount;
            int vertCount = sliceCount * 2;
            int quadCount = sliceCount - 1;

            for (int i = 0; i < sliceCount; i++)
            {
                RibbonSlice s = _ribbonSlices[i];
                float life = 1f - Mathf.Clamp01(s.Age / SwordRibbonLifetime);
                float u = (float)i / (sliceCount - 1);
                float fade = life * life * Mathf.Clamp01(u * 2.2f);

                int vi = i * 2;
                _ribbonVerts[vi] = _swordRibbonTransform.InverseTransformPoint(s.BaseWorld);
                _ribbonVerts[vi + 1] = _swordRibbonTransform.InverseTransformPoint(s.TipWorld);
                _ribbonUvs[vi] = new Vector2(u, 0f);
                _ribbonUvs[vi + 1] = new Vector2(u, 1f);

                // Inner hilt edge fades softly to 0 alpha; outer blade tip carries Bloom-safe sheen.
                _ribbonColors[vi] = new Color(safeTint.r * 0.72f, safeTint.g * 0.72f, safeTint.b * 0.72f, safeTint.a * fade * 0.14f);
                _ribbonColors[vi + 1] = new Color(safeTint.r, safeTint.g, safeTint.b, safeTint.a * fade);

                if (i < quadCount)
                {
                    int ti = i * 6;
                    _ribbonTris[ti] = vi;
                    _ribbonTris[ti + 1] = vi + 1;
                    _ribbonTris[ti + 2] = vi + 2;

                    _ribbonTris[ti + 3] = vi + 2;
                    _ribbonTris[ti + 4] = vi + 1;
                    _ribbonTris[ti + 5] = vi + 3;
                }
            }

            // Collapse unused trailing vertices/triangles cleanly so preallocated arrays need zero allocations.
            Vector3 collapsePos = _ribbonVerts[vertCount - 1];
            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int v = vertCount; v < _ribbonVerts.Length; v++)
            {
                _ribbonVerts[v] = collapsePos;
                _ribbonUvs[v] = Vector2.zero;
                _ribbonColors[v] = clear;
            }
            for (int t = quadCount * 6; t < _ribbonTris.Length; t++)
            {
                _ribbonTris[t] = 0;
            }

            _swordRibbonMesh.vertices = _ribbonVerts;
            _swordRibbonMesh.uv = _ribbonUvs;
            _swordRibbonMesh.colors = _ribbonColors;
            _swordRibbonMesh.triangles = _ribbonTris;
            _swordRibbonMesh.RecalculateBounds();
            _swordRibbonRenderer.enabled = true;
        }

        private void EnsureSlashArcVisual()
        {
            if (slashArcTransform != null)
            {
                _slashRenderer = slashArcTransform.GetComponentInChildren<Renderer>(true);
                _slashMeshFilter = slashArcTransform.GetComponentInChildren<MeshFilter>(true);
                if (_slashMeshFilter != null)
                    _activeSlashMesh = _slashMeshFilter.sharedMesh;
                return;
            }

            GameObject arcObj = new GameObject("SlashArcVisual");
            arcObj.transform.SetParent(transform, false);
            arcObj.transform.localPosition = new Vector3(0f, 0.95f, 0f);

            float baseOuter = Mathf.Clamp(slashVisualOuterRadius, 1.10f, 1.48f);
            float baseInner = Mathf.Clamp(slashVisualInnerRadius, 0.94f, baseOuter - 0.18f);

            _comboSlashMeshes = new Mesh[3];
            _comboSlashMeshes[0] = BuildCrescentMesh(baseInner, baseOuter, 115f, SlashArcSegments, false);
            _comboSlashMeshes[1] = BuildCrescentMesh(Mathf.Max(0.90f, baseInner - 0.04f), baseOuter + 0.05f, 130f, SlashArcSegments, false);
            _comboSlashMeshes[2] = BuildCrescentMesh(Mathf.Max(0.86f, baseInner - 0.10f), baseOuter + 0.22f, 155f, SlashArcSegments, true);

            _activeSlashMesh = _comboSlashMeshes[0];
            _slashMeshFilter = arcObj.AddComponent<MeshFilter>();
            _slashMeshFilter.sharedMesh = _activeSlashMesh;

            MeshRenderer mr = arcObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetOrCreateCrescentVfxMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            slashArcTransform = arcObj.transform;
            _slashRenderer = mr;
        }

        private void EnsureSkillWaveVisual()
        {
            if (_skillWaveTransform != null)
                return;

            GameObject waveObj = new GameObject("KutDarbesiShockwaveVisual");
            waveObj.transform.SetParent(transform, false);
            waveObj.transform.localPosition = new Vector3(0f, 0.92f, 0f);

            _skillWaveMesh = BuildSkillShockwaveMesh(1.15f, 1.95f, 118f, 22);

            MeshFilter mf = waveObj.AddComponent<MeshFilter>();
            mf.sharedMesh = _skillWaveMesh;

            MeshRenderer mr = waveObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetOrCreateSafeVfxMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            _skillWaveTransform = waveObj.transform;
            _skillWaveRenderer = mr;
        }

        private void EnsureHitSparksSystem()
        {
            if (_hitSparksPs != null)
                return;

            GameObject sparkObj = new GameObject("HitSparksVFX");
            sparkObj.transform.SetParent(transform, false);
            sparkObj.transform.localPosition = Vector3.zero;

            _hitSparksPs = sparkObj.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = _hitSparksPs.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.11f, 0.14f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.6f, 7.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.gravityModifier = 0.35f;
            main.maxParticles = 64;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.startColor = new Color(0.58f, 0.55f, 0.48f, 0.42f);

            ParticleSystem.EmissionModule emission = _hitSparksPs.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = _hitSparksPs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 30f;
            shape.radius = 0.08f;

            ParticleSystem.ColorOverLifetimeModule colOverLife = _hitSparksPs.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient fadeGrad = new Gradient();
            fadeGrad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.75f, 0.72f, 0.68f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLife.color = new ParticleSystem.MinMaxGradient(fadeGrad);

            ParticleSystem.SizeOverLifetimeModule sizeOverLife = _hitSparksPs.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));

            ParticleSystemRenderer psr = sparkObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.lengthScale = 1.65f;
                psr.velocityScale = 0.05f;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
                psr.sharedMaterial = GetOrCreateSparkMaterial();
            }
        }

        private Material GetOrCreateSparkMaterial()
        {
            if (_sharedSparkMaterial != null)
                return _sharedSparkMaterial;

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");

            _sharedSparkMaterial = new Material(shader)
            {
                name = "HeroHitSparks_Safe_RuntimeMat"
            };

            Texture2D tex = softGlowParticleTexture;
            if (tex == null)
                tex = Resources.Load<Texture2D>("Tex_SoftGlowParticle");
            if (tex == null)
                tex = GetOrCreateFallbackSparkTexture();
            if (tex != null)
            {
                if (_sharedSparkMaterial.HasProperty("_BaseMap"))
                    _sharedSparkMaterial.SetTexture("_BaseMap", tex);
                if (_sharedSparkMaterial.HasProperty("_MainTex"))
                    _sharedSparkMaterial.SetTexture("_MainTex", tex);
            }

            if (_sharedSparkMaterial.HasProperty("_Surface"))
            {
                _sharedSparkMaterial.SetFloat("_Surface", 1f);
                _sharedSparkMaterial.SetFloat("_Blend", 0f);
                _sharedSparkMaterial.SetFloat("_ZWrite", 0f);
                _sharedSparkMaterial.SetOverrideTag("RenderType", "Transparent");
                _sharedSparkMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                _sharedSparkMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                _sharedSparkMaterial.renderQueue = (int)RenderQueue.Transparent;
                _sharedSparkMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            return _sharedSparkMaterial;
        }

        private Texture2D GetOrCreateFallbackSparkTexture()
        {
            if (_fallbackSparkTexture != null)
                return _fallbackSparkTexture;

            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "Tex_SoftGlowParticle_RuntimeFallback",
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
                    float radial = Mathf.Clamp01(1f - dist);
                    float alpha = radial * radial;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _fallbackSparkTexture = tex;
            return _fallbackSparkTexture;
        }

        private void SpawnDirectionalHitSparks(Vector3 worldPos, Vector3 hitDir, Color sparkTint)
        {
            EnsureHitSparksSystem();
            if (_hitSparksPs == null)
                return;

            Vector3 dir = hitDir;
            dir.y = 0.28f;
            if (dir.sqrMagnitude < 0.001f)
                dir = Vector3.forward;

            Transform sparkTf = _hitSparksPs.transform;
            sparkTf.position = worldPos;
            sparkTf.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);

            ParticleSystem.MainModule main = _hitSparksPs.main;
            main.startColor = new Color(
                Mathf.Clamp(sparkTint.r, 0f, MaxSafeSparkRgbChannel),
                Mathf.Clamp(sparkTint.g, 0f, MaxSafeSparkRgbChannel),
                Mathf.Clamp(sparkTint.b, 0f, MaxSafeSparkRgbChannel),
                Mathf.Clamp(sparkTint.a, 0f, MaxSafeAlpha)
            );

            int burstCount = UnityEngine.Random.Range(6, 11); // 6 to 10 directional sparks
            _hitSparksPs.Emit(burstCount);
        }

        private void ShowSlashArc(Vector3 aimDir, bool isFinisher)
        {
            if (slashArcTransform == null)
                return;

            _slashVisualTimer = Mathf.Max(0.12f, _activeVisualDuration);
            slashArcTransform.gameObject.SetActive(true);
            slashArcTransform.position = ResolveSlashAnchorWorldPosition();
            float rollTilt = isFinisher ? -14f : (_slashSweepSign * 9f);
            slashArcTransform.rotation = Quaternion.LookRotation(aimDir, Vector3.up) * Quaternion.Euler(isFinisher ? 8f : 0f, 0f, rollTilt);
            slashArcTransform.localScale = Vector3.one;
            UpdateSlashArcVisual();
        }

        private void UpdateSlashArcVisual()
        {
            if (slashArcTransform == null)
                return;

            float duration = Mathf.Max(0.10f, _activeVisualDuration);
            float elapsed = Mathf.Clamp(duration - _slashVisualTimer, 0f, duration);
            float progress = Mathf.Clamp01(elapsed / duration);

            // Fast angular sweep across crescent (~0.08s) followed by crisp trailing fade (~0.07s).
            float sweepHead = Mathf.Clamp01(elapsed / Mathf.Max(0.055f, duration * 0.52f));
            float sweepTail = Mathf.Clamp01((elapsed - duration * 0.28f) / Mathf.Max(0.055f, duration * 0.72f));

            float scaleBoost = Mathf.Lerp(0.94f, _slashIsFinisher ? 1.14f : 1.08f, sweepHead);
            slashArcTransform.localScale = new Vector3(scaleBoost, 1f, scaleBoost);

            Color safeTint = ClampSafeVfxColor(_activeSlashTint, MaxSafeAlpha);
            bool appliedVertexSweep = false;

            if (_activeSlashMesh != null && _activeSlashMesh.vertexCount == _slashDynamicColors.Length)
            {
                Color innerColor = new Color(safeTint.r * 0.70f, safeTint.g * 0.65f, safeTint.b * 0.60f, 0f);
                for (int i = 0; i <= SlashArcSegments; i++)
                {
                    float uRaw = (float)i / SlashArcSegments;
                    // Attack1 (SweepSign > 0): sweep Right -> Left (1 -> 0); Attack2 (SweepSign < 0): Left -> Right (0 -> 1).
                    float uSweep = _slashSweepSign >= 0f ? (1f - uRaw) : uRaw;

                    float headMask = Mathf.Clamp01((sweepHead - uSweep + 0.22f) / 0.22f);
                    float tailMask = Mathf.Clamp01((uSweep - sweepTail + 0.36f) / 0.36f);
                    // Guardrail #3: Strictly clamp Sin(u * PI) to [0, 1] before fractional Pow.
                    float tipTaper = Mathf.Clamp01(Mathf.Sin(uRaw * Mathf.PI));
                    float taperAlpha = Mathf.Pow(tipTaper, 0.5f);

                    float outerAlpha = safeTint.a * headMask * tailMask * taperAlpha;
                    outerAlpha = Mathf.Clamp(outerAlpha, 0f, MaxSafeAlpha);

                    int vi = i * 2;
                    _slashDynamicColors[vi] = innerColor;
                    _slashDynamicColors[vi + 1] = new Color(safeTint.r, safeTint.g, safeTint.b, outerAlpha);
                }

                _activeSlashMesh.colors = _slashDynamicColors;
                appliedVertexSweep = true;
            }

            if (_slashRenderer != null)
            {
                float fade = (1f - progress) * (1f - progress);
                if (_slashRenderer is SpriteRenderer sr)
                {
                    sr.color = new Color(safeTint.r, safeTint.g, safeTint.b, safeTint.a * fade);
                }
                else
                {
                    Color mpbColor = appliedVertexSweep
                        ? Color.white
                        : new Color(safeTint.r, safeTint.g, safeTint.b, safeTint.a * fade);
                    _slashRenderer.GetPropertyBlock(_slashMpb);
                    _slashMpb.SetColor(BaseColorId, mpbColor);
                    _slashMpb.SetColor(ColorId, mpbColor);
                    _slashRenderer.SetPropertyBlock(_slashMpb);
                }
            }
        }

        private void HideSlashArc()
        {
            if (slashArcTransform != null)
                slashArcTransform.gameObject.SetActive(false);
        }

        private void ShowSkillWave(Vector3 aimDir)
        {
            EnsureSkillWaveVisual();
            if (_skillWaveTransform == null)
                return;

            _skillWaveDirection = aimDir.normalized;
            _skillWaveStartWorldPos = ResolveSlashAnchorWorldPosition();
            _skillWaveTimer = Mathf.Max(0.16f, activeSkillVisualDuration);

            _skillWaveTransform.gameObject.SetActive(true);
            _skillWaveTransform.position = _skillWaveStartWorldPos;
            _skillWaveTransform.rotation = Quaternion.LookRotation(_skillWaveDirection, Vector3.up);
            _skillWaveTransform.localScale = new Vector3(0.82f, 1f, 0.72f);
            UpdateSkillWaveVisual();
        }

        private void UpdateSkillWaveVisual()
        {
            if (_skillWaveTransform == null)
                return;

            float duration = Mathf.Max(0.16f, activeSkillVisualDuration);
            float progress = 1f - Mathf.Clamp01(_skillWaveTimer / duration);
            float eased = 1f - (1f - progress) * (1f - progress);

            float travelDist = Mathf.Lerp(0.15f, activeSkillRange * 0.62f, eased);
            _skillWaveTransform.position = _skillWaveStartWorldPos + _skillWaveDirection * travelDist;
            _skillWaveTransform.rotation = Quaternion.LookRotation(_skillWaveDirection, Vector3.up);

            float widthScale = Mathf.Lerp(0.85f, 1.62f, eased);
            float depthScale = Mathf.Lerp(0.75f, 1.38f, eased);
            _skillWaveTransform.localScale = new Vector3(widthScale, 1f, depthScale);

            if (_skillWaveRenderer != null)
            {
                // Guardrail #3: Clamp Sin input strictly to [0, 1] before fractional Pow to eliminate NaN HDR Bloom risk.
                float pulse = Mathf.Clamp01(Mathf.Sin(progress * Mathf.PI));
                float fade = (1f - progress) * Mathf.Pow(pulse, 0.35f);
                Color safeTint = ClampSafeVfxColor(kutSkillWaveColor, MaxSafeAlpha);
                Color c = new Color(safeTint.r, safeTint.g, safeTint.b, safeTint.a * Mathf.Clamp01(fade * 1.35f));

                _skillWaveRenderer.GetPropertyBlock(_skillWaveMpb);
                _skillWaveMpb.SetColor(BaseColorId, c);
                _skillWaveMpb.SetColor(ColorId, c);
                _skillWaveRenderer.SetPropertyBlock(_skillWaveMpb);
            }
        }

        private void HideSkillWave()
        {
            if (_skillWaveTransform != null)
                _skillWaveTransform.gameObject.SetActive(false);
        }

        private static Color ClampSafeVfxColor(Color color, float maxAlpha)
        {
            return new Color(
                Mathf.Clamp(color.r, 0f, MaxSafeRgbChannel),
                Mathf.Clamp(color.g, 0f, MaxSafeRgbChannel),
                Mathf.Clamp(color.b, 0f, MaxSafeRgbChannel),
                Mathf.Clamp(color.a, 0f, Mathf.Min(MaxSafeAlpha, maxAlpha))
            );
        }

        private static Mesh BuildCrescentMesh(float innerRadius, float outerRadius, float totalAngleDeg, int segments, bool isFinisher)
        {
            Mesh mesh = new Mesh { name = isFinisher ? "ProceduralSlashCrescent_Finisher" : "ProceduralSlashCrescent_Safe" };
            mesh.MarkDynamic();

            int vertCount = (segments + 1) * 2;
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color[] colors = new Color[vertCount];
            int[] tris = new int[segments * 6];

            float startRad = -totalAngleDeg * 0.5f * Mathf.Deg2Rad;
            float endRad = totalAngleDeg * 0.5f * Mathf.Deg2Rad;

            // Strictly Bloom-safe vertex colors (RGB <= 0.65, alpha <= 0.45) so URP Bloom never blows out.
            Color outerBladeEdge = isFinisher
                ? new Color(0.65f, 0.50f, 0.26f, 0.45f)
                : new Color(0.58f, 0.55f, 0.48f, 0.40f);
            Color innerTrail = isFinisher
                ? new Color(0.54f, 0.36f, 0.16f, 0.0f)
                : new Color(0.46f, 0.36f, 0.24f, 0.0f);

            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float angle = Mathf.Lerp(startRad, endRad, t);
                float sin = Mathf.Sin(angle);
                float cos = Mathf.Cos(angle);

                // Guardrail #3: Clamp Sin(t * PI) to [0, 1] before Pow(0.5f) so float32 Sin(PI) never yields NaN.
                float tipTaper = Mathf.Clamp01(Mathf.Sin(t * Mathf.PI));
                float rInner = Mathf.Lerp(outerRadius - 0.03f, innerRadius, tipTaper);
                float rOuter = outerRadius;

                int vi = i * 2;
                verts[vi] = new Vector3(sin * rInner, 0f, cos * rInner);
                verts[vi + 1] = new Vector3(sin * rOuter, 0f, cos * rOuter);
                uvs[vi] = new Vector2(t, 0f);
                uvs[vi + 1] = new Vector2(t, 1f);

                Color cInner = innerTrail;
                cInner.a = 0f;

                Color cOuter = outerBladeEdge;
                cOuter.a = outerBladeEdge.a * Mathf.Pow(tipTaper, 0.5f);

                colors[vi] = cInner;
                colors[vi + 1] = cOuter;

                if (i < segments)
                {
                    int ti = i * 6;
                    tris[ti] = vi;
                    tris[ti + 1] = vi + 1;
                    tris[ti + 2] = vi + 2;

                    tris[ti + 3] = vi + 2;
                    tris[ti + 4] = vi + 1;
                    tris[ti + 5] = vi + 3;
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildSkillShockwaveMesh(float innerRadius, float outerRadius, float totalAngleDeg, int segments)
        {
            Mesh mesh = new Mesh { name = "ProceduralKutShockwave_Safe" };
            int vertCount = (segments + 1) * 2;
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color[] colors = new Color[vertCount];
            int[] tris = new int[segments * 6];

            float startRad = -totalAngleDeg * 0.5f * Mathf.Deg2Rad;
            float endRad = totalAngleDeg * 0.5f * Mathf.Deg2Rad;

            // Dual-tone Orhun rune-turquoise & ember-gold shockwave, strictly Bloom-safe (RGB <= 0.65, alpha <= 0.45).
            Color outerTurquoise = new Color(0.30f, 0.64f, 0.60f, 0.45f);
            Color innerEmberGold = new Color(0.62f, 0.46f, 0.22f, 0.0f);

            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float angle = Mathf.Lerp(startRad, endRad, t);
                float sin = Mathf.Sin(angle);
                float cos = Mathf.Cos(angle);

                // Guardrail #3: Clamp Sin(t * PI) to [0, 1] before Pow(0.45f).
                float tipTaper = Mathf.Clamp01(Mathf.Sin(t * Mathf.PI));
                float rInner = Mathf.Lerp(outerRadius - 0.08f, innerRadius, tipTaper);
                float rOuter = outerRadius + 0.20f * tipTaper;

                int vi = i * 2;
                verts[vi] = new Vector3(sin * rInner, -0.06f, cos * rInner);
                verts[vi + 1] = new Vector3(sin * rOuter, 0.06f, cos * rOuter);
                uvs[vi] = new Vector2(t, 0f);
                uvs[vi + 1] = new Vector2(t, 1f);

                Color cInner = innerEmberGold;
                cInner.a = 0f;

                Color cOuter = Color.Lerp(innerEmberGold, outerTurquoise, Mathf.Clamp01(0.35f + 0.65f * tipTaper));
                cOuter.a = outerTurquoise.a * Mathf.Pow(tipTaper, 0.45f);

                colors[vi] = cInner;
                colors[vi + 1] = cOuter;

                if (i < segments)
                {
                    int ti = i * 6;
                    tris[ti] = vi;
                    tris[ti + 1] = vi + 1;
                    tris[ti + 2] = vi + 2;

                    tris[ti + 3] = vi + 2;
                    tris[ti + 4] = vi + 1;
                    tris[ti + 5] = vi + 3;
                }
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
