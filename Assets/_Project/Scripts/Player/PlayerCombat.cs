using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using IssizOrman.Visuals;

namespace IssizOrman.Player
{
    /// <summary>
    /// Coordinates Alp's deterministic 3-hit melee combo (via MeleeComboStateMachine),
    /// stylized Bloom-safe slash/ribbon/spark VFX (via SwordSlashVfxController),
    /// soft-magnet aim assist (+/-18 deg), hit detection, deferred post-HitStop knockback,
    /// modular weapon/off-hand equipping, Kut Blessings, and the unlockable Kut Darbesi active skill.
    /// </summary>
    public class PlayerCombat : MonoBehaviour
    {
        [Header("Base Sword Stats")]
        public int damage = 24;
        public float cooldown = 0.30f;
        public float attackDuration = 0.14f;
        public float range = 2.65f;
        public float arcDegrees = 120f;
        public float closeGraceRadius = 0.88f;
        public LayerMask hitLayerMask = ~0;

        [Header("3-Hit Combo & Aim Assist")]
        public float comboResetWindow = 0.62f;
        public float inputBufferWindow = 0.30f;
        [Tooltip("Soft target-magnet cone half-angle in degrees toward the nearest in-range enemy ahead.")]
        public float softMagnetMaxAngle = 18f;

        [Header("Modular Equipment (v2.0 D07)")]
        [Tooltip("Starting weapon definition (Weapon_1HSword_Relic for ForestPath_Main, Weapon_Unarmed for awakening scenes).")]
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
        public float activeSkillCastDuration = 0.62f;
        public float activeSkillMoveLockDuration = 0.44f;
        public float activeSkillRange = 5.2f;
        public float activeSkillArcDegrees = 118f;
        public float activeSkillCloseGraceRadius = 1.35f;
        public float activeSkillKnockbackScale = 2.6f;
        public float activeSkillVisualDuration = 0.36f;

        [Header("Slash & Trail Visuals (Bloom-Safe Orhun Palette)")]
        [Tooltip("Optional child transform displaying the slash arc. Auto-generated if unassigned.")]
        public Transform slashArcTransform;
        [Tooltip("Outer visual radius of the procedural crescent (~1.35x hero silhouette).")]
        public float slashVisualOuterRadius = 1.38f;
        public float slashVisualInnerRadius = 1.00f;
        [Tooltip("Optional soft radial glow texture (Tex_SoftGlowParticle) for directional hit sparks.")]
        public Texture2D softGlowParticleTexture;
        [Tooltip("Moonlight steel tint for Step 1 (strictly capped RGB <= 0.65, alpha <= 0.45).")]
        public Color slashArcColor = new Color(0.54f, 0.60f, 0.64f, 0.42f);
        [Tooltip("Cool silver-bronze tint for Step 2 backhand (strictly capped RGB <= 0.65, alpha <= 0.45).")]
        public Color backhandSlashColor = new Color(0.58f, 0.56f, 0.50f, 0.43f);
        [Tooltip("Ancient ember gold tint for Step 3 Heavy Finisher (strictly capped RGB <= 0.65, alpha <= 0.45).")]
        public Color finisherSlashColor = new Color(0.64f, 0.46f, 0.24f, 0.45f);
        [Tooltip("Rune turquoise tint for Kut Darbesi (strictly capped RGB <= 0.65, alpha <= 0.45).")]
        public Color kutSkillWaveColor = new Color(0.30f, 0.64f, 0.60f, 0.45f);
        [Tooltip("Rune turquoise tint during Yel Adımı post-dash surge (strictly capped RGB <= 0.65, alpha <= 0.45).")]
        public Color yelSurgeSlashColor = new Color(0.30f, 0.64f, 0.60f, 0.45f);

        [Header("References")]
        public CharacterVisualRig visualRig;

        // Public state queries backed by MeleeComboStateMachine (Single Source of Truth)
        public CombatPhase CurrentCombatPhase => _stateMachine.Phase;
        public bool HasArmedAttack => _stateMachine.HasArmedAttack;
        public bool IsAttacking => _stateMachine.IsAttacking;
        public bool IsCastingSkill => _stateMachine.IsCastingSkill;
        public int CurrentComboStep => _stateMachine.CurrentComboStep;
        public float DamageMultiplier { get; set; } = 1f;
        public Vector3 LastAimDirection { get; private set; } = Vector3.forward;

        public int ActiveAttackToken => _stateMachine.ActiveAttackToken;
        public bool CanDashCancel => _stateMachine.CanDashCancel;
        public bool CanMoveCancel => _stateMachine.CanMoveCancel;
        public bool HasBufferedDash => _stateMachine.HasBufferedDash;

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

        private const int MaxPendingKnockbacks = 12;
        private const float FinisherCommitSeconds = 0.18f;

        private static readonly Color WarmIvoryHitFlashColor = new Color(0.62f, 0.56f, 0.46f, 1f);
        private static readonly int Attack1StateHash = Animator.StringToHash("Attack1");
        private static readonly int Attack2StateHash = Animator.StringToHash("Attack2");
        private static readonly int Attack3StateHash = Animator.StringToHash("Attack3");
        private static readonly int SkillStateHash = Animator.StringToHash("Skill");

        private struct ComboStepSpec
        {
            public int BaseDamage;
            public float ArcDegrees;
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
            public float MoveCancelDelay;
            public float FinisherCommitDelay;
            public float MaxDuration;
            public bool IsFinisher;
        }

