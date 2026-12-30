using UnityEngine;

namespace IssizOrman.Core
{
    /// <summary>
    /// Smooth 51-degree 3/4 isometric gameplay camera with subtle movement look-ahead,
    /// damped screen shake, AND a low-angle living Main Menu diorama framing that smoothly
    /// swoops into gameplay when the player clicks Start (zero scene reload).
    /// </summary>
    public class CameraFollow3D : MonoBehaviour
    {
        public static CameraFollow3D Instance { get; private set; }

        [Header("Gameplay Follow Target")]
        public Transform target;
        public Vector3 offset = new Vector3(0f, 10.5f, -9.2f);
        public float pitchAngle = 51f;
        public float yawAngle = 0f;

        [Tooltip("Damping time for smooth follow.")]
        public float smoothTime = 0.14f;

        [Tooltip("Applies the fixed 3/4 isometric pitch/yaw angle during gameplay.")]
        public bool lockRotationToPitch = true;

        [Header("Movement Look-Ahead")]
        [Tooltip("Subtle horizontal look-ahead in the player's travel direction to reveal upcoming traps and wolves.")]
        public float lookAheadDistance = 1.2f;
        public float lookAheadSmooth = 4.5f;
        public float lookAheadReturnSmooth = 2.6f;

        [Header("Living Main Menu Diorama")]
        [Tooltip("When enabled, frames Alp + Campfire from a low atmospheric angle on the right third during MainMenu.")]
        public bool enableMenuDiorama = true;
        public Vector3 menuCameraOffset = new Vector3(-1.4f, 3.3f, -5.8f);
        [Tooltip("Look-at offset relative to Player. Negative X aims left of Alp so Alp + Campfire sit cleanly on the right third, leaving the left third open for title & buttons.")]
        public Vector3 menuLookTargetOffset = new Vector3(-1.8f, 0.9f, 0.5f);
        public float menuSwayAmplitude = 0.32f;
        public float menuSwayFrequency = 0.15f;
        public float menuToPlaySwoopDuration = 0.95f;

        [Header("Directional Impact Bump")]
        [Tooltip("Hard safety cap (meters) on horizontal directional impact camera bump so the 51-degree view never clips ground or disorients.")]
        [Range(0.08f, 0.28f)] public float maxDirectionalBumpDistance = 0.24f;

        private Vector3 _velocity;
        private Vector3 _basePosition;
        private Vector3 _lastTargetPosition;
        private Vector3 _currentLookAhead;
        private bool _initialized;

        private float _shakeTimeRemaining;
        private float _shakeDuration;
        private float _shakeIntensity;

        private Vector3 _bumpOffset;
        private Vector3 _bumpVelocity;
        private Vector3 _bumpPushStart;
        private Vector3 _bumpPushTarget;
        private float _bumpPushElapsed;
        private float _bumpPushDuration;
        private float _bumpReturnDuration = 0.11f;
        private bool _isBumpPushing;

        private bool _subscribedToGameManager;
        private bool _wasInMenuFrame;
        private bool _isSwoopingFromMenu;
        private float _swoopElapsed;
        private Vector3 _swoopStartPos;
        private Quaternion _swoopStartRot = Quaternion.identity;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            _basePosition = transform.position;
        }

        private void OnEnable()
        {
            TrySubscribeGameManager();
        }

        private void Start()
        {
            TrySubscribeGameManager();
            TryResolveTarget();
            SnapToInitialPose();
        }

