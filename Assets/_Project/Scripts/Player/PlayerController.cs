using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Visuals;

namespace IssizOrman.Player
{
    /// <summary>
    /// Top-down 3/4 player controller for Alp using Unity's New Input System.
    /// Supports smooth XZ movement with grounding gravity, i-frame dash with subtle afterimage trail,
    /// unified pointer/LMB/touch/action sword combat (works in PC Game View, Builds, AND Unity Device Simulator),
    /// interaction, healing potions, slow debuffs (ISlowable), Animator hooks, and GameState-aware modal controls.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(HealthComponent))]
    public class PlayerController : MonoBehaviour, ISlowable
    {
        [Header("Input")]
        public InputActionAsset inputActions;

        [Header("Movement")]
        public float moveSpeed = 5.6f;
        public float gravity = -14f;
        public float footstepInterval = 0.36f;

        [Header("Dash Roll (Space / Shift)")]
        public float dashSpeed = 11.5f;
        public float dashDuration = 0.24f;
        public float dashCooldown = 1.15f;
        [Range(0.2f, 1f)]
        public float dashGhostAlpha = 0.72f;
        public float dashTrailInterval = 0.045f;
        public float dashTrailLifetime = 0.18f;
        public Color dashTrailColor = new Color(0.92f, 0.94f, 1f, 0.42f);

        [Header("Witcher-Style Quick Sidestep Evade (Alt)")]
        [Tooltip("Total displacement of a tight Alt sidestep evade (shorter & tighter than Space roll).")]
        public float sidestepDistance = 1.65f;
        [Tooltip("Duration of Alt sidestep evade in seconds (snappy footwork weave).")]
        public float sidestepDuration = 0.17f;
        [Tooltip("Short cooldown between Alt sidestep evades for fluid combat weaving.")]
        public float sidestepCooldown = 0.45f;
        [Range(0.3f, 1f)]
        public float sidestepGhostAlpha = 0.80f;

        [Header("Combat Micro-Lunge")]
        [Tooltip("Clamps attack step-in lunge to 0 if an enemy target is already within this distance ahead.")]
        public float attackLungeEnemyClampDistance = 0.75f;
        [Tooltip("Buffer window when pressing Dash just before ComboCancelOpen unlocks.")]
        public float dashCancelBufferWindow = 0.16f;

        [Header("Component References")]
        public CharacterVisualRig visualRig;
        public PlayerCombat playerCombat;
        public PlayerInteractor playerInteractor;
        public PlayerInventory playerInventory;

        /// <summary>
        /// 0 when dash is ready, 1 immediately after dashing (counts down to 0).
        /// </summary>
        public float DashCooldownNormalized { get; private set; }
        public event Action<float> OnDashCooldownChanged;
        public event Action OnDashStarted;
        public event Action OnDashEnded;

        public bool IsDashing => _dashTimer > 0f || _sidestepTimer > 0f;
        public bool IsRolling => _dashTimer > 0f;
        public bool IsSidestepping => _sidestepTimer > 0f;
        public bool HasBufferedDash => _bufferedDashTimer > 0f || (playerCombat != null && playerCombat.HasBufferedDash);
        public float EffectiveSidestepCooldown => Mathf.Max(0.22f, sidestepCooldown * DashCooldownMultiplier);
        public bool IsAttackLunging => _lungeRemainingDuration > 0f && _lungeTotalDistance > 0.001f;
        public Vector3 FacingDirection => _facingDirection;
        public float MoveSpeedMultiplier { get; private set; } = 1f;
        public float DashCooldownMultiplier { get; private set; } = 1f;
        public bool IsExternalModalOpen => _externalModalOpen;
        public float EffectiveDashCooldown => Mathf.Max(0.25f, dashCooldown * DashCooldownMultiplier);

        private struct DashAfterimage
        {
            public GameObject Object;
            public SpriteRenderer Renderer;
            public float Remaining;
            public float Duration;
            public Color BaseColor;
        }

        private readonly List<DashAfterimage> _afterimages = new List<DashAfterimage>(8);
        private readonly List<RaycastResult> _uiRaycastResults = new List<RaycastResult>(16);
        private readonly Collider[] _lungeBlockBuffer = new Collider[32];
        private PointerEventData _uiPointerEventData;

        private CharacterController _controller;
        private HealthComponent _health;
        private InputAction _moveAction;
        private InputAction _attackAction;

        private Vector3 _facingDirection = Vector3.forward;
        private Vector3 _dashDirection = Vector3.forward;
        private float _verticalVelocity;
        private float _dashTimer;
        private float _dashCooldownTimer;
        private float _dashTrailTimer;
        private float _sidestepTimer;
        private float _sidestepElapsed;
        private float _sidestepMoved;
        private float _sidestepCooldownTimer;
        private Vector3 _sidestepDirection = Vector3.right;
        private Vector3 _sidestepCombatFacing = Vector3.forward;
        private bool _bufferedEvadeIsSidestep;
        private float _footstepTimer;

        private float _slowMultiplier = 1f;
        private float _slowTimer;
        private float _moveLockTimer;
        private float _facingLockTimer;
        private Vector3 _lockedFacingDirection = Vector3.forward;
        private Vector3 _lungeDirection = Vector3.forward;
        private float _lungeTotalDistance;
        private float _lungeDuration;
        private float _lungeElapsed;
        private float _lungeMovedDistance;
        private float _lungeRemainingDuration;
        private float _bufferedDashTimer;
        private bool _externalModalOpen;
        private Action _onExternalModalCancel;
        private bool _subscribedToGameManager;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _health = GetComponent<HealthComponent>();