        // Studio-calibrated 1H Sword defaults (COMBAT_ANIMATION_RD_AND_HANDOFF.md §3.1: 440ms / 460ms / 600ms)
        private static readonly ComboStepSpec[] DefaultComboSpecs =
        {
            new ComboStepSpec
            {
                BaseDamage = 24,
                ArcDegrees = 120f,
                VisualDuration = 0.135f,
                SweepSign = 1f,
                LungeDistance = 0.24f,
                LungeDuration = 0.080f,
                HitStopDuration = 0.040f,
                CameraBumpMagnitude = 0.11f,
                ShakeIntensity = 0.10f,
                ShakeDuration = 0.09f,
                KnockbackScale = 1.00f,
                DeferredKnockbackDist = 0.24f,
                RangeBonus = 0.00f,
                FallbackSwingStart = 0.110f,
                FallbackHitImpact = 0.155f,
                FallbackSwingEnd = 0.225f,
                FallbackComboCancel = 0.285f,
                MoveCancelDelay = 0.025f,
                FinisherCommitDelay = 0f,
                MaxDuration = 0.460f,
                IsFinisher = false
            },
            new ComboStepSpec
            {
                BaseDamage = 29,
                ArcDegrees = 135f,
                VisualDuration = 0.145f,
                SweepSign = -1f,
                LungeDistance = 0.28f,
                LungeDuration = 0.085f,
                HitStopDuration = 0.048f,
                CameraBumpMagnitude = 0.14f,
                ShakeIntensity = 0.13f,
                ShakeDuration = 0.10f,
                KnockbackScale = 1.18f,
                DeferredKnockbackDist = 0.32f,
                RangeBonus = 0.12f,
                FallbackSwingStart = 0.115f,
                FallbackHitImpact = 0.165f,
                FallbackSwingEnd = 0.235f,
                FallbackComboCancel = 0.300f,
                MoveCancelDelay = 0.025f,
                FinisherCommitDelay = 0f,
                MaxDuration = 0.480f,
                IsFinisher = false
            },
            new ComboStepSpec
            {
                BaseDamage = 44,
                ArcDegrees = 155f,
                VisualDuration = 0.175f,
                SweepSign = 1f,
                LungeDistance = 0.42f,
                LungeDuration = 0.100f,
                HitStopDuration = 0.072f,
                CameraBumpMagnitude = 0.20f,
                ShakeIntensity = 0.19f,
                ShakeDuration = 0.14f,
                KnockbackScale = 1.80f,
                DeferredKnockbackDist = 0.58f,
                RangeBonus = 0.28f,
                FallbackSwingStart = 0.175f,
                FallbackHitImpact = 0.230f,
                FallbackSwingEnd = 0.315f,
                FallbackComboCancel = 0.370f,
                MoveCancelDelay = 0.065f,
                FinisherCommitDelay = FinisherCommitSeconds,
                MaxDuration = 0.620f,
                IsFinisher = true
            }
        };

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

        private readonly MeleeComboStateMachine _stateMachine = new MeleeComboStateMachine();
        private readonly Collider[] _hitBuffer = new Collider[64];
        private readonly HashSet<IDamageable> _hitTargetsThisSwing = new HashSet<IDamageable>();
        private readonly PendingKnockback[] _pendingKnockbacks = new PendingKnockback[MaxPendingKnockbacks];

        private HealthComponent _health;
        private PlayerController _playerController;
        private SwordSlashVfxController _vfxController;

        private WeaponDefinition _equippedWeapon;
        private OffHandDefinition _equippedOffHand;
        private RuntimeAnimatorController _checkedEventController;
        private bool _controllerHasCombatAnimEvents;

        private float _activeSkillCooldownTimer;
        private float _lastCooldownToastTime = -10f;
        private float _postDashDamageTimer;
        private float _postDashEvasionTimer;
        private bool _ownsEvasionInvulnerability;

        private bool _subscribedToGameManager;
        private bool _subscribedToController;

        private void Awake()
        {
            _health = GetComponent<HealthComponent>();
            _playerController = GetComponent<PlayerController>();
            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();

            EnsureVfxController();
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

            if (visualRig != null)
            {
                visualRig.SetAttackSpeed(GetActiveAttackSpeedScale());
            }

            EnsureVfxController();
            if (_vfxController != null)
            {
                _vfxController.RebindVisualRig(visualRig);
            }

            RefreshControllerAnimEventSupport();
        }

        public void EquipWeapon(WeaponDefinition weapon, bool playFeedback = true)
        {
            DisarmActiveAttack(resetTriggers: true);
            _stateMachine.ResetAll();

            _equippedWeapon = weapon;
            if (weapon != null)
            {
                damage = Mathf.Max(1, weapon.baseDamage);
                range = Mathf.Max(1.0f, weapon.baseRange);
                closeGraceRadius = Mathf.Max(0.4f, weapon.closeGraceRadius);
                comboResetWindow = Mathf.Max(0.25f, weapon.comboResetWindow);
                slashArcColor = SwordSlashVfxController.ClampSafeVfxColor(weapon.slashArcColor);
                finisherSlashColor = SwordSlashVfxController.ClampSafeVfxColor(weapon.finisherSlashColor);
            }

            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();

            if (visualRig != null)
            {
                visualRig.EquipWeaponVisual(weapon);
                visualRig.SetAttackSpeed(GetActiveAttackSpeedScale());
                visualRig.SetCanMoveCancel(false);
            }

            _checkedEventController = null;
            RefreshControllerAnimEventSupport();

            EnsureVfxController();
            if (_vfxController != null)
            {
                _vfxController.RebindVisualRig(visualRig);
                _vfxController.ClearAllTrailsAndArcs();
            }

            if (playFeedback && weapon != null && weapon.isArmed)
            {
                AudioManager audio = AudioManager.Instance;
                if (audio != null)
                {
                    if (weapon.equipClip != null)
                        audio.PlayOneShotExternal(weapon.equipClip, 0.85f, 1.0f);
                    else
                        audio.PlayWeaponEquip();
                }
            }

            OnWeaponEquipped?.Invoke(weapon);
        }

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