        private void OnDisable()
        {
            if (_subscribedToGameManager && GameManager.Instance != null)
            {
                GameManager.Instance.OnGameStateChanged -= HandleGameStateChanged;
            }
            _subscribedToGameManager = false;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void LateUpdate()
        {
            if (!_subscribedToGameManager)
                TrySubscribeGameManager();

            if (target == null)
            {
                TryResolveTarget();
                if (target == null)
                    return;
            }

            if (!_initialized)
            {
                SnapToInitialPose();
                return;
            }

            GameState state = GameManager.Instance != null ? GameManager.Instance.State : GameState.Playing;

            // 1. Living Main Menu Diorama (low atmospheric angle + gentle sine sway)
            if (enableMenuDiorama && state == GameState.MainMenu)
            {
                _wasInMenuFrame = true;
                _isSwoopingFromMenu = false;
                ResetImpulses();
                ComputeMenuDioramaPose(out Vector3 menuPos, out Quaternion menuRot);
                transform.position = menuPos;
                transform.rotation = menuRot;
                _basePosition = menuPos;
                _lastTargetPosition = target.position;
                _currentLookAhead = Vector3.zero;
                return;
            }

            // 2. Smooth 0.95s SmoothStep swoop from Main Menu diorama into 51-degree gameplay camera
            if (_isSwoopingFromMenu)
            {
                if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                {
                    return;
                }

                ResetImpulses();
                float swoopDt = Time.unscaledDeltaTime;
                _swoopElapsed += swoopDt;
                float duration = Mathf.Max(0.15f, menuToPlaySwoopDuration);
                float rawT = Mathf.Clamp01(_swoopElapsed / duration);
                float smoothT = rawT * rawT * (3f - 2f * rawT); // SmoothStep

                Vector3 gameplayPos = target.position + offset;
                Quaternion gameplayRot = Quaternion.Euler(pitchAngle, yawAngle, 0f);

                _basePosition = Vector3.Lerp(_swoopStartPos, gameplayPos, smoothT);
                transform.position = _basePosition;
                transform.rotation = Quaternion.Slerp(_swoopStartRot, gameplayRot, smoothT);
                _lastTargetPosition = target.position;
                _velocity = Vector3.zero;

                if (rawT >= 1f)
                {
                    _isSwoopingFromMenu = false;
                    _basePosition = gameplayPos;
                    transform.position = gameplayPos;
                    transform.rotation = gameplayRot;
                }
                return;
            }

            // 3. Standard Gameplay 3/4 Follow + Look-Ahead + Terrain Clearance + Directional Bump + Shake
            float dt = Time.deltaTime;
            if (dt > 0.0001f)
            {
                UpdateLookAhead(dt);
                Vector3 desiredPos = target.position + offset + _currentLookAhead;
                // Keep camera safely above uneven Unity Terrain hillsides
                Terrain activeTerrain = Terrain.activeTerrain;
                if (activeTerrain != null)
                {
                    float terrainY = activeTerrain.SampleHeight(desiredPos) + activeTerrain.transform.position.y;
                    float minCamY = terrainY + 2.4f;
                    if (desiredPos.y < minCamY)
                        desiredPos.y = minCamY;
                }
                _basePosition = Vector3.SmoothDamp(_basePosition, desiredPos, ref _velocity, smoothTime);
            }

            // Uses unscaledDeltaTime whenever timeScale > 0 so impulses & spring recovery
            // stay crisp during HitStop (timeScale = 0.05f), while immediately silencing shake
            // when paused / inside UI modals (timeScale == 0) so choosing a Kut blessing NEVER shakes infinitely!
            bool isPaused = Time.timeScale <= 0.0001f;
            float impulseDt = !isPaused ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : 0f;
            UpdateDirectionalBump(impulseDt);

            Vector3 shakeOffset = Vector3.zero;
            if (isPaused)
            {
                _shakeTimeRemaining = 0f;
                _shakeDuration = 0f;
                _shakeIntensity = 0f;
            }
            else if (_shakeTimeRemaining > 0f)
            {
                _shakeTimeRemaining = Mathf.Max(0f, _shakeTimeRemaining - impulseDt);

                float normalized = _shakeDuration > 0.0001f ? _shakeTimeRemaining / _shakeDuration : 0f;
                float currentMag = _shakeIntensity * normalized;
                shakeOffset = new Vector3(
                    Random.Range(-1f, 1f) * currentMag,
                    Random.Range(-0.6f, 0.6f) * currentMag,
                    Random.Range(-1f, 1f) * currentMag
                );
            }

            transform.position = _basePosition + _bumpOffset + shakeOffset;

            if (lockRotationToPitch)
            {
                transform.rotation = Quaternion.Euler(pitchAngle, yawAngle, 0f);
            }
        }

        /// <summary>
        /// Triggers a damped camera shake impulse. Stronger shakes override weaker ones cleanly.
        /// </summary>
        public void Shake(float intensity = 0.22f, float duration = 0.14f)
        {
            if (intensity <= 0f || duration <= 0f)
                return;

            if (Time.timeScale <= 0.0001f)
                return;

            if (IsCameraLockedToMenuOrTransition())
                return;

            if (_shakeTimeRemaining <= 0f || intensity >= _shakeIntensity)
            {
                _shakeIntensity = intensity;
                _shakeDuration = duration;
                _shakeTimeRemaining = duration;
            }
            else
            {
                _shakeTimeRemaining = Mathf.Max(_shakeTimeRemaining, duration * 0.5f);
            }
        }

        /// <summary>
        /// Pushes the camera smoothly along the flattened horizontal attack/impact direction
        /// (safely clamped within maxDirectionalBumpDistance) and springs back cleanly via
        /// unscaled critically-damped recovery (works seamlessly during HitStop timeScale = 0.05f).
        /// </summary>
        public void AddDirectionalBump(Vector3 worldDirection, float magnitude = 0.16f, float duration = 0.14f)
        {
            if (magnitude <= 0.0001f || duration <= 0.0001f)
                return;

            if (IsCameraLockedToMenuOrTransition())
                return;

            GameState state = GameManager.Instance != null ? GameManager.Instance.State : GameState.Playing;
            if (state != GameState.Playing)
                return;

            worldDirection.y = 0f;
            float sqrMag = worldDirection.sqrMagnitude;
            if (sqrMag < 0.0001f)
                return;

            Vector3 flatDir = worldDirection / Mathf.Sqrt(sqrMag);
            float maxCap = Mathf.Clamp(maxDirectionalBumpDistance, 0.08f, 0.28f);
            float clampedMag = Mathf.Clamp(magnitude, 0f, maxCap);
            float clampedDur = Mathf.Clamp(duration, 0.05f, 0.45f);

            // Blend a small fraction of any active bump so rapid multi-hits stay punchy without exceeding maxCap
            Vector3 desiredPeak = flatDir * clampedMag;
            Vector3 combinedTarget = Vector3.ClampMagnitude(_bumpOffset * 0.35f + desiredPeak, maxCap);
            combinedTarget.y = 0f;

            float pushDuration = Mathf.Clamp(clampedDur * 0.22f, 0.018f, 0.040f);
            _bumpPushStart = _bumpOffset;
            _bumpPushTarget = combinedTarget;
            _bumpPushElapsed = 0f;
            _bumpPushDuration = pushDuration;
            _bumpReturnDuration = Mathf.Max(0.04f, clampedDur - pushDuration);
            _bumpVelocity = Vector3.zero;
            _isBumpPushing = true;
        }

        /// <summary>
        /// Combined melee impact helper: applies a crisp horizontal directional bump paired with
        /// a short damped camera shake (zero-GC, safe during HitStop).
        /// </summary>
        public void AddImpactFeedback(
            Vector3 worldDirection,
            float bumpMagnitude = 0.16f,
            float shakeIntensity = 0.14f,
            float shakeDuration = 0.12f,
            float bumpDuration = 0.14f)
        {
            AddDirectionalBump(worldDirection, bumpMagnitude, bumpDuration);
            if (shakeIntensity > 0f && shakeDuration > 0f)
            {
                Shake(shakeIntensity, shakeDuration);
            }
        }

        /// <summary>
        /// Updates the follow target at runtime.
        /// </summary>
        public void SetTarget(Transform newTarget, bool snapImmediately = false)
        {
            target = newTarget;
            if (snapImmediately)
                SnapToInitialPose();
        }

        private void TrySubscribeGameManager()
        {
            if (_subscribedToGameManager || GameManager.Instance == null)
                return;

            GameManager.Instance.OnGameStateChanged += HandleGameStateChanged;
            _subscribedToGameManager = true;
        }

        private void HandleGameStateChanged(GameState newState)
        {
            if (!enableMenuDiorama || target == null)
                return;

            if (newState == GameState.Playing && _initialized && _wasInMenuFrame)
            {
                _wasInMenuFrame = false;
                ResetImpulses();
                Vector3 gameplayPos = target.position + offset;
                if (Vector3.Distance(transform.position, gameplayPos) > 1.5f)
                {
                    _swoopStartPos = transform.position;
                    _swoopStartRot = transform.rotation;
                    _swoopElapsed = 0f;
                    _isSwoopingFromMenu = true;
                    _velocity = Vector3.zero;
                    _currentLookAhead = Vector3.zero;
                    _lastTargetPosition = target.position;
                }
            }
            else if (newState == GameState.Playing && !_wasInMenuFrame)
            {
                // Returning from LoreReading / InventoryOpen / Paused: keep smooth camera pose without snapping!
                _isSwoopingFromMenu = false;
                if (!_initialized)
                {
                    SnapToInitialPose();
                }
            }
            else if (newState == GameState.MainMenu)
            {
                _isSwoopingFromMenu = false;
                ResetImpulses();
            }
        }

        private bool IsCameraLockedToMenuOrTransition()
        {
            if (_isSwoopingFromMenu)
                return true;

            if (enableMenuDiorama && GameManager.Instance != null && GameManager.Instance.State == GameState.MainMenu)
                return true;

            return false;
        }

        private void ResetImpulses()
        {
            _bumpOffset = Vector3.zero;
            _bumpVelocity = Vector3.zero;
            _bumpPushStart = Vector3.zero;
            _bumpPushTarget = Vector3.zero;
            _bumpPushElapsed = 0f;
            _bumpPushDuration = 0f;
            _isBumpPushing = false;

            _shakeTimeRemaining = 0f;
            _shakeDuration = 0f;
            _shakeIntensity = 0f;
        }

        private void UpdateDirectionalBump(float dt)
        {
            if (dt <= 0.00001f)
                return;

            float maxCap = Mathf.Clamp(maxDirectionalBumpDistance, 0.08f, 0.28f);

            if (_isBumpPushing)
            {
                _bumpPushElapsed += dt;
                float t = Mathf.Clamp01(_bumpPushElapsed / Mathf.Max(0.001f, _bumpPushDuration));
                float oneMinusT = 1f - t;
                float easeOut = 1f - (oneMinusT * oneMinusT);
                _bumpOffset = Vector3.Lerp(_bumpPushStart, _bumpPushTarget, easeOut);
                _bumpOffset.y = 0f;

                if (t >= 1f)
                {
                    _isBumpPushing = false;
                    _bumpVelocity = Vector3.zero;
                }
                return;
            }

            if (_bumpOffset.sqrMagnitude <= 0f && _bumpVelocity.sqrMagnitude <= 0f)
                return;

            // Unconditionally stable closed-form critically-damped spring back to origin (zero overshoot, zero drift).
            float omega = 5.2f / Mathf.Max(0.04f, _bumpReturnDuration);
            float decay = Mathf.Exp(-omega * dt);
            Vector3 c2 = _bumpVelocity + _bumpOffset * omega;

            _bumpOffset = (_bumpOffset + c2 * dt) * decay;
            _bumpVelocity = (_bumpVelocity - c2 * (omega * dt)) * decay;
            _bumpOffset.y = 0f;
            _bumpVelocity.y = 0f;

            if (_bumpOffset.sqrMagnitude > maxCap * maxCap)
            {
                _bumpOffset = Vector3.ClampMagnitude(_bumpOffset, maxCap);
            }

            if (_bumpOffset.sqrMagnitude < 0.000001f && _bumpVelocity.sqrMagnitude < 0.00001f)
            {
                _bumpOffset = Vector3.zero;
                _bumpVelocity = Vector3.zero;
            }
        }

        private void ComputeMenuDioramaPose(out Vector3 camPos, out Quaternion camRot)
        {
            float phase = Time.unscaledTime * menuSwayFrequency * Mathf.PI * 2f;
            Vector3 sway = new Vector3(
                Mathf.Sin(phase) * menuSwayAmplitude,
                Mathf.Sin(phase * 0.7f) * (menuSwayAmplitude * 0.4f),
                Mathf.Cos(phase * 0.5f) * (menuSwayAmplitude * 0.25f)
            );

            camPos = target.position + menuCameraOffset + sway;
            Vector3 lookPoint = target.position + menuLookTargetOffset;
            Vector3 lookDir = lookPoint - camPos;
            camRot = lookDir.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                : Quaternion.Euler(23f, 0f, 0f);
        }

        private void UpdateLookAhead(float dt)
        {
            Vector3 targetDelta = target.position - _lastTargetPosition;
            targetDelta.y = 0f;
            _lastTargetPosition = target.position;

            if (lookAheadDistance <= 0.001f)
            {
                _currentLookAhead = Vector3.zero;
                return;
            }

            float horizSpeed = targetDelta.magnitude / dt;
            if (horizSpeed > 0.35f)
            {
                float factor = Mathf.Clamp01(horizSpeed / 4.8f);
                Vector3 desiredLookAhead = (targetDelta / Mathf.Max(0.0001f, targetDelta.magnitude)) * (lookAheadDistance * factor);
                float t = 1f - Mathf.Exp(-lookAheadSmooth * dt);
                _currentLookAhead = Vector3.Lerp(_currentLookAhead, desiredLookAhead, t);
            }
            else
            {
                float t = 1f - Mathf.Exp(-lookAheadReturnSmooth * dt);
                _currentLookAhead = Vector3.Lerp(_currentLookAhead, Vector3.zero, t);
            }
        }

        /// <summary>
        /// Immediately snaps the camera to the gameplay 3/4 isometric pose (cancelling any menu swoop).
        /// Used after SaveManager teleports the player to a restored checkpoint/position.
        /// </summary>
        public void SnapToGameplayPose()
        {
            TryResolveTarget();
            if (target == null)
                return;

            _isSwoopingFromMenu = false;
            _wasInMenuFrame = false;
            _lastTargetPosition = target.position;
            _currentLookAhead = Vector3.zero;
            _velocity = Vector3.zero;
            ResetImpulses();
            _initialized = true;

            _basePosition = target.position + offset;
            transform.position = _basePosition;
            if (lockRotationToPitch)
            {
                transform.rotation = Quaternion.Euler(pitchAngle, yawAngle, 0f);
            }
        }

        private void SnapToInitialPose()
        {
            if (target == null)
                return;

            _lastTargetPosition = target.position;
            _currentLookAhead = Vector3.zero;
            _velocity = Vector3.zero;
            ResetImpulses();
            _initialized = true;

            GameState state = GameManager.Instance != null ? GameManager.Instance.State : GameState.Playing;
            if (enableMenuDiorama && state == GameState.MainMenu)
            {
                ComputeMenuDioramaPose(out Vector3 menuPos, out Quaternion menuRot);
                _basePosition = menuPos;
                transform.position = menuPos;
                transform.rotation = menuRot;
                return;
            }

            _basePosition = target.position + offset;
            transform.position = _basePosition;

            if (lockRotationToPitch)
            {
                transform.rotation = Quaternion.Euler(pitchAngle, yawAngle, 0f);
            }
        }

        private void TryResolveTarget()
        {
            if (target != null)
                return;

            if (GameManager.Instance != null && GameManager.Instance.PlayerTransform != null)
            {
                target = GameManager.Instance.PlayerTransform;
                return;
            }

            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
                target = playerObj.transform;
        }
    }
}