            if (visualRig == null)
                visualRig = GetComponentInChildren<CharacterVisualRig>();
            if (playerCombat == null)
                playerCombat = GetComponent<PlayerCombat>();
            if (playerInteractor == null)
                playerInteractor = GetComponent<PlayerInteractor>();
            if (playerInventory == null)
                playerInventory = GetComponent<PlayerInventory>();

            ResolveInputActions();
        }

        private void OnEnable()
        {
            _moveAction?.Enable();
            _attackAction?.Enable();

            if (_health != null)
            {
                _health.OnDamaged += HandlePlayerDamaged;
                _health.OnDied += HandlePlayerDied;
            }

            TrySubscribeGameManager();
        }

        private void OnDisable()
        {
            _moveAction?.Disable();
            _attackAction?.Disable();

            if (_health != null)
            {
                _health.OnDamaged -= HandlePlayerDamaged;
                _health.OnDied -= HandlePlayerDied;
            }

            if (_subscribedToGameManager && GameManager.Instance != null)
            {
                GameManager.Instance.OnRunStarted -= HandleRunStarted;
            }
            _subscribedToGameManager = false;

            EndDashVisuals(invokeDashEnded: false);
            ClearAttackLunge();
            ClearAllAfterimages();
        }

        private void Start()
        {
            TrySubscribeGameManager();
            bool isMainMenu = GameManager.Instance != null && GameManager.Instance.State == GameState.MainMenu;
            if (isMainMenu)
            {
                // Heroic 3/4 front stance facing camera + campfire on the living Main Menu diorama.
                Vector3 dioramaFacing = new Vector3(0.36f, 0f, -0.93f).normalized;
                _facingDirection = dioramaFacing;
                if (visualRig != null)
                    visualRig.SetFacingImmediate(dioramaFacing);
            }
            else
            {
                if (visualRig != null)
                    visualRig.SetFacingImmediate(_facingDirection);
            }
            NotifyDashCooldown(0f);
        }

        private void Update()
        {
            UpdateAfterimages(Time.deltaTime);

            if (HandleGlobalAndModalInputs())
            {
                if (visualRig != null)
                    visualRig.SetMoveSpeed(0f);
                return;
            }

            GameState state = GameManager.Instance != null ? GameManager.Instance.State : GameState.Playing;
            if (state != GameState.Playing || (_health != null && _health.IsDead))
            {
                if (visualRig != null)
                    visualRig.SetMoveSpeed(0f);
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            UpdateSlowTimer(dt);
            UpdateActionLockTimers(dt);
            UpdateDashCooldown(dt);
            HandleGameplayInputs();
            UpdateMovement(dt);
        }

        /// <summary>
        /// Applies Kut agility blessing modifiers (e.g. Yel Adımı: faster move speed & shorter dash cooldown).
        /// </summary>
        public void SetAgilityBuff(float moveSpeedMultiplier, float dashCooldownMultiplier)
        {
            MoveSpeedMultiplier = Mathf.Clamp(moveSpeedMultiplier, 0.5f, 2.25f);
            DashCooldownMultiplier = Mathf.Clamp(dashCooldownMultiplier, 0.25f, 1.5f);

            // Clamp any currently running dash cooldown to the new shorter cap.
            float cap = EffectiveDashCooldown;
            if (_dashCooldownTimer > cap)
            {
                _dashCooldownTimer = cap;
                NotifyDashCooldown(cap > 0.001f ? Mathf.Clamp01(_dashCooldownTimer / cap) : 0f);
            }
        }

        /// <summary>
        /// Resets all run-scoped movement/dash buffs, slow debuffs, action locks, and external modal state.
        /// </summary>
        public void ResetRunBuffs()
        {
            MoveSpeedMultiplier = 1f;
            DashCooldownMultiplier = 1f;
            _slowMultiplier = 1f;
            _slowTimer = 0f;
            _moveLockTimer = 0f;
            _facingLockTimer = 0f;
            _bufferedDashTimer = 0f;
            _bufferedEvadeIsSidestep = false;
            ClearAttackLunge();
            _dashCooldownTimer = 0f;
            _sidestepCooldownTimer = 0f;
            _sidestepTimer = 0f;
            _externalModalOpen = false;
            _onExternalModalCancel = null;
            EndDashVisuals(invokeDashEnded: false);
            if (visualRig != null)
                visualRig.ResetVisualState();
            NotifyDashCooldown(0f);
        }

        /// <summary>
        /// Locks Alp's 360-degree facing direction briefly (e.g. during Kut Darbesi active skill cast).
        /// </summary>
        public void LockFacing(Vector3 worldDirection, float duration)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude > 0.0001f)
            {
                _lockedFacingDirection = worldDirection.normalized;
                _facingDirection = _lockedFacingDirection;
                if (visualRig != null)
                    visualRig.SetFacing(_lockedFacingDirection);
            }