            if (visualRig != null)
            {
                visualRig.EquipOffHandVisual(offHand);
            }

            _checkedEventController = null;
            RefreshControllerAnimEventSupport();

            if (playFeedback && offHand != null)
            {
                AudioManager audio = AudioManager.Instance;
                if (audio != null)
                {
                    if (offHand.equipClip != null)
                        audio.PlayOneShotExternal(offHand.equipClip, 0.82f, 1.0f);
                    else
                        audio.PlayWeaponEquip();
                }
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
            DisarmActiveAttack(resetTriggers: true);
            ClearPendingKnockbacks();

            if (_subscribedToGameManager)
            {
                GameManager gm = GameManager.Instance;
                if (gm != null)
                {
                    gm.OnKutDamageMultiplierGranted -= HandleKutDamageMultiplierGranted;
                    gm.OnRunStarted -= HandleRunStarted;
                }
            }
            _subscribedToGameManager = false;

            if (_subscribedToController && _playerController != null)
            {
                _playerController.OnDashEnded -= HandleDashEnded;
            }
            _subscribedToController = false;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float unscaledDt = Time.unscaledDeltaTime;

            if (_vfxController != null)
            {
                _vfxController.TickVisuals(dt, unscaledDt);
            }

            if (dt <= 0f)
                return;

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

            MeleeTickResult tick = _stateMachine.Tick(dt, comboResetWindow);

            if (tick.FireSwingStart)
                PerformSwingStartEffects();
            if (tick.FireHitImpact)
                PerformHitImpactEffects();
            if (tick.FireSwingEnd)
                PerformSwingEndEffects();
            if (tick.FireCancelOpen)
                PerformCancelOpenEffects();

            if (tick.MoveCancelJustOpened)
            {
                if (visualRig != null)
                    visualRig.SetCanMoveCancel(true);
                if (_playerController != null)
                    _playerController.ClearTemporaryMoveLock();
            }

            if (tick.FinishedToIdle)
            {
                if (visualRig != null)
                {
                    visualRig.SetCanMoveCancel(false);
                    HeroAnimationEventRelay relay = visualRig.AnimationEventRelay;
                    if (relay != null)
                        relay.ClearActiveAttackToken();
                }
                if (_playerController != null)
                    _playerController.ClearTemporaryMoveLock();
            }

            UpdateDeferredKnockbacks(dt);
            TryConsumeBufferedAction();
        }

        private void LateUpdate()
        {
            if (_vfxController != null)
            {
                _vfxController.LateTickRibbon(Time.deltaTime, Time.unscaledDeltaTime);
            }
        }

        // =====================================================================
        // Kut Blessings & Run Upgrades
        // =====================================================================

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

                    if (_playerController != null)
                    {
                        _playerController.SetAgilityBuff(
                            KutBlessingCatalog.YelAdimiMoveSpeedMultiplier,
                            KutBlessingCatalog.YelAdimiDashCooldownMultiplier
                        );
                    }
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

        public void ApplyFangDamageUpgrade(float multiplier = KutBlessingCatalog.DamageExchangeMultiplier)
        {
            if (multiplier <= 0f)
                return;

            FangDamageBonusCount++;
            ApplyDamageMultiplier(multiplier);
        }

        public void ResetRunCombatState()
        {
            ClearPostDashEvasion();
            DisarmActiveAttack(resetTriggers: true);
            _stateMachine.ResetAll();
            ClearPendingKnockbacks();

            DamageMultiplier = 1f;
            ActiveKutBlessing = KutBlessingType.None;
            IsActiveSkillUnlocked = false;
            FangDamageBonusCount = 0;

            _activeSkillCooldownTimer = 0f;
            _postDashDamageTimer = 0f;
            _postDashEvasionTimer = 0f;

            if (_vfxController != null)
                _vfxController.ClearAllTrailsAndArcs();

            if (_playerController != null)
                _playerController.ResetRunBuffs();

            OnKutBlessingChanged?.Invoke(ActiveKutBlessing);
            OnActiveSkillUnlockedChanged?.Invoke(false);
            OnActiveSkillCooldownChanged?.Invoke(0f, 0f);
        }

        /// <summary>
        /// Called by PlayerController when Dash triggers so trails stop, triggers clear,
        /// and no stale combo hit or trigger can leak across the roll.
        /// </summary>
        public void CancelActiveAttackForDash()
        {
            _stateMachine.CancelForDash();
            if (_vfxController != null)
                _vfxController.StopSwordRibbon();

            if (visualRig != null)
            {
                visualRig.ResetCombatTriggers();
                visualRig.SetCanMoveCancel(false);
                HeroAnimationEventRelay relay = visualRig.AnimationEventRelay;
                if (relay != null)
                    relay.ClearActiveAttackToken();
            }
        }

        /// <summary>
        /// Buffers a high-priority defensive Dash request (Dash > Skill > Attack) if pressed during WindUp/Active.
        /// </summary>
        public void NotifyDashRequested(Vector3 dashDirection, float bufferWindow = 0.22f)
        {
            _stateMachine.BufferAction(BufferedActionType.Dash, dashDirection, Mathf.Max(0.14f, bufferWindow));
        }

