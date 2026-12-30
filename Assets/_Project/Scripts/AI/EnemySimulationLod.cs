using IssizOrman.Core;
using IssizOrman.Player;
using UnityEngine;
using UnityEngine.AI;

namespace IssizOrman.AI
{
    /// <summary>
    /// Zero-GC distance-tiered AI & Animator LOD manager (STUDIO_RPG_DEVELOPMENT_KNOWHOW §7.2).
    /// Keeps JackalAI lean by handling off-screen skinning culling at medium distance and
    /// hysteresis-guarded sleep/wake for distant enemies across 1-1.5h open-forest biomes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemySimulationLod : MonoBehaviour
    {
        [Header("Distance Thresholds (Hysteresis Protected)")]
        [SerializeField] private float alwaysAnimateRadius = 30f;
        [SerializeField] private float sleepEnterRadius = 105f;
        [SerializeField] private float sleepExitWakeRadius = 92f;

        [Header("Behavior")]
        [SerializeField] private bool allowFarDistanceSleep = true;
        [SerializeField] private bool neverSleepBossOrDamaged = true;
        [SerializeField] private bool isBossEnemy;
        [SerializeField] private int checkIntervalFrames = 8;

        private Animator _animator;
        private JackalAI _jackalAi;
        private NavMeshAgent _navAgent;
        private HealthComponent _health;
        private Transform _playerTransform;

        private int _frameOffset;
        private float _recentDamageGraceTimer;
        private float _nextPlayerResolveTime;
        private bool _isFarSleeping;
        private bool _navAgentWasEnabledBeforeSleep;
        private bool _everDamaged;

        public bool IsFarSleeping => _isFarSleeping;

        private void Awake()
        {
            _animator = GetComponentInChildren<Animator>(true);
            _jackalAi = GetComponent<JackalAI>();
            _navAgent = GetComponent<NavMeshAgent>();
            _health = GetComponent<HealthComponent>();
            _frameOffset = Mathf.Abs(GetInstanceID()) % Mathf.Max(1, checkIntervalFrames);
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.OnDamaged += HandleDamaged;
            }

            WakeImmediately();
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.OnDamaged -= HandleDamaged;
            }

            if (_isFarSleeping)
            {
                WakeImmediately();
            }
        }

        private void HandleDamaged(int amount, Vector3 hitPoint, GameObject attacker)
        {
            _everDamaged = true;
            _recentDamageGraceTimer = 15f;
            WakeImmediately();
        }

        private void Update()
        {
            if (_recentDamageGraceTimer > 0f)
            {
                _recentDamageGraceTimer -= Time.deltaTime;
            }

            int interval = Mathf.Max(1, checkIntervalFrames);
            if ((Time.frameCount + _frameOffset) % interval != 0)
            {
                return;
            }

            if (_health != null && _health.IsDead)
            {
                if (_isFarSleeping)
                {
                    WakeImmediately();
                }
                return;
            }

            Transform player = ResolvePlayerTransform();
            if (player == null)
            {
                return;
            }

            Vector3 delta = player.position - transform.position;
            delta.y = 0f;
            float distSqr = delta.sqrMagnitude;

            // 1. Far-biome sleep/wake hysteresis (for large 1-1.5h maps)
            bool canSleep = allowFarDistanceSleep &&
                            _recentDamageGraceTimer <= 0f &&
                            (!neverSleepBossOrDamaged || (!_everDamaged && !IsLikelyBoss()));

            if (_isFarSleeping)
            {
                float wakeSqr = sleepExitWakeRadius * sleepExitWakeRadius;
                if (!canSleep || distSqr <= wakeSqr)
                {
                    WakeImmediately();
                }
                else
                {
                    return;
                }
            }
            else if (canSleep)
            {
                float sleepSqr = sleepEnterRadius * sleepEnterRadius;
                if (distSqr >= sleepSqr)
                {
                    EnterFarSleep();
                    return;
                }
            }

            // 2. Animator off-screen skinning LOD
            if (_animator != null)
            {
                float closeSqr = alwaysAnimateRadius * alwaysAnimateRadius;
                AnimatorCullingMode desiredMode = (distSqr <= closeSqr || _recentDamageGraceTimer > 0f)
                    ? AnimatorCullingMode.AlwaysAnimate
                    : AnimatorCullingMode.CullUpdateTransforms;

                if (_animator.cullingMode != desiredMode)
                {
                    _animator.cullingMode = desiredMode;
                }
            }
        }

        private void EnterFarSleep()
        {
            _isFarSleeping = true;
            if (_jackalAi != null && _jackalAi.enabled)
            {
                _jackalAi.enabled = false;
            }

            if (_navAgent != null && _navAgent.enabled)
            {
                _navAgentWasEnabledBeforeSleep = true;
                if (_navAgent.isOnNavMesh)
                {
                    _navAgent.ResetPath();
                }

                _navAgent.enabled = false;
            }
            else
            {
                _navAgentWasEnabledBeforeSleep = false;
            }

            if (_animator != null && _animator.enabled)
            {
                _animator.enabled = false;
            }
        }

        public void WakeImmediately()
        {
            _isFarSleeping = false;
            if (_navAgent != null && _navAgentWasEnabledBeforeSleep)
            {
                if (!_navAgent.enabled)
                {
                    _navAgent.enabled = true;
                }

                if (!_navAgent.isOnNavMesh &&
                    NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                {
                    _navAgent.Warp(hit.position);
                }

                _navAgentWasEnabledBeforeSleep = false;
            }

            if (_animator != null && !_animator.enabled)
            {
                _animator.enabled = true;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            if (_jackalAi != null && !_jackalAi.enabled)
            {
                _jackalAi.enabled = true;
            }
        }

        private bool IsLikelyBoss()
        {
            if (isBossEnemy)
            {
                return true;
            }

            if (_health != null && _health.MaxHealth >= 180)
            {
                return true;
            }
            return gameObject.name.IndexOf("Alpha", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private Transform ResolvePlayerTransform()
        {
            if (_playerTransform != null)
            {
                return _playerTransform;
            }

            if (Time.unscaledTime < _nextPlayerResolveTime)
            {
                return null;
            }

            _nextPlayerResolveTime = Time.unscaledTime + 1f;
            PlayerController pc = FindFirstObjectByType<PlayerController>();
            if (pc != null)
            {
                _playerTransform = pc.transform;
            }

            return _playerTransform;
        }
    }
}