            _facingLockTimer = Mathf.Max(_facingLockTimer, Mathf.Max(0f, duration));
        }

        /// <summary>
        /// Briefly plants Alp's feet in place (e.g. during active swing or heavy skill cast) while preserving Guardrail #6 (MoveSpeed=0).
        /// </summary>
        public void ApplyTemporaryMoveLock(float duration)
        {
            _moveLockTimer = Mathf.Max(_moveLockTimer, Mathf.Max(0f, duration));
            if (_moveLockTimer > 0f && visualRig != null)
            {
                visualRig.SetMoveSpeed(0f);
            }
        }

        /// <summary>
        /// Releases temporary movement and facing locks early (e.g., when AnimEvent_ComboCancelOpen fires).
        /// </summary>
        public void ClearTemporaryMoveLock()
        {
            _moveLockTimer = 0f;
            _facingLockTimer = 0f;
        }

        /// <summary>
        /// Triggers a crisp, exponentially-damped forward micro step-in lunge via CharacterController.Move
        /// (0.08-0.10s). Automatically clamps distance to 0 if an enemy collider/target is already within
        /// 0.75m directly ahead to prevent clipping through enemies. Preserves Guardrail #6 (MoveSpeed=0).
        /// </summary>
        public void TriggerAttackLunge(Vector3 direction, float distance, float duration)
        {
            if (IsDashing || (_health != null && _health.IsDead))
                return;

            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f || distance <= 0.001f || duration <= 0.001f)
            {
                ClearAttackLunge();
                return;
            }

            Vector3 dir = direction.normalized;
            float safeDistance = ComputeSafeLungeDistance(dir, distance);
            if (safeDistance <= 0.005f)
            {
                ClearAttackLunge();
                return;
            }

            _lungeDirection = dir;
            _lungeTotalDistance = safeDistance;
            _lungeDuration = Mathf.Clamp(duration, 0.04f, 0.25f);
            _lungeElapsed = 0f;
            _lungeMovedDistance = 0f;
            _lungeRemainingDuration = _lungeDuration;
        }

        /// <summary>
        /// Immediately cancels any active combat micro-lunge.
        /// </summary>
        public void ClearAttackLunge()
        {
            _lungeTotalDistance = 0f;
            _lungeDuration = 0f;
            _lungeElapsed = 0f;
            _lungeMovedDistance = 0f;
            _lungeRemainingDuration = 0f;
        }

        /// <summary>
        /// Pauses gameplay movement/combat/inventory inputs while an external UI modal (e.g. Kut Shrine) is open,
        /// and routes Escape to onCancelRequested instead of Pause.
        /// </summary>
        public void SetExternalModalState(bool isOpen, Action onCancelRequested = null)
        {
            _externalModalOpen = isOpen;
            _onExternalModalCancel = isOpen ? onCancelRequested : null;

            if (isOpen && visualRig != null)
            {
                visualRig.SetMoveSpeed(0f);
            }
        }

        /// <summary>
        /// Zero-GC UI hit test using EventSystem.RaycastAll so UI clicks never leak into attacks or active skills.
        /// </summary>
        public bool IsPointerOverUI(Vector2 screenPos)
        {
            return IsScreenPositionOverUI(screenPos);
        }

        /// <summary>
        /// Applies a temporary movement slow (e.g., from forest path traps).
        /// </summary>
        public void ApplySlow(float speedMultiplier, float duration)
        {
            float clampedMult = Mathf.Clamp(speedMultiplier, 0.15f, 1f);
            if (_slowTimer <= 0f || clampedMult < _slowMultiplier)
                _slowMultiplier = clampedMult;

            _slowTimer = Mathf.Max(_slowTimer, duration);
        }

        private void ResolveInputActions()
        {
            if (inputActions == null)
                return;

            _moveAction = inputActions.FindAction("Player/Move", throwIfNotFound: false);
            _attackAction = inputActions.FindAction("Player/Attack", throwIfNotFound: false);
        }

        private bool HandleGlobalAndModalInputs()
        {
            Keyboard kb = Keyboard.current;

            // External modal (e.g. Kut Blessing Shrine choice card): block gameplay & Tab/I, route Esc to modal cancel.
            if (_externalModalOpen)
            {
                if (kb != null && kb.escapeKey.wasPressedThisFrame)
                {
                    Action cancel = _onExternalModalCancel;
                    cancel?.Invoke();
                }
                return true;
            }

            if (kb == null)
                return false;

            GameManager gm = GameManager.Instance;
            if (gm == null)
                return false;

            GameState state = gm.State;

            // Escape closes Lore / Inventory or toggles Pause.
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (state == GameState.LoreReading)
                {
                    IssizOrman.UI.RuneDecodeOverlay overlay = FindFirstObjectByType<IssizOrman.UI.RuneDecodeOverlay>();
                    if (overlay == null || !overlay.SkipModalDecodeIfRunning())
                    {
                        gm.CloseLoreSign();
                    }
                    return true;
                }
                if (state == GameState.InventoryOpen)
                {
                    gm.ToggleInventory();
                    return true;
                }
                if (state == GameState.Playing || state == GameState.Paused)
                {
                    gm.TogglePause();
                    return true;
                }
                return false;
            }

            // E closes Lore Modal when reading (first press finishes wave decode if still animating).
            if (state == GameState.LoreReading && kb.eKey.wasPressedThisFrame)
            {
                IssizOrman.UI.RuneDecodeOverlay overlay = FindFirstObjectByType<IssizOrman.UI.RuneDecodeOverlay>();
                if (overlay == null || !overlay.SkipModalDecodeIfRunning())
                {
                    gm.CloseLoreSign();
                }
                return true;
            }

            // Tab or I toggles Inventory during Playing or InventoryOpen.
            if ((state == GameState.Playing || state == GameState.InventoryOpen) &&
                (kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame))
            {
                gm.ToggleInventory();
                return true;
            }

            return false;
        }

        /// <summary>
        /// Executes a high-priority buffered evade (Space Roll or Alt Sidestep) triggered by
        /// MeleeComboStateMachine the instant CanDashCancel opens.
        /// </summary>
        public bool ExecuteBufferedDashFromCombat()
        {
            if (IsDashing)
                return false;

            bool wantSidestep = _bufferedEvadeIsSidestep;
            _bufferedDashTimer = 0f;
            _bufferedEvadeIsSidestep = false;

            if (wantSidestep)
            {
                TryStartSidestep();
            }
            else
            {
                TryStartDash();
            }

            return IsDashing;
        }

        /// <summary>
        /// Public entry point for Witcher-style tight Alt Sidestep Evade (also usable by tests/UI).
        /// </summary>
        public bool TrySidestepEvade(Vector3 optionalDirection = default)
        {
            if (IsDashing || _sidestepCooldownTimer > 0f)
                return false;

            if (playerCombat != null && !playerCombat.CanDashCancel)
            {
                float bufWin = Mathf.Max(0.18f, dashCancelBufferWindow);
                _bufferedDashTimer = bufWin;
                _bufferedEvadeIsSidestep = true;
                Vector3 reqDir = optionalDirection.sqrMagnitude > 0.01f ? optionalDirection.normalized : ResolveSidestepDirection();
                playerCombat.NotifyDashRequested(reqDir, bufWin);
                return false;
            }

            TryStartSidestep(optionalDirection);
            return IsSidestepping;
        }

        private void HandleGameplayInputs()
        {
            Keyboard kb = Keyboard.current;

            // Interact (E)
            if (kb != null && kb.eKey.wasPressedThisFrame && playerInteractor != null)
            {
                playerInteractor.TryInteract();
            }

            // Drink Healing Potion (Q or 1)
            if (kb != null && (kb.qKey.wasPressedThisFrame || kb.digit1Key.wasPressedThisFrame) && playerInventory != null)
            {
                playerInventory.TryUseHealingPotion();
            }

            // Witcher-Style Quick Sidestep Evade (LeftAlt / RightAlt)
            bool altPressed = kb != null && (kb.leftAltKey.wasPressedThisFrame || kb.rightAltKey.wasPressedThisFrame);
            bool rollPressed = kb != null && (kb.spaceKey.wasPressedThisFrame || kb.leftShiftKey.wasPressedThisFrame);

            if (altPressed)
            {
                if (playerCombat == null || playerCombat.CanDashCancel)
                {
                    _bufferedDashTimer = 0f;
                    _bufferedEvadeIsSidestep = false;
                    TryStartSidestep();
                }
                else
                {
                    float bufWin = Mathf.Max(0.18f, dashCancelBufferWindow);
                    _bufferedDashTimer = bufWin;
                    _bufferedEvadeIsSidestep = true;
                    playerCombat.NotifyDashRequested(ResolveSidestepDirection(), bufWin);
                }
            }
            else if (rollPressed)
            {
                if (playerCombat == null || playerCombat.CanDashCancel)
                {
                    _bufferedDashTimer = 0f;
                    _bufferedEvadeIsSidestep = false;
                    TryStartDash();
                }
                else
                {
                    float bufWin = Mathf.Max(0.18f, dashCancelBufferWindow);
                    _bufferedDashTimer = bufWin;
                    _bufferedEvadeIsSidestep = false;
                    Vector3 moveDir = ReadMoveDirectionWorld();
                    playerCombat.NotifyDashRequested(moveDir.sqrMagnitude > 0.01f ? moveDir : _facingDirection, bufWin);
                }
            }
            else if (_bufferedDashTimer > 0f)
            {
                _bufferedDashTimer = Mathf.Max(0f, _bufferedDashTimer - Time.deltaTime);
                if (playerCombat == null || playerCombat.CanDashCancel)
                {
                    bool wantSidestep = _bufferedEvadeIsSidestep;
                    _bufferedDashTimer = 0f;
                    _bufferedEvadeIsSidestep = false;
                    if (wantSidestep)
                        TryStartSidestep();
                    else
                        TryStartDash();
                }
            }

            // Unified Sword Attack: works in PC Game View (Mouse LMB), Unity Device Simulator (Touch/Pointer),
            // InputActionAsset Player/Attack (Gamepad/Enter/Mouse), and keyboard J — debounced to 1 swing/frame.
            if (!IsDashing && playerCombat != null && TryConsumeAttackInput(out bool hasPointerPos, out Vector2 pointerScreenPos))
            {
                Vector3 aimDir = hasPointerPos
                    ? playerCombat.GetPointerAimDirection(pointerScreenPos, _facingDirection)
                    : _facingDirection;

                Vector3 resolvedAim = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : _facingDirection;
                if (!playerCombat.IsAttacking)
                {
                    _facingDirection = resolvedAim;
                }

                playerCombat.TryAttack(resolvedAim);
            }

            // Unlockable Kut Active Skill (RMB with zero-GC UI RaycastAll blocking, or keyboard F).
            if (!IsDashing && playerCombat != null && TryConsumeActiveSkillInput(out bool hasSkillPointer, out Vector2 skillScreenPos))
            {
                Vector3 skillAim = hasSkillPointer
                    ? playerCombat.GetPointerAimDirection(skillScreenPos, _facingDirection)
                    : playerCombat.GetMouseAimDirection(_facingDirection);

                if (playerCombat.TryActiveSkill(skillAim))
                {
                    if (skillAim.sqrMagnitude > 0.001f)
                    {
                        _facingDirection = skillAim.normalized;
                        if (visualRig != null)
                            visualRig.SetFacing(_facingDirection);
                    }
                }
            }
        }

        private bool TryConsumeActiveSkillInput(out bool hasPointerPosition, out Vector2 pointerScreenPos)
        {
            hasPointerPosition = false;
            pointerScreenPos = Vector2.zero;

            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame)
            {
                Vector2 screenPos = mouse.position.ReadValue();
                if (!IsScreenPositionOverUI(screenPos))
                {
                    hasPointerPosition = true;
                    pointerScreenPos = screenPos;
                    return true;
                }
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.fKey.wasPressedThisFrame)
            {
                return true;
            }

            return false;
        }

        private bool TryConsumeAttackInput(out bool hasPointerPosition, out Vector2 pointerScreenPos)
        {
            hasPointerPosition = false;
            pointerScreenPos = Vector2.zero;

            Mouse mouse = Mouse.current;
            Touchscreen touch = Touchscreen.current;
            Pointer pointer = Pointer.current;
            Keyboard kb = Keyboard.current;

            bool touchPressed = touch != null && touch.primaryTouch.press.wasPressedThisFrame;
            bool mousePressed = mouse != null && mouse.leftButton.wasPressedThisFrame;
            bool pointerPressed = pointer != null && pointer.press.wasPressedThisFrame;

            if (touchPressed || mousePressed || pointerPressed)
            {
                Vector2 screenPos = touchPressed
                    ? touch.primaryTouch.position.ReadValue()
                    : (mousePressed ? mouse.position.ReadValue() : pointer.position.ReadValue());

                if (!IsScreenPositionOverUI(screenPos))
                {
                    hasPointerPosition = true;
                    pointerScreenPos = screenPos;
                    return true;
                }
            }

            if (_attackAction != null && _attackAction.WasPressedThisFrame())
            {
                InputControl activeControl = _attackAction.activeControl;
                if (activeControl != null && activeControl.device is Pointer activePointer)
                {
                    // Avoid double-firing on Touchscreen tap release after press-down was already handled.
                    if (!string.Equals(activeControl.name, "tap", StringComparison.OrdinalIgnoreCase))
                    {
                        Vector2 screenPos = activePointer.position.ReadValue();
                        if (!IsScreenPositionOverUI(screenPos))
                        {
                            hasPointerPosition = true;
                            pointerScreenPos = screenPos;
                            return true;
                        }
                    }
                }
                else
                {
                    // Non-pointer binding (Gamepad buttonWest, Keyboard Enter, etc.).
                    return true;
                }
            }

            if (kb != null && kb.jKey.wasPressedThisFrame)
            {
                return true;
            }

            return false;
        }

        private bool IsScreenPositionOverUI(Vector2 screenPos)
        {
            EventSystem es = EventSystem.current;
            if (es == null)
                return false;

            if (_uiPointerEventData == null)
                _uiPointerEventData = new PointerEventData(es);

            _uiPointerEventData.Reset();
            _uiPointerEventData.position = screenPos;
            _uiRaycastResults.Clear();
            es.RaycastAll(_uiPointerEventData, _uiRaycastResults);

            for (int i = 0; i < _uiRaycastResults.Count; i++)
            {
                GameObject hitObj = _uiRaycastResults[i].gameObject;
                if (hitObj != null && hitObj.activeInHierarchy)
                    return true;
            }

            return false;
        }

        private void UpdateMovement(float dt)
        {
            Vector3 moveDir = ReadMoveDirectionWorld();

            if (_sidestepTimer > 0f)
            {
                float dur = Mathf.Max(0.08f, sidestepDuration);
                _sidestepElapsed = Mathf.Min(dur, _sidestepElapsed + dt);
                _sidestepTimer = Mathf.Max(0f, dur - _sidestepElapsed);

                // Snappy Witcher-style ease-out footwork curve (fast burst -> crisp planted stop)
                const float k = 3.8f;
                float u = Mathf.Clamp01(_sidestepElapsed / dur);
                float progress = (1f - Mathf.Exp(-k * u)) / (1f - Mathf.Exp(-k));
                float targetMoved = sidestepDistance * Mathf.Clamp01(progress);
                float stepDist = Mathf.Max(0f, targetMoved - _sidestepMoved);
                _sidestepMoved = targetMoved;

                Vector3 horizontalMove = dt > 0.00001f ? (_sidestepDirection * (stepDist / dt)) : Vector3.zero;
                ApplyGravityAndMove(horizontalMove, dt);

                // Keep combat stance facing the threat while leaning nimbly into the sidestep!
                if (visualRig != null)
                {
                    visualRig.SetFacing(_sidestepCombatFacing);
                    visualRig.SetMoveSpeed(Mathf.Lerp(4.2f, 0.8f, u));
                    visualRig.SetEvadeLean(_sidestepDirection, Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI));
                }

                // Tight i-frames cover first 90% of sidestep
                if (_health != null && u > 0.90f && _dashTimer <= 0f)
                {
                    _health.IsInvulnerable = false;
                }

                if (_sidestepTimer <= 0f)
                {
                    EndDashVisuals(invokeDashEnded: true);
                }
                return;
            }

            if (_dashTimer > 0f)
            {
                _dashTimer -= dt;
                Vector3 horizontalMove = _dashDirection * dashSpeed;
                ApplyGravityAndMove(horizontalMove, dt);

                if (visualRig != null)
                {
                    visualRig.SetFacing(_dashDirection);
                    visualRig.SetMoveSpeed(dashSpeed);
                }

                _dashTrailTimer -= dt;
                if (_dashTrailTimer <= 0f)
                {
                    _dashTrailTimer = Mathf.Max(0.02f, dashTrailInterval);
                    SpawnSpriteDashAfterimage();
                }

                if (_dashTimer <= 0f)
                {
                    EndDashVisuals(invokeDashEnded: true);
                }
                return;
            }

            bool isMoveLocked = _moveLockTimer > 0f;
            bool isFacingLocked = _facingLockTimer > 0f;
            bool isMoving = !isMoveLocked && moveDir.sqrMagnitude > 0.01f;

            // Synchronized movement cancel during late recovery: exits recovery + Animator CanMoveCancel simultaneously (zero foot-sliding).
            if (isMoving && playerCombat != null && playerCombat.HasArmedAttack && playerCombat.CanMoveCancel)
            {
                playerCombat.NotifyMovementDuringRecovery();
                _facingLockTimer = 0f;
                isFacingLocked = false;
            }

            bool isAttacking = playerCombat != null && playerCombat.IsAttacking;

            if (isFacingLocked)
            {
                _facingDirection = _lockedFacingDirection;
                if (visualRig != null)
                    visualRig.SetFacing(_lockedFacingDirection);
            }
            else if (isAttacking && playerCombat.LastAimDirection.sqrMagnitude > 0.001f)
            {
                _facingDirection = playerCombat.LastAimDirection.normalized;
                if (visualRig != null)
                    visualRig.SetFacing(_facingDirection);
            }
            else if (isMoving)
            {
                _facingDirection = moveDir.normalized;
                if (visualRig != null)
                    visualRig.SetFacing(_facingDirection);
            }

            float speedFactor = MoveSpeedMultiplier * _slowMultiplier;
            float currentSpeed = moveSpeed * speedFactor;
            // Guardrail #6: Keep standing sword swings and skill casts strictly planted (MoveSpeed = 0f).
            Vector3 horizontalVelocity = isMoving ? moveDir * currentSpeed : Vector3.zero;
            Vector3 lungeVelocity = ComputeAttackLungeVelocity(dt);
            ApplyGravityAndMove(horizontalVelocity + lungeVelocity, dt);

            if (visualRig != null)
            {
                if (isMoving)
                {
                    float actualHorizSpeed = new Vector2(_controller.velocity.x, _controller.velocity.z).magnitude;
                    visualRig.SetMoveSpeed(Mathf.Max(actualHorizSpeed, currentSpeed * moveDir.magnitude * 0.5f));
                }
                else
                {
                    visualRig.SetMoveSpeed(0f);
                }
            }

            if (isMoving && _controller.isGrounded)
            {
                _footstepTimer -= dt;
                if (_footstepTimer <= 0f)
                {
                    _footstepTimer = footstepInterval / Mathf.Max(0.45f, speedFactor);
                    AudioManager audio = AudioManager.Instance;
                    if (audio != null)
                        audio.PlayFootstep();
                }
            }
            else
            {
                _footstepTimer = Mathf.Min(_footstepTimer, 0.08f);
            }
        }

        private void ApplyGravityAndMove(Vector3 horizontalVelocity, float dt)
        {
            if (_controller.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            else
            {
                _verticalVelocity += gravity * dt;
            }

            Vector3 velocity = horizontalVelocity;
            velocity.y = _verticalVelocity;
            _controller.Move(velocity * dt);
        }

        private Vector3 ReadMoveDirectionWorld()
        {
            Vector2 input = Vector2.zero;

            if (_moveAction != null)
            {
                input = _moveAction.ReadValue<Vector2>();
            }

            // Direct keyboard fallback ensures WASD & Arrow Keys always work cleanly.
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                float kx = 0f;
                float ky = 0f;

                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) kx += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) kx -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) ky += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) ky -= 1f;

                if (Mathf.Abs(kx) > 0.01f || Mathf.Abs(ky) > 0.01f)
                {
                    input = new Vector2(kx, ky);
                }
            }

            if (input.sqrMagnitude > 1f)
                input.Normalize();

            if (input.sqrMagnitude < 0.001f)
                return Vector3.zero;

            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 camForward = cam.transform.forward;
                camForward.y = 0f;
                Vector3 camRight = cam.transform.right;
                camRight.y = 0f;

                if (camForward.sqrMagnitude > 0.001f && camRight.sqrMagnitude > 0.001f)
                {
                    Vector3 worldDir = camForward.normalized * input.y + camRight.normalized * input.x;
                    if (worldDir.sqrMagnitude > 1f)
                        worldDir.Normalize();
                    return worldDir;
                }
            }

            return new Vector3(input.x, 0f, input.y);
        }

        private Vector3 ResolveSidestepDirection(Vector3 optionalDirection = default)
        {
            optionalDirection.y = 0f;
            if (optionalDirection.sqrMagnitude > 0.01f)
                return optionalDirection.normalized;

            Vector3 moveDir = ReadMoveDirectionWorld();
            if (moveDir.sqrMagnitude > 0.01f)
                return moveDir.normalized;

            // No WASD held: nimble back-diagonal lateral weave relative to facing (just like Witcher 3 Alt tap!)
            Vector3 right = Vector3.Cross(Vector3.up, _facingDirection).normalized;
            Vector3 weave = (right * 0.78f - _facingDirection * 0.62f);
            weave.y = 0f;
            return weave.sqrMagnitude > 0.001f ? weave.normalized : -_facingDirection;
        }

        private void TryStartSidestep(Vector3 optionalDirection = default)
        {
            if (IsDashing || _sidestepCooldownTimer > 0f)
                return;

            ClearAttackLunge();
            ClearTemporaryMoveLock();
            if (playerCombat != null)
                playerCombat.CancelActiveAttackForDash();

            _sidestepDirection = ResolveSidestepDirection(optionalDirection);
            // Keep facing toward nearest combat target / current combat axis for immediate counter-slash!
            _sidestepCombatFacing = _facingDirection.sqrMagnitude > 0.001f ? _facingDirection.normalized : transform.forward;
            _sidestepTimer = Mathf.Max(0.10f, sidestepDuration);
            _sidestepElapsed = 0f;
            _sidestepMoved = 0f;
            _sidestepCooldownTimer = EffectiveSidestepCooldown;

            if (_health != null)
                _health.IsInvulnerable = true;

            if (visualRig != null)
            {
                visualRig.SetDashing(false);
                visualRig.SetFacing(_sidestepCombatFacing);
                visualRig.SetEvadeLean(_sidestepDirection, 1f);
                visualRig.SetAlpha(sidestepGhostAlpha);
            }

            AudioManager audio = AudioManager.Instance;
            if (audio != null)
                audio.PlayDash();

            OnDashStarted?.Invoke();
        }

        private void TryStartDash()
        {
            if (IsDashing || _dashCooldownTimer > 0f)
                return;

            // Cleanly cancel any recovery attack / lunge / move-lock so DashRoll i-frames take over immediately.
            ClearAttackLunge();
            ClearTemporaryMoveLock();
            if (playerCombat != null)
                playerCombat.CancelActiveAttackForDash();

            Vector3 moveDir = ReadMoveDirectionWorld();
            _dashDirection = moveDir.sqrMagnitude > 0.01f ? moveDir.normalized : _facingDirection;
            _facingDirection = _dashDirection;

            _dashTimer = dashDuration;
            _dashCooldownTimer = EffectiveDashCooldown;
            _dashTrailTimer = 0f;

            if (_health != null)
                _health.IsInvulnerable = true;

            if (visualRig != null)
            {
                visualRig.SetFacing(_dashDirection);
                visualRig.SetDashing(true);
                visualRig.SetAlpha(dashGhostAlpha);
            }
            SpawnSpriteDashAfterimage();
            AudioManager audio = AudioManager.Instance;
            if (audio != null)
                audio.PlayDash();
            NotifyDashCooldown(1f);
            OnDashStarted?.Invoke();
        }

        private Vector3 ComputeAttackLungeVelocity(float dt)
        {
            if (_lungeRemainingDuration <= 0f || _lungeTotalDistance <= 0.001f || dt <= 0.00001f)
                return Vector3.zero;

            if (IsEnemyWithinLungeClamp(_lungeDirection))
            {
                ClearAttackLunge();
                return Vector3.zero;
            }

            _lungeElapsed = Mathf.Min(_lungeDuration, _lungeElapsed + dt);
            _lungeRemainingDuration = Mathf.Max(0f, _lungeDuration - _lungeElapsed);

            // Exponentially decaying displacement curve normalized so total displacement == _lungeTotalDistance.
            const float decayRate = 4.2f;
            float normDenom = 1f - Mathf.Exp(-decayRate);
            float u = _lungeDuration > 0.0001f ? Mathf.Clamp01(_lungeElapsed / _lungeDuration) : 1f;
            float progress = normDenom > 0.0001f ? (1f - Mathf.Exp(-decayRate * u)) / normDenom : 1f;

            float targetMoved = _lungeTotalDistance * Mathf.Clamp01(progress);
            float stepDistance = Mathf.Max(0f, targetMoved - _lungeMovedDistance);
            _lungeMovedDistance = targetMoved;

            if (_lungeRemainingDuration <= 0f)
            {
                ClearAttackLunge();
            }

            return _lungeDirection * (stepDistance / dt);
        }

        private float ComputeSafeLungeDistance(Vector3 dir, float requestedDistance)
        {
            float clampDist = Mathf.Max(0.25f, attackLungeEnemyClampDistance);
            float queryRadius = clampDist + requestedDistance + 0.55f;
            Vector3 probeOrigin = transform.position + Vector3.up * 0.85f;
            int mask = playerCombat != null ? (int)playerCombat.hitLayerMask : ~0;

            int hitCount = Physics.OverlapSphereNonAlloc(
                probeOrigin,
                queryRadius,
                _lungeBlockBuffer,
                mask,
                QueryTriggerInteraction.Ignore
            );

            float allowedDistance = requestedDistance;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _lungeBlockBuffer[i];
                if (col == null || col.transform.IsChildOf(transform))
                    continue;

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable == null)
                    continue;

                HealthComponent targetHealth = col.GetComponentInParent<HealthComponent>();
                if (targetHealth != null && targetHealth.IsDead)
                    continue;

                Vector3 closest = (col is MeshCollider mc && !mc.convex) ? col.bounds.ClosestPoint(probeOrigin) : col.ClosestPoint(probeOrigin);
                Vector3 toTarget = closest - transform.position;
                toTarget.y = 0f;

                float forwardDot = Vector3.Dot(toTarget, dir);
                if (forwardDot < -0.05f)
                    continue;

                float lateralSqr = (toTarget - dir * forwardDot).sqrMagnitude;
                if (lateralSqr > 0.68f * 0.68f)
                    continue;

                if (forwardDot <= clampDist)
                    return 0f;

                float maxBeforeTarget = Mathf.Max(0f, forwardDot - clampDist);
                if (maxBeforeTarget < allowedDistance)
                    allowedDistance = maxBeforeTarget;
            }

            return allowedDistance;
        }

        private bool IsEnemyWithinLungeClamp(Vector3 dir)
        {
            float clampDist = Mathf.Max(0.25f, attackLungeEnemyClampDistance);
            Vector3 probeOrigin = transform.position + Vector3.up * 0.85f;
            int mask = playerCombat != null ? (int)playerCombat.hitLayerMask : ~0;

            int hitCount = Physics.OverlapSphereNonAlloc(
                probeOrigin,
                clampDist + 0.35f,
                _lungeBlockBuffer,
                mask,
                QueryTriggerInteraction.Ignore
            );

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _lungeBlockBuffer[i];
                if (col == null || col.transform.IsChildOf(transform))
                    continue;

                if (col.GetComponentInParent<IDamageable>() == null)
                    continue;

                HealthComponent targetHealth = col.GetComponentInParent<HealthComponent>();
                if (targetHealth != null && targetHealth.IsDead)
                    continue;

                Vector3 closest = (col is MeshCollider mc && !mc.convex) ? col.bounds.ClosestPoint(probeOrigin) : col.ClosestPoint(probeOrigin);
                Vector3 toTarget = closest - transform.position;
                toTarget.y = 0f;

                float forwardDot = Vector3.Dot(toTarget, dir);
                if (forwardDot < -0.05f || forwardDot > clampDist)
                    continue;

                float lateralSqr = (toTarget - dir * forwardDot).sqrMagnitude;
                if (lateralSqr <= 0.68f * 0.68f)
                    return true;
            }

            return false;
        }

        private void EndDashVisuals(bool invokeDashEnded)
        {
            bool wasEvading = _dashTimer > 0f || _sidestepTimer > 0f;
            _dashTimer = 0f;
            _sidestepTimer = 0f;
            _sidestepElapsed = 0f;
            _sidestepMoved = 0f;
            if (_health != null)
                _health.IsInvulnerable = false;

            if (visualRig != null)
            {
                visualRig.SetDashing(false);
                visualRig.SetEvadeLean(Vector3.zero, 0f);
                visualRig.SetAlpha(1f);
            }

            // Fire OnDashEnded AFTER clearing evade invulnerability so Yel Adımı post-evade buffs stick cleanly.
            if (invokeDashEnded && wasEvading)
            {
                OnDashEnded?.Invoke();
            }
        }

        private void SpawnSpriteDashAfterimage()
        {
            if (visualRig == null || visualRig.customSpriteRenderer == null)
                return;

            SpriteRenderer source = visualRig.customSpriteRenderer;
            if (!source.gameObject.activeInHierarchy || source.sprite == null)
                return;

            GameObject ghostObj = new GameObject("DashAfterimage");
            Transform t = ghostObj.transform;
            t.position = source.transform.position - _dashDirection * 0.08f;
            t.rotation = source.transform.rotation;
            t.localScale = source.transform.lossyScale;

            SpriteRenderer sr = ghostObj.AddComponent<SpriteRenderer>();
            sr.sprite = source.sprite;
            sr.flipX = source.flipX;
            sr.flipY = source.flipY;
            sr.sharedMaterial = source.sharedMaterial;
            sr.sortingLayerID = source.sortingLayerID;
            sr.sortingOrder = source.sortingOrder - 1;
            sr.color = dashTrailColor;

            _afterimages.Add(new DashAfterimage
            {
                Object = ghostObj,
                Renderer = sr,
                Remaining = dashTrailLifetime,
                Duration = Mathf.Max(0.04f, dashTrailLifetime),
                BaseColor = dashTrailColor
            });
        }

        private void UpdateAfterimages(float dt)
        {
            if (_afterimages.Count == 0 || dt <= 0f)
                return;

            for (int i = _afterimages.Count - 1; i >= 0; i--)
            {
                DashAfterimage item = _afterimages[i];
                item.Remaining -= dt;

                if (item.Remaining <= 0f || item.Object == null || item.Renderer == null)
                {
                    if (item.Object != null)
                        Destroy(item.Object);
                    _afterimages.RemoveAt(i);
                    continue;
                }

                float t = Mathf.Clamp01(item.Remaining / item.Duration);
                Color c = item.BaseColor;
                c.a = item.BaseColor.a * t * t;
                item.Renderer.color = c;
                _afterimages[i] = item;
            }
        }

        private void ClearAllAfterimages()
        {
            for (int i = 0; i < _afterimages.Count; i++)
            {
                if (_afterimages[i].Object != null)
                    Destroy(_afterimages[i].Object);
            }
            _afterimages.Clear();
        }

        private void UpdateDashCooldown(float dt)
        {
            if (_sidestepCooldownTimer > 0f)
            {
                _sidestepCooldownTimer = Mathf.Max(0f, _sidestepCooldownTimer - dt);
            }

            if (_dashCooldownTimer <= 0f)
                return;

            _dashCooldownTimer = Mathf.Max(0f, _dashCooldownTimer - dt);
            float effectiveCooldown = EffectiveDashCooldown;
            float normalized = effectiveCooldown > 0.001f ? Mathf.Clamp01(_dashCooldownTimer / effectiveCooldown) : 0f;
            NotifyDashCooldown(normalized);
        }

        private void NotifyDashCooldown(float normalized)
        {
            if (Mathf.Approximately(DashCooldownNormalized, normalized) && normalized > 0f && normalized < 1f)
                return;

            DashCooldownNormalized = normalized;
            OnDashCooldownChanged?.Invoke(DashCooldownNormalized);
        }

        private void UpdateSlowTimer(float dt)
        {
            if (_slowTimer <= 0f)
                return;

            _slowTimer -= dt;
            if (_slowTimer <= 0f)
            {
                _slowTimer = 0f;
                _slowMultiplier = 1f;
            }
        }

        private void UpdateActionLockTimers(float dt)
        {
            if (_moveLockTimer > 0f)
                _moveLockTimer = Mathf.Max(0f, _moveLockTimer - dt);

            if (_facingLockTimer > 0f)
                _facingLockTimer = Mathf.Max(0f, _facingLockTimer - dt);
        }

        private void TrySubscribeGameManager()
        {
            if (_subscribedToGameManager || GameManager.Instance == null)
                return;

            GameManager.Instance.OnRunStarted += HandleRunStarted;
            _subscribedToGameManager = true;
        }

        private void HandleRunStarted()
        {
            ResetRunBuffs();
            _facingDirection = Vector3.forward;
            if (visualRig != null)
                visualRig.SetFacing(_facingDirection);
        }

        private void HandlePlayerDamaged(int amount, Vector3 hitDirection, GameObject source)
        {
            AudioManager audio = AudioManager.Instance;
            if (audio != null)
                audio.PlayPlayerHurt();
            CameraFollow3D cam = CameraFollow3D.Instance;
            if (cam != null)
                cam.Shake(0.24f, 0.15f);
            if (!IsDashing && (_health == null || !_health.IsDead))
            {
                // Brief stagger move-lock prevents foot-sliding during the full-body Hit clip
                ApplyTemporaryMoveLock(0.18f);
                if (visualRig != null)
                    visualRig.TriggerHitReact();
            }
        }

        private void HandlePlayerDied()
        {
            ClearAttackLunge();
            ClearTemporaryMoveLock();
            EndDashVisuals(invokeDashEnded: false);
            if (visualRig != null)
            {
                visualRig.SetMoveSpeed(0f);
                visualRig.TriggerDeath();
            }
        }
    }
}