        /// <summary>
        /// Called by PlayerController when player provides WASD input during the MoveCancel window.
        /// Cleanly transitions the state machine to Idle in sync with Animator's CanMoveCancel exit.
        /// </summary>
        public void NotifyMovementDuringRecovery()
        {
            if (!_stateMachine.HasArmedAttack || !_stateMachine.CanMoveCancel)
                return;

            _stateMachine.CancelForMovement(comboResetWindow);
            if (_vfxController != null)
                _vfxController.StopSwordRibbon();

            if (visualRig != null)
            {
                HeroAnimationEventRelay relay = visualRig.AnimationEventRelay;
                if (relay != null)
                    relay.ClearActiveAttackToken();
            }
        }

        // =====================================================================
        // Primary Combo Attack & Active Skill Entry Points
        // =====================================================================

        public void TryAttack(Vector3 aimDirection)
        {
            if (_health != null && _health.IsDead)
                return;

            GameManager gm = GameManager.Instance;
            if (gm != null && gm.State != GameState.Playing)
                return;

            Vector3 resolvedDir = ResolveAimDirection(aimDirection);
            bool isDashing = _playerController != null && _playerController.IsDashing;

            if (!isDashing && _stateMachine.CanExecuteLightAttackNow && !_stateMachine.HasBufferedDash)
            {
                ExecuteAttack(resolvedDir);
                return;
            }

            // Always buffer clicks cleanly during WindUp/Active/FollowThrough/Commit/Dash;
            // never drop clicks and never self-reset Attack1 to frame 0!
            _stateMachine.BufferAction(BufferedActionType.LightAttack, resolvedDir, Mathf.Max(0.15f, inputBufferWindow));
        }

        public bool TryActiveSkill(Vector3 aimDirection)
        {
            if (!IsActiveSkillUnlocked || !HasArmedWeapon)
                return false;

            if (_health != null && _health.IsDead)
                return false;

            GameManager gm = GameManager.Instance;
            if (gm != null && gm.State != GameState.Playing)
                return false;

            if (_activeSkillCooldownTimer > 0f)
            {
                if (Time.unscaledTime - _lastCooldownToastTime >= 1.1f)
                {
                    _lastCooldownToastTime = Time.unscaledTime;
                    if (gm != null)
                    {
                        gm.ShowToast($"Kut Darbesi hazırlanıyor ({_activeSkillCooldownTimer:0.0} sn)");
                    }
                }
                return false;
            }

            Vector3 resolvedDir = ResolveAimDirection(aimDirection);
            bool isDashing = _playerController != null && _playerController.IsDashing;

            if (!isDashing && _stateMachine.CanExecuteSkillNow && !_stateMachine.HasBufferedDash)
            {
                ExecuteActiveSkill(resolvedDir);
                return true;
            }

            _stateMachine.BufferAction(BufferedActionType.Skill, resolvedDir, Mathf.Max(0.18f, inputBufferWindow));
            return false;
        }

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
        // AnimationEvent Callbacks (Validated & Forwarded by HeroAnimationEventRelay)
        // =====================================================================

        public void HandleAnimEvent_SwingStart() => OnAnimEvent_SwingStart(_stateMachine.ActiveAttackToken);
        public void HandleAnimEvent_HitImpact() => OnAnimEvent_HitImpact(_stateMachine.ActiveAttackToken);
        public void HandleAnimEvent_SwingEnd() => OnAnimEvent_SwingEnd(_stateMachine.ActiveAttackToken);
        public void HandleAnimEvent_ComboCancelOpen() => OnAnimEvent_ComboCancelOpen(_stateMachine.ActiveAttackToken);

        public void OnAnimEvent_SwingStart(int attackToken)
        {
            if (_stateMachine.ArmedElapsed < 0.018f)
                return;

            if (_stateMachine.TryMarkSwingStart(attackToken))
            {
                PerformSwingStartEffects();
            }
        }

        public void OnAnimEvent_HitImpact(int attackToken)
        {
            if (_stateMachine.ArmedElapsed < 0.040f)
                return;

            if (_stateMachine.TryMarkHitImpact(attackToken))
            {
                PerformHitImpactEffects();
            }
        }

        public void OnAnimEvent_SwingEnd(int attackToken)
        {
            if (!_stateMachine.HasSwingStarted)
                return;

            if (_stateMachine.TryMarkSwingEnd(attackToken))
            {
                PerformSwingEndEffects();
            }
        }

        public void OnAnimEvent_ComboCancelOpen(int attackToken)
        {
            if (!_stateMachine.HasHitImpactFired)
                return;

            if (_stateMachine.TryMarkCancelOpen(attackToken))
            {
                PerformCancelOpenEffects();
                TryConsumeBufferedAction();
            }
        }

        // =====================================================================
        // State Machine Execution & Phase Actions
        // =====================================================================

        private void TryConsumeBufferedAction()
        {
            if (_health != null && _health.IsDead)
                return;

            GameManager gm = GameManager.Instance;
            if (gm != null && gm.State != GameState.Playing)
                return;

            if (_playerController != null && _playerController.IsDashing)
                return;

            if (!_stateMachine.TryConsumeBufferedAction(out BufferedActionType actionType, out Vector3 aimDir))
                return;

            if (actionType == BufferedActionType.Dash)
            {
                if (_playerController != null)
                {
                    _playerController.ExecuteBufferedDashFromCombat();
                }
            }
            else if (actionType == BufferedActionType.Skill)
            {
                if (IsActiveSkillReady && HasArmedWeapon)
                {
                    ExecuteActiveSkill(aimDir);
                }
            }
            else if (actionType == BufferedActionType.LightAttack)
            {
                ExecuteAttack(aimDir);
            }
        }

        private float GetActiveAttackSpeedScale()
        {
            if (_equippedWeapon != null)
                return Mathf.Clamp(_equippedWeapon.attackSpeedScale, 0.5f, 2.0f);
            return 1f;
        }

        private ComboStepSpec ResolveComboSpec(int step1Based)
        {
            int idx = Mathf.Clamp(step1Based - 1, 0, DefaultComboSpecs.Length - 1);
            ComboStepSpec fallback = DefaultComboSpecs[idx];

            if (_equippedWeapon != null && _equippedWeapon.comboSteps != null && idx < _equippedWeapon.comboSteps.Length)
            {
                WeaponComboStepSpec w = _equippedWeapon.comboSteps[idx];
                return new ComboStepSpec
                {
                    BaseDamage = Mathf.Max(1, w.baseDamage),
                    ArcDegrees = Mathf.Max(45f, w.arcDegrees),
                    VisualDuration = idx == 2 ? 0.175f : (idx == 1 ? 0.145f : 0.135f),
                    SweepSign = w.sweepSign >= 0f ? 1f : -1f,
                    LungeDistance = w.lungeDistance,
                    LungeDuration = Mathf.Max(0.05f, w.lungeDuration),
                    HitStopDuration = w.hitStopDuration,
                    CameraBumpMagnitude = idx == 2 ? 0.20f : (idx == 1 ? 0.14f : 0.11f),
                    ShakeIntensity = idx == 2 ? 0.19f : (idx == 1 ? 0.13f : 0.10f),
                    ShakeDuration = idx == 2 ? 0.14f : 0.09f,
                    KnockbackScale = Mathf.Max(0.25f, w.knockbackScale),
                    DeferredKnockbackDist = Mathf.Max(0f, w.deferredKnockbackDistance),
                    RangeBonus = w.rangeBonus,
                    FallbackSwingStart = Mathf.Max(0.04f, w.fallbackSwingStart),
                    FallbackHitImpact = Mathf.Max(0.08f, w.fallbackHitImpact),
                    FallbackSwingEnd = Mathf.Max(0.14f, w.fallbackSwingEnd),
                    FallbackComboCancel = Mathf.Max(0.18f, w.fallbackComboCancel),
                    MoveCancelDelay = idx == 2 ? 0.065f : 0.025f,
                    FinisherCommitDelay = idx == 2 ? FinisherCommitSeconds : 0f,
                    MaxDuration = Mathf.Max(0.40f, w.maxSafetyDuration),
                    IsFinisher = idx == 2
                };
            }

            float dmgRatio = DefaultComboSpecs[0].BaseDamage > 0 ? (float)damage / DefaultComboSpecs[0].BaseDamage : 1f;
            fallback.BaseDamage = Mathf.Max(1, Mathf.RoundToInt(fallback.BaseDamage * dmgRatio));
            if (idx == 0 && arcDegrees > 20f)
                fallback.ArcDegrees = arcDegrees;
            return fallback;
        }

        private void ExecuteAttack(Vector3 resolvedDir)
        {
            if (_health != null && _health.IsDead)
                return;

            GameManager gm = GameManager.Instance;
            if (gm != null && gm.State != GameState.Playing)
                return;

            int nextStep = _stateMachine.ComputeNextComboStep();
            ComboStepSpec spec = ResolveComboSpec(nextStep);
            float invSpeed = 1f / GetActiveAttackSpeedScale();

            Vector3 magnetDir = ApplySoftMagnetAim(resolvedDir, range + spec.RangeBonus);
            LastAimDirection = magnetDir;

            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();

            RefreshControllerAnimEventSupport();
            EnsureVfxController();

            // Safety fallback timers sit slightly past real trimmed AnimationEvent times (~+70ms margin)
            // so real clip events always drive frame-accurate timing while guaranteeing zero soft-locks.
            float eventSlack = _controllerHasCombatAnimEvents ? 0.085f : 0f;
            MeleeAttackTimingConfig timing = new MeleeAttackTimingConfig
            {
                FallbackSwingStart = (spec.FallbackSwingStart + eventSlack * 0.65f) * invSpeed,
                FallbackHitImpact = (spec.FallbackHitImpact + eventSlack * 0.85f) * invSpeed,
                FallbackSwingEnd = (spec.FallbackSwingEnd + eventSlack) * invSpeed,
                FallbackCancelOpen = (spec.FallbackComboCancel + eventSlack) * invSpeed,
                MoveCancelDelayAfterCancelOpen = spec.MoveCancelDelay * invSpeed,
                FinisherReattackCommitDelay = spec.FinisherCommitDelay * invSpeed,
                MaxSafetyDuration = (spec.MaxDuration + eventSlack * 1.4f) * invSpeed
            };

            int token = _stateMachine.ArmLightAttack(nextStep, magnetDir, timing);
            int expectedHash = nextStep == 1 ? Attack1StateHash : (nextStep == 2 ? Attack2StateHash : Attack3StateHash);

            if (_vfxController != null)
                _vfxController.StopSwordRibbon();

            // Guardrail #6: Plant feet & lock facing until MoveCancel opens so zero foot-sliding occurs.
            if (_playerController != null)
            {
                _playerController.ClearAttackLunge();
                _playerController.LockFacing(magnetDir, timing.FallbackCancelOpen + timing.MoveCancelDelayAfterCancelOpen);
                _playerController.ApplyTemporaryMoveLock(timing.FallbackCancelOpen + timing.MoveCancelDelayAfterCancelOpen);
            }

            if (visualRig != null)
            {
                HeroAnimationEventRelay relay = visualRig.AnimationEventRelay;
                if (relay != null)
                    relay.SetActiveAttackToken(token, expectedHash);

                visualRig.SetAttackSpeed(GetActiveAttackSpeedScale());
                visualRig.SetCanMoveCancel(false);
                visualRig.SnapFacingImmediate(magnetDir);
                visualRig.SetFacing(magnetDir);
                visualRig.TriggerAttackSwing(nextStep);
            }
        }

        private void ExecuteActiveSkill(Vector3 resolvedDir)
        {
            Vector3 magnetDir = ApplySoftMagnetAim(resolvedDir, activeSkillRange);
            LastAimDirection = magnetDir;

            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();

            RefreshControllerAnimEventSupport();
            EnsureVfxController();

            float invSpeed = 1f / GetActiveAttackSpeedScale();
            float eventSlack = _controllerHasCombatAnimEvents ? 0.09f : 0f;

            MeleeAttackTimingConfig timing = new MeleeAttackTimingConfig
            {
                FallbackSwingStart = (0.19f + eventSlack * 0.6f) * invSpeed,
                FallbackHitImpact = (0.26f + eventSlack * 0.8f) * invSpeed,
                FallbackSwingEnd = (0.36f + eventSlack) * invSpeed,
                FallbackCancelOpen = (0.43f + eventSlack) * invSpeed,
                MoveCancelDelayAfterCancelOpen = 0.05f * invSpeed,
                FinisherReattackCommitDelay = 0.06f * invSpeed,
                MaxSafetyDuration = (Mathf.Max(0.62f, activeSkillCastDuration) + eventSlack * 1.5f) * invSpeed
            };

            int token = _stateMachine.ArmSkill(magnetDir, timing);
            _activeSkillCooldownTimer = Mathf.Max(0.5f, activeSkillCooldown);

            if (_vfxController != null)
                _vfxController.StopSwordRibbon();

            float lockDur = Mathf.Max(activeSkillMoveLockDuration, timing.FallbackCancelOpen + timing.MoveCancelDelayAfterCancelOpen);
            if (_playerController != null)
            {
                _playerController.ClearAttackLunge();
                _playerController.LockFacing(magnetDir, lockDur);
                _playerController.ApplyTemporaryMoveLock(lockDur);
            }

            if (visualRig != null)
            {
                HeroAnimationEventRelay relay = visualRig.AnimationEventRelay;
                if (relay != null)
                    relay.SetActiveAttackToken(token, SkillStateHash);

                visualRig.SetAttackSpeed(GetActiveAttackSpeedScale());
                visualRig.SetCanMoveCancel(false);
                visualRig.SnapFacingImmediate(magnetDir);
                visualRig.SetFacing(magnetDir);
                visualRig.TriggerSkill();
            }

            OnActiveSkillCast?.Invoke();
            OnActiveSkillCooldownChanged?.Invoke(_activeSkillCooldownTimer, 1f);
        }

        private void PerformSwingStartEffects()
        {
            bool isSkill = _stateMachine.IsSkill;
            int step = _stateMachine.ArmedComboStep;
            Vector3 aimDir = _stateMachine.ArmedAimDirection;
            Color tint = ResolveActiveSlashTint(step, isSkill);

            if (_vfxController != null && (HasWeaponSlashVfx || isSkill))
            {
                _vfxController.BeginSwordRibbon(tint, aimDir);

                // Launch blade-plane-tilted crescent in lockstep with SwingStart (+25ms lead-in)
                // so the stylized slash tracks the blade arc instead of lagging late at HitImpact.
                if (!isSkill && HasWeaponSlashVfx)
                {
                    ComboStepSpec spec = ResolveComboSpec(step);
                    _vfxController.TriggerSlashCrescent(aimDir, step, spec.SweepSign, tint, spec.VisualDuration, leadInDelaySeconds: 0.025f);
                }
            }

            AudioManager audio = AudioManager.Instance;
            if (isSkill)
            {
                if (audio != null)
                    audio.PlayKutSkillSwing();
                if (_playerController != null)
                    _playerController.TriggerAttackLunge(aimDir, 0.26f, 0.09f);
            }
            else
            {
                ComboStepSpec spec = ResolveComboSpec(step);
                if (audio != null)
                {
                    if (_equippedWeapon != null && _equippedWeapon.swingClips != null && _equippedWeapon.swingClips.Length > 0)
                    {
                        AudioClip clip = _equippedWeapon.swingClips[(step - 1) % _equippedWeapon.swingClips.Length];
                        if (clip != null)
                        {
                            float vol = step == 3 ? 0.90f : 0.76f;
                            float pitch = step == 3 ? 0.90f : UnityEngine.Random.Range(0.95f, 1.07f);
                            audio.PlayOneShotExternal(clip, vol, pitch);
                        }
                        else
                        {
                            audio.PlaySwordSwing(step);
                        }
                    }
                    else
                    {
                        audio.PlaySwordSwing(step);
                    }
                }

                if (_playerController != null)
                    _playerController.TriggerAttackLunge(aimDir, spec.LungeDistance, spec.LungeDuration);
            }
        }

        private void PerformHitImpactEffects()
        {
            if (!_stateMachine.HasSwingStarted && _stateMachine.TryMarkSwingStart(_stateMachine.ActiveAttackToken))
            {
                PerformSwingStartEffects();
            }

            bool isSkill = _stateMachine.IsSkill;
            int step = _stateMachine.ArmedComboStep;
            Vector3 aimDir = _stateMachine.ArmedAimDirection;

            if (isSkill)
            {
                if (_vfxController != null)
                {
                    _vfxController.TriggerSkillShockwave(aimDir, ResolveActiveSlashTint(3, isSkill: true), activeSkillVisualDuration);
                }
                PerformSkillShockwaveHitCheck(aimDir);
            }
            else
            {
                ComboStepSpec spec = ResolveComboSpec(step);
                PerformSlashHitCheck(aimDir, spec, step);
            }
        }

        private void PerformSwingEndEffects()
        {
            if (!_stateMachine.HasHitImpactFired && _stateMachine.TryMarkHitImpact(_stateMachine.ActiveAttackToken))
            {
                PerformHitImpactEffects();
            }

            if (_vfxController != null)
                _vfxController.StopSwordRibbon();
        }

        private void PerformCancelOpenEffects()
        {
            if (!_stateMachine.HasSwingEnded && _stateMachine.TryMarkSwingEnd(_stateMachine.ActiveAttackToken))
            {
                PerformSwingEndEffects();
            }

            // NOTE: Intentionally do NOT disarm or clear move-lock prematurely!
            // MeleeComboStateMachine stays in CancelWindow -> Recovery so Attack3 retains its 180ms
            // heavy recovery commitment, Dash-Cancel opens immediately, Attack1->2->3 chains seamlessly,
            // and MoveCancel opens synchronized with Animator's CanMoveCancel parameter (zero foot-sliding).
            if (_stateMachine.CanMoveCancel)
            {
                if (visualRig != null)
                    visualRig.SetCanMoveCancel(true);
                if (_playerController != null)
                    _playerController.ClearTemporaryMoveLock();
            }
        }

        private void HandleOwnerDamaged(int amount, Vector3 hitDirection, GameObject source)
        {
            if (!_stateMachine.HasArmedAttack)
                return;

            // Refund 75% of Kut Darbesi cooldown if interrupted before HitImpact actually landed.
            if (_stateMachine.IsSkill && !_stateMachine.HasHitImpactFired && _activeSkillCooldownTimer > 0f)
            {
                _activeSkillCooldownTimer *= 0.25f;
                OnActiveSkillCooldownChanged?.Invoke(_activeSkillCooldownTimer, ActiveSkillCooldownNormalized);
            }

            // Guardrail #14: AnyState -> Hit interrupts active Attack/Skill; cancel state machine, buffer & triggers immediately.
            _stateMachine.CancelForStagger(recoveryLockSeconds: 0.14f);
            if (_vfxController != null)
                _vfxController.StopSwordRibbon();

            if (visualRig != null)
            {
                visualRig.ResetCombatTriggers();
                visualRig.SetCanMoveCancel(false);
                HeroAnimationEventRelay relay = visualRig.AnimationEventRelay;
                if (relay != null)
                    relay.ClearActiveAttackToken();
            }

            if (_playerController != null)
            {
                _playerController.ClearTemporaryMoveLock();
                _playerController.ClearAttackLunge();
            }
        }

        private void DisarmActiveAttack(bool resetTriggers)
        {
            _stateMachine.CancelForDash();
            if (_vfxController != null)
                _vfxController.StopSwordRibbon();

            if (visualRig != null)
            {
                if (resetTriggers)
                    visualRig.ResetCombatTriggers();
                visualRig.SetCanMoveCancel(false);
                HeroAnimationEventRelay relay = visualRig.AnimationEventRelay;
                if (relay != null)
                    relay.ClearActiveAttackToken();
            }
        }

        private void EnsureVfxController()
        {
            if (_vfxController == null)
            {
                _vfxController = GetComponent<SwordSlashVfxController>();
                if (_vfxController == null)
                {
                    _vfxController = gameObject.AddComponent<SwordSlashVfxController>();
                }

                _vfxController.Initialize(
                    visualRig,
                    slashArcTransform,
                    slashCrescentTexture,
                    slashRibbonTexture,
                    softGlowParticleTexture,
                    slashVisualOuterRadius,
                    slashVisualInnerRadius,
                    activeSkillRange
                );
            }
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
                totalMult *= KutBlessingCatalog.BozkurtFinisherBonusMultiplier;

            if (HasPostDashSurge)
                totalMult *= KutBlessingCatalog.YelAdimiPostDashDamageMultiplier;

            int finalDamage = Mathf.Max(1, Mathf.RoundToInt(spec.BaseDamage * totalMult));
            float knockback = bozkurtFinisherCrit ? spec.KnockbackScale * 1.25f : spec.KnockbackScale;
            float deferredKnockDist = bozkurtFinisherCrit ? spec.DeferredKnockbackDist * 1.25f : spec.DeferredKnockbackDist;
            Color sparkTint = ResolveSparkTint(comboStep, isSkill: false);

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
                    if (_vfxController != null)
                        _vfxController.SpawnDirectionalHitSparks(sparkPos, hitDir, sparkTint, spec.IsFinisher);

                    CharacterVisualRig targetRig = col.GetComponentInParent<CharacterVisualRig>();
                    if (targetRig != null)
                        targetRig.TriggerHitFlash(WarmIvoryHitFlashColor, 0.075f);

                    EnqueueDeferredKnockback(col, hitDir, deferredKnockDist, 0.075f);
                }
            }

            if (landedAnyHit)
            {
                Vector3 impactDir = hitCount > 0 && averageImpactDir.sqrMagnitude > 0.001f
                    ? averageImpactDir.normalized
                    : aimDir;

                AudioManager audio = AudioManager.Instance;
                if (audio != null)
                {
                    if (_equippedWeapon != null && _equippedWeapon.hitClips != null && _equippedWeapon.hitClips.Length > 0)
                    {
                        AudioClip hitClip = _equippedWeapon.hitClips[UnityEngine.Random.Range(0, _equippedWeapon.hitClips.Length)];
                        if (hitClip != null)
                            audio.PlayOneShotExternal(hitClip, comboStep == 3 ? 0.92f : 0.80f, UnityEngine.Random.Range(0.92f, 1.08f));
                        if (comboStep >= 3 && HasArmedWeapon)
                            audio.PlayFinisherResonance(isKutSkill: false);
                    }
                    else
                    {
                        audio.PlayHitImpact(comboStep, isKutSkill: false);
                    }
                }

                float hitStop = bozkurtFinisherCrit ? 0.088f : spec.HitStopDuration;
                float bumpMag = bozkurtFinisherCrit ? Mathf.Min(0.22f, spec.CameraBumpMagnitude + 0.02f) : spec.CameraBumpMagnitude;
                float shakeIntensity = bozkurtFinisherCrit ? spec.ShakeIntensity * 1.15f : spec.ShakeIntensity;

                TriggerSafeHitStop(hitStop);
                CameraFollow3D cam = CameraFollow3D.Instance;
                if (cam != null)
                    cam.AddImpactFeedback(impactDir, bumpMag, shakeIntensity, spec.ShakeDuration, 0.14f);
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
                totalMult *= KutBlessingCatalog.YelAdimiPostDashDamageMultiplier;

            int finalDamage = Mathf.Max(1, Mathf.RoundToInt(activeSkillBaseDamage * totalMult));
            Color sparkTint = ResolveSparkTint(3, isSkill: true);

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
                    if (_vfxController != null)
                        _vfxController.SpawnDirectionalHitSparks(sparkPos, hitDir, sparkTint, isHeavyFinisher: true);

                    CharacterVisualRig targetRig = col.GetComponentInParent<CharacterVisualRig>();
                    if (targetRig != null)
                        targetRig.TriggerHitFlash(WarmIvoryHitFlashColor, 0.08f);

                    EnqueueDeferredKnockback(col, hitDir, 0.85f, 0.09f);
                }
            }

            AudioManager audio = AudioManager.Instance;
            CameraFollow3D cam = CameraFollow3D.Instance;
            if (landedAnyHit)
            {
                Vector3 impactDir = hitCount > 0 && averageImpactDir.sqrMagnitude > 0.001f
                    ? averageImpactDir.normalized
                    : aimDir;

                if (audio != null)
                    audio.PlayHitImpact(3, isKutSkill: true);
                TriggerSafeHitStop(0.075f);
                if (cam != null)
                    cam.AddImpactFeedback(impactDir, 0.22f, 0.24f, 0.16f, 0.16f);
            }
            else
            {
                if (audio != null)
                    audio.PlayFinisherResonance(isKutSkill: true);
                if (cam != null)
                    cam.AddDirectionalBump(aimDir, 0.14f, 0.14f);
            }
        }

        // =====================================================================
        // Deferred Kinetic Knockback & Palette Helpers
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

            bool isBossWeight = targetHealth != null && targetHealth.MaxHealth >= 200;
            float scaledDistance = isBossWeight ? distance * 0.35f : distance;

            hitDir.y = 0f;
            if (hitDir.sqrMagnitude < 0.0001f)
                return;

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
            HitStopManager hitStop = HitStopManager.Instance;
            if (hitStop != null && hitStop.IsHitStopping)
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

        private Color ResolveActiveSlashTint(int comboStep, bool isSkill)
        {
            if (isSkill)
                return SwordSlashVfxController.ClampSafeVfxColor(kutSkillWaveColor);

            if (comboStep >= 3)
                return SwordSlashVfxController.ClampSafeVfxColor(finisherSlashColor);

            if (HasPostDashSurge)
                return SwordSlashVfxController.ClampSafeVfxColor(yelSurgeSlashColor);

            if (comboStep == 2)
                return SwordSlashVfxController.ClampSafeVfxColor(backhandSlashColor);

            return SwordSlashVfxController.ClampSafeVfxColor(slashArcColor);
        }

        private Color ResolveSparkTint(int comboStep, bool isSkill)
        {
            Color raw = ResolveActiveSlashTint(comboStep, isSkill);
            return new Color(
                Mathf.Clamp(raw.r, 0f, SwordSlashVfxController.MaxSafeSparkRgbChannel),
                Mathf.Clamp(raw.g, 0f, SwordSlashVfxController.MaxSafeSparkRgbChannel),
                Mathf.Clamp(raw.b, 0f, SwordSlashVfxController.MaxSafeSparkRgbChannel),
                Mathf.Clamp(raw.a, 0f, SwordSlashVfxController.MaxSafeAlpha)
            );
        }

        private void TriggerSafeHitStop(float duration)
        {
            if (duration <= 0f)
                return;

            HitStopManager manager = HitStopManager.Instance;
            if (manager == null)
                manager = FindFirstObjectByType<HitStopManager>();

            if (manager != null)
                manager.TriggerHitStop(duration);
        }

        private static Vector3 SafeClosestPoint(Collider col, Vector3 point)
        {
            if (col == null)
                return point;
            if (col is MeshCollider mc && !mc.convex)
                return col.bounds.ClosestPoint(point);
            return col.ClosestPoint(point);
        }

        // =====================================================================
        // Event Subscriptions & Multiplier Helpers
        // =====================================================================

        private void ApplyDamageMultiplier(float multiplier)
        {
            if (multiplier <= 0f)
                return;

            TrySubscribeGameManager();
            GameManager gm = GameManager.Instance;
            if (gm != null && _subscribedToGameManager)
            {
                gm.GrantKutBlessing(multiplier);
            }
            else
            {
                DamageMultiplier *= multiplier;
            }
        }

        private void TrySubscribeGameManager()
        {
            GameManager gm = GameManager.Instance;
            if (_subscribedToGameManager || gm == null)
                return;

            gm.OnKutDamageMultiplierGranted += HandleKutDamageMultiplierGranted;
            gm.OnRunStarted += HandleRunStarted;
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
                DamageMultiplier *= multiplier;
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
    }
}
