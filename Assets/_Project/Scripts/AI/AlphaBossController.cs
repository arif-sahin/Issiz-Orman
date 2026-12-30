using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace IssizOrman.AI
{
    /// <summary>
    /// Modular 3-Phase Smart Boss Brain for Boz Alaca (Alpha Wolf Boss), kept separate from JackalAI
    /// to avoid monolith bloat (issiz-orman-quality-gates §3).
    /// Orchestrates:
    /// - Phase 1 (100%-65% HP): Poise resistance against light spam + anti-spam Lateral Counter-Hop + Ground Slam Ring VFX.
    /// - Phase 2 (65%-30% HP): 1.15x SpeedScale, Double Charge Chain, and 3-way Lunar Crescent Fang Wave kite-punisher.
    /// - Phase 3 (<=30% HP): Desperation Fury Roar burst, 1.26x SpeedScale, 5-way Crescent Fang Wave, and Charge->Slam chain.
    /// Strictly obeys Guardrail #3 (RGB <= 0.65, Alpha <= 0.45, Clamp01(Sin)), #12 (no ?. on Unity objects), #19 (GpuResidentOptOut).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(JackalAI), typeof(HealthComponent))]
    public class AlphaBossController : MonoBehaviour
    {
        private const float MaxSafeRgb = 0.65f;
        private const float MaxSafeAlpha = 0.45f;
        private const int MaxCrescentProjectiles = 5;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [Header("Boss Phase Thresholds")]
        [SerializeField] private float phase2HpThreshold = 0.65f;
        [SerializeField] private float phase3HpThreshold = 0.30f;

        [Header("Ability 1: Lunar Crescent Fang Wave (Ranged Kite Punisher)")]
        [SerializeField] private float fangWaveMinRange = 4.6f;
        [SerializeField] private float fangWaveMaxRange = 14.5f;
        [SerializeField] private float fangWaveCooldownPhase2 = 6.2f;
        [SerializeField] private float fangWaveCooldownPhase3 = 4.4f;
        [SerializeField] private float fangWaveSpeed = 12.2f;
        [SerializeField] private float fangWaveLifetime = 1.25f;
        [SerializeField] private float fangWaveHitRadius = 1.05f;
        [SerializeField] private int fangWaveDamage = 24;

        [Header("Ability 2: Anti-Spam Poise & Counter-Hop")]
        [SerializeField] private float counterHopCooldown = 4.2f;
        [SerializeField] private int spamHitsToTriggerCounter = 3;

        [Header("Ability 3: Phase 2/3 Combo Chaining")]
        [SerializeField] private float doubleChargeCooldown = 9.5f;
        [SerializeField] private float slamRingMaxRadius = 5.6f;
        [SerializeField] private float slamRingDuration = 0.44f;

        private struct CrescentProjectile
        {
            public Transform Transform;
            public MeshRenderer Renderer;
            public Vector3 Direction;
            public float Remaining;
            public float Duration;
            public bool Active;
            public bool HitPlayer;
        }

        private JackalAI _jackal;
        private HealthComponent _health;

        private int _bossPhase = 1;
        private bool _phase3Triggered;
        private float _fangWaveCooldownTimer = 3.0f;
        private float _counterHopCooldownTimer;
        private float _doubleChargeCooldownTimer;
        private float _phase3RoarArmorTimer;

        private int _recentHitsTaken;
        private float _recentHitDecayTimer;
        private bool _chainedSecondChargeThisBurst;
        private JackalState _lastObservedState = JackalState.Patrol;

        private Material _sharedBossVfxMat;
        private Mesh _projectileMesh;
        private Mesh _shockwaveRingMesh;
        private MaterialPropertyBlock _ringMpb;
        private MaterialPropertyBlock _projMpb;

        private Transform _slamRingTransform;
        private MeshRenderer _slamRingRenderer;
        private float _slamRingTimer;

        private readonly CrescentProjectile[] _projectiles = new CrescentProjectile[MaxCrescentProjectiles];

        public int BossPhase => _bossPhase;
        public bool HasActiveProjectiles
        {
            get
            {
                for (int i = 0; i < _projectiles.Length; i++)
                {
                    if (_projectiles[i].Active) return true;
                }
                return false;
            }
        }

        private void Awake()
        {
            _jackal = GetComponent<JackalAI>();
            _health = GetComponent<HealthComponent>();
            _ringMpb = new MaterialPropertyBlock();
            _projMpb = new MaterialPropertyBlock();
            EnsureBossVfxPool();
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.OnDamaged += HandleBossDamaged;
                _health.OnDied += HandleBossDied;
            }
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.OnDamaged -= HandleBossDamaged;
                _health.OnDied -= HandleBossDied;
            }
            ClearAllBossVfx();
        }

        private void OnDestroy()
        {
            if (_sharedBossVfxMat != null) { Destroy(_sharedBossVfxMat); _sharedBossVfxMat = null; }
            if (_projectileMesh != null) { Destroy(_projectileMesh); _projectileMesh = null; }
            if (_shockwaveRingMesh != null) { Destroy(_shockwaveRingMesh); _shockwaveRingMesh = null; }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            UpdateBossProjectiles(dt);
            UpdateSlamRingVisual(dt);

            if (_jackal == null || _jackal.IsDead || !_jackal.IsAlpha)
                return;

            if (_fangWaveCooldownTimer > 0f) _fangWaveCooldownTimer -= dt;
            if (_counterHopCooldownTimer > 0f) _counterHopCooldownTimer -= dt;
            if (_doubleChargeCooldownTimer > 0f) _doubleChargeCooldownTimer -= dt;
            if (_recentHitDecayTimer > 0f)
            {
                _recentHitDecayTimer -= dt;
                if (_recentHitDecayTimer <= 0f)
                    _recentHitsTaken = 0;
            }

            if (_phase3RoarArmorTimer > 0f)
            {
                _phase3RoarArmorTimer -= dt;
                if (_phase3RoarArmorTimer <= 0f)
                {
                    _jackal.HasExternalHyperArmor = false;
                }
            }

            JackalState curState = _jackal.CurrentState;
            HandleStateTransitions(curState);
            _lastObservedState = curState;

            if (!_jackal.IsInCombat)
                return;

            Transform target = _jackal.CurrentTarget;
            if (target == null)
                return;

            EvaluateSmartBossAbilities(curState, target);
        }

        private void HandleStateTransitions(JackalState curState)
        {
            // Trigger visible expanding crimson-ember shockwave ring whenever Alpha executes Ground Slam!
            if (curState == JackalState.AlphaGroundSlam && _lastObservedState != JackalState.AlphaGroundSlam)
            {
                // Ring will launch on slam release (~0.52s) via delayed call, or immediately on exit from Slam -> RecoilHop
            }
            if (_lastObservedState == JackalState.AlphaGroundSlam && curState == JackalState.RecoilHop)
            {
                TriggerShockwaveRing(transform.position, isCrimsonFury: _bossPhase >= 3);
            }

            // Phase 2/3 Combo Chain: after ChargeRush finishes into SkidRecovery, chain a 2nd Charge OR Ground Slam!
            if (_lastObservedState == JackalState.AlphaChargeRush && curState == JackalState.SkidRecovery && _bossPhase >= 2)
            {
                Transform target = _jackal.CurrentTarget;
                if (target != null)
                {
                    float dist = HorizDist(transform.position, target.position);
                    if (_bossPhase >= 3 && dist <= 5.0f)
                    {
                        _jackal.ForceEnterGroundSlam();
                    }
                    else if (!_chainedSecondChargeThisBurst && _doubleChargeCooldownTimer <= 0f && dist >= 3.6f && dist <= 13.5f)
                    {
                        _chainedSecondChargeThisBurst = true;
                        _doubleChargeCooldownTimer = doubleChargeCooldown;
                        _jackal.ForceEnterChargeRush();
                    }
                    else
                    {
                        _chainedSecondChargeThisBurst = false;
                    }
                }
            }
            else if (curState == JackalState.StalkOrbit || curState == JackalState.FlankApproach)
            {
                _chainedSecondChargeThisBurst = false;
            }
        }

        private void EvaluateSmartBossAbilities(JackalState curState, Transform target)
        {
            bool canCastFromNeutral = curState == JackalState.StalkOrbit || curState == JackalState.FlankApproach;
            if (!canCastFromNeutral)
                return;

            float dist = HorizDist(transform.position, target.position);

            // Ranged Kite / Heal Punisher (Phase 2: 3 crescents, Phase 3: 5 crescents!)
            if (_bossPhase >= 2 && _fangWaveCooldownTimer <= 0f && dist >= fangWaveMinRange && dist <= fangWaveMaxRange)
            {
                FireLunarCrescentFangWave(target.position);
            }
        }

        private void HandleBossDamaged(int amount, Vector3 hitDir, GameObject source)
        {
            if (_jackal == null || _jackal.IsDead || _health == null)
                return;

            float hpNorm = _health.NormalizedHealth;

            // Phase 2 Escalation (<= 65% HP)
            if (_bossPhase < 2 && hpNorm <= phase2HpThreshold)
            {
                _bossPhase = 2;
                _fangWaveCooldownTimer = 1.6f;
                _jackal.SetAnimatorSpeedScale(1.15f);
            }

            // Phase 3 Desperation Frenzy (<= 30% HP)
            if (!_phase3Triggered && hpNorm <= phase3HpThreshold)
            {
                _phase3Triggered = true;
                _bossPhase = 3;
                _fangWaveCooldownTimer = 1.2f;
                _phase3RoarArmorTimer = 0.70f;
                _jackal.HasExternalHyperArmor = true;
                _jackal.SetAnimatorSpeedScale(1.26f);

                TriggerShockwaveRing(transform.position, isCrimsonFury: true);
                ApplyRoarPushback();
                _jackal.TriggerBossSummonReinforcements(2);

                AudioManager am = AudioManager.Instance;
                if (am != null)
                    am.PlayAlphaHowlCommand(transform.position, true);

                CameraFollow3D cam = CameraFollow3D.Instance;
                if (cam != null)
                    cam.Shake(0.32f, 0.34f);

                GameManager gm = GameManager.Instance;
                if (gm != null)
                {
                    gm.ShowToast(LocalizationService.Pick(
                        "Boz Alaca son öfkesini saldı — Gölge dalgalarından sakın!",
                        "Boz Alaca unleashes final fury — Evade the shadow waves!"));
                }
                return;
            }

            // Anti-Spam Counter-Hop: if Alp lands 3+ rapid melee strikes in 1.6s, Boz Alaca snaps out laterally and counters!
            _recentHitsTaken++;
            _recentHitDecayTimer = 1.65f;
            if (_recentHitsTaken >= spamHitsToTriggerCounter && _counterHopCooldownTimer <= 0f)
            {
                JackalState st = _jackal.CurrentState;
                if (st == JackalState.StalkOrbit || st == JackalState.FlankApproach || st == JackalState.SkidRecovery || st == JackalState.Stagger)
                {
                    _recentHitsTaken = 0;
                    _counterHopCooldownTimer = counterHopCooldown;
                    _jackal.ForceEnterLateralCounterHop();
                }
            }
        }

        private void HandleBossDied()
        {
            ClearAllBossVfx();
            if (_jackal != null)
            {
                _jackal.HasExternalHyperArmor = false;
                _jackal.SetAnimatorSpeedScale(1f);
            }
        }

        public void FireLunarCrescentFangWave(Vector3 targetWorldPos)
        {
            EnsureBossVfxPool();
            Vector3 toTarget = targetWorldPos - transform.position;
            toTarget.y = 0f;
            Vector3 baseDir = toTarget.sqrMagnitude > 0.01f ? toTarget.normalized : transform.forward;

            int waveCount = _bossPhase >= 3 ? 5 : 3;
            float spreadStepDeg = _bossPhase >= 3 ? 16f : 20f;
            float halfSpan = (waveCount - 1) * 0.5f;

            _fangWaveCooldownTimer = _bossPhase >= 3 ? fangWaveCooldownPhase3 : fangWaveCooldownPhase2;

            AudioManager am = AudioManager.Instance;
            if (am != null)
                am.PlayBossShockwave(transform.position);

            CameraFollow3D cam = CameraFollow3D.Instance;
            if (cam != null)
                cam.Shake(0.18f, 0.14f);

            int launched = 0;
            for (int i = 0; i < _projectiles.Length && launched < waveCount; i++)
            {
                float angleDeg = (launched - halfSpan) * spreadStepDeg;
                Vector3 dir = Quaternion.Euler(0f, angleDeg, 0f) * baseDir;
                dir.y = 0f;
                dir.Normalize();

                CrescentProjectile p = _projectiles[i];
                if (p.Transform == null)
                    continue;

                p.Direction = dir;
                p.Duration = fangWaveLifetime;
                p.Remaining = fangWaveLifetime;
                p.Active = true;
                p.HitPlayer = false;

                p.Transform.position = transform.position + dir * 1.15f + Vector3.up * 0.62f;
                p.Transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                p.Transform.localScale = new Vector3(1.1f, 1f, 1.0f);
                p.Transform.gameObject.SetActive(true);
                _projectiles[i] = p;
                launched++;
            }
        }

        public void TriggerShockwaveRing(Vector3 worldCenter, bool isCrimsonFury)
        {
            EnsureBossVfxPool();
            if (_slamRingTransform == null)
                return;

            _slamRingTimer = slamRingDuration;
            _slamRingTransform.position = new Vector3(worldCenter.x, worldCenter.y + 0.16f, worldCenter.z);
            _slamRingTransform.localScale = new Vector3(0.75f, 1f, 0.75f);
            _slamRingTransform.gameObject.SetActive(true);

            Color ringCol = isCrimsonFury
                ? new Color(0.65f, 0.20f, 0.16f, MaxSafeAlpha)
                : new Color(0.64f, 0.36f, 0.16f, MaxSafeAlpha);

            if (_slamRingRenderer != null)
            {
                _slamRingRenderer.GetPropertyBlock(_ringMpb);
                _ringMpb.SetColor(BaseColorId, ringCol);
                _ringMpb.SetColor(ColorId, ringCol);
                _slamRingRenderer.SetPropertyBlock(_ringMpb);
            }
        }

        private void ApplyRoarPushback()
        {
            Transform target = _jackal != null ? _jackal.CurrentTarget : null;
            if (target == null)
                return;

            float dist = HorizDist(transform.position, target.position);
            if (dist <= slamRingMaxRadius)
            {
                IDamageable dmg = target.GetComponentInParent<IDamageable>();
                if (dmg != null)
                {
                    Vector3 pushDir = (target.position - transform.position);
                    pushDir.y = 0f;
                    dmg.TakeDamage(16, (pushDir.sqrMagnitude > 0.01f ? pushDir.normalized : transform.forward) * 1.4f, gameObject);
                }
            }
        }

        private void UpdateBossProjectiles(float dt)
        {
            Transform target = _jackal != null ? _jackal.CurrentTarget : null;
            float hitRadSq = fangWaveHitRadius * fangWaveHitRadius;

            for (int i = 0; i < _projectiles.Length; i++)
            {
                if (!_projectiles[i].Active)
                    continue;

                CrescentProjectile p = _projectiles[i];
                p.Remaining -= dt;
                if (p.Remaining <= 0f || p.Transform == null)
                {
                    p.Active = false;
                    if (p.Transform != null)
                        p.Transform.gameObject.SetActive(false);
                    _projectiles[i] = p;
                    continue;
                }

                float progress = 1f - Mathf.Clamp01(p.Remaining / Mathf.Max(0.1f, p.Duration));
                p.Transform.position += p.Direction * (fangWaveSpeed * dt);
                float widen = Mathf.Lerp(0.95f, 1.55f, progress);
                p.Transform.localScale = new Vector3(widen, 1f, 1.05f);

                if (p.Renderer != null)
                {
                    // Guardrail #3: Clamp Sin to [0,1] before fractional Pow; RGB<=0.65, Alpha<=0.45
                    float pulse = Mathf.Clamp01(Mathf.Sin(progress * Mathf.PI));
                    float alpha = Mathf.Clamp(MaxSafeAlpha * Mathf.Pow(pulse, 0.28f), 0f, MaxSafeAlpha);
                    Color tint = _bossPhase >= 3
                        ? new Color(0.65f, 0.22f, 0.16f, alpha)
                        : new Color(0.64f, 0.38f, 0.18f, alpha);
                    p.Renderer.GetPropertyBlock(_projMpb);
                    _projMpb.SetColor(BaseColorId, tint);
                    _projMpb.SetColor(ColorId, tint);
                    p.Renderer.SetPropertyBlock(_projMpb);
                }

                if (!p.HitPlayer && target != null)
                {
                    Vector3 d = target.position - p.Transform.position;
                    d.y = 0f;
                    if (d.sqrMagnitude <= hitRadSq)
                    {
                        IDamageable dmg = target.GetComponentInParent<IDamageable>();
                        if (dmg != null && dmg.TakeDamage(fangWaveDamage, p.Direction * 1.35f, gameObject))
                        {
                            p.HitPlayer = true;
                            p.Active = false;
                            p.Transform.gameObject.SetActive(false);
                        }
                    }
                }

                _projectiles[i] = p;
            }
        }

        private void UpdateSlamRingVisual(float dt)
        {
            if (_slamRingTimer <= 0f || _slamRingTransform == null)
                return;

            _slamRingTimer -= dt;
            if (_slamRingTimer <= 0f)
            {
                _slamRingTimer = 0f;
                _slamRingTransform.gameObject.SetActive(false);
                return;
            }

            float progress = 1f - Mathf.Clamp01(_slamRingTimer / Mathf.Max(0.1f, slamRingDuration));
            float eased = 1f - (1f - progress) * (1f - progress);
            float radius = Mathf.Lerp(0.85f, slamRingMaxRadius, eased);
            _slamRingTransform.localScale = new Vector3(radius, 1f, radius);

            if (_slamRingRenderer != null)
            {
                float alpha = Mathf.Clamp(MaxSafeAlpha * (1f - progress) * (1f - progress), 0f, MaxSafeAlpha);
                Color c = _bossPhase >= 3
                    ? new Color(0.65f, 0.20f, 0.15f, alpha)
                    : new Color(0.64f, 0.36f, 0.16f, alpha);
                _slamRingRenderer.GetPropertyBlock(_ringMpb);
                _ringMpb.SetColor(BaseColorId, c);
                _ringMpb.SetColor(ColorId, c);
                _slamRingRenderer.SetPropertyBlock(_ringMpb);
            }
        }

        private void ClearAllBossVfx()
        {
            _slamRingTimer = 0f;
            if (_slamRingTransform != null)
                _slamRingTransform.gameObject.SetActive(false);

            for (int i = 0; i < _projectiles.Length; i++)
            {
                _projectiles[i].Active = false;
                if (_projectiles[i].Transform != null)
                    _projectiles[i].Transform.gameObject.SetActive(false);
            }
        }

        private void EnsureBossVfxPool()
        {
            if (_sharedBossVfxMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                _sharedBossVfxMat = new Material(sh) { name = "AlphaBoss_StylizedVfx_Mat" };
                _sharedBossVfxMat.color = Color.white;
                Texture2D crescentTex = Resources.Load<Texture2D>("VFX/Tex_SlashCrescent_URP");
                if (crescentTex != null)
                {
                    _sharedBossVfxMat.mainTexture = crescentTex;
                    if (_sharedBossVfxMat.HasProperty("_BaseMap"))
                        _sharedBossVfxMat.SetTexture("_BaseMap", crescentTex);
                }
            }

            if (_projectileMesh == null)
                _projectileMesh = BuildCrescentBladeMesh(0.55f, 1.35f, 110f, 16);

            if (_shockwaveRingMesh == null)
                _shockwaveRingMesh = BuildRingMesh(0.76f, 1.0f, 32);

            if (_slamRingTransform == null)
            {
                GameObject ringGo = new GameObject("BossShockwaveRing_Stylized");
                ringGo.transform.SetParent(null);
                MeshFilter mf = ringGo.AddComponent<MeshFilter>();
                mf.sharedMesh = _shockwaveRingMesh;
                MeshRenderer mr = ringGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _sharedBossVfxMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                GpuResidentOptOut.Exclude(mr);
                ringGo.SetActive(false);
                _slamRingTransform = ringGo.transform;
                _slamRingRenderer = mr;
            }

            for (int i = 0; i < _projectiles.Length; i++)
            {
                if (_projectiles[i].Transform != null)
                    continue;

                GameObject projGo = new GameObject($"BossCrescentWave_{i + 1}");
                MeshFilter mf = projGo.AddComponent<MeshFilter>();
                mf.sharedMesh = _projectileMesh;
                MeshRenderer mr = projGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _sharedBossVfxMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                GpuResidentOptOut.Exclude(mr);
                projGo.SetActive(false);

                _projectiles[i] = new CrescentProjectile
                {
                    Transform = projGo.transform,
                    Renderer = mr,
                    Active = false
                };
            }
        }

        private static Mesh BuildCrescentBladeMesh(float innerR, float outerR, float angleDeg, int segs)
        {
            Mesh m = new Mesh { name = "BossLunarCrescent_Mesh" };
            Vector3[] verts = new Vector3[(segs + 1) * 2];
            Vector2[] uvs = new Vector2[(segs + 1) * 2];
            Color[] cols = new Color[(segs + 1) * 2];
            int[] tris = new int[segs * 6];

            float startRad = -angleDeg * 0.5f * Mathf.Deg2Rad;
            float endRad = angleDeg * 0.5f * Mathf.Deg2Rad;

            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float a = Mathf.Lerp(startRad, endRad, t);
                float s = Mathf.Sin(a);
                float c = Mathf.Cos(a);
                float taper = Mathf.Clamp01(Mathf.Sin(t * Mathf.PI));
                float rIn = Mathf.Lerp(outerR - 0.05f, innerR, taper);

                int vi = i * 2;
                verts[vi] = new Vector3(s * rIn, 0f, c * rIn);
                verts[vi + 1] = new Vector3(s * outerR, 0f, c * outerR);
                uvs[vi] = new Vector2(t, 0f);
                uvs[vi + 1] = new Vector2(t, 1f);
                float edgeA = Mathf.Pow(taper, 0.45f);
                cols[vi] = new Color(1f, 0.85f, 0.75f, 0.12f * edgeA);
                cols[vi + 1] = new Color(1f, 1f, 1f, edgeA);

                if (i < segs)
                {
                    int ti = i * 6;
                    tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 2;
                    tris[ti + 3] = vi + 2; tris[ti + 4] = vi + 1; tris[ti + 5] = vi + 3;
                }
            }

            m.vertices = verts; m.uv = uvs; m.colors = cols; m.triangles = tris;
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildRingMesh(float innerR, float outerR, int segs)
        {
            Mesh m = new Mesh { name = "BossGroundSlamRing_Mesh" };
            Vector3[] verts = new Vector3[(segs + 1) * 2];
            Vector2[] uvs = new Vector2[(segs + 1) * 2];
            Color[] cols = new Color[(segs + 1) * 2];
            int[] tris = new int[segs * 6];

            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float a = t * Mathf.PI * 2f;
                float s = Mathf.Sin(a);
                float c = Mathf.Cos(a);

                int vi = i * 2;
                verts[vi] = new Vector3(s * innerR, 0f, c * innerR);
                verts[vi + 1] = new Vector3(s * outerR, 0f, c * outerR);
                uvs[vi] = new Vector2(0.5f, 0.25f);
                uvs[vi + 1] = new Vector2(0.5f, 0.90f);
                cols[vi] = new Color(1f, 0.85f, 0.70f, 0.05f);
                cols[vi + 1] = new Color(1f, 1f, 1f, 1f);

                if (i < segs)
                {
                    int ti = i * 6;
                    tris[ti] = vi; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 2;
                    tris[ti + 3] = vi + 2; tris[ti + 4] = vi + 1; tris[ti + 5] = vi + 3;
                }
            }

            m.vertices = verts; m.uv = uvs; m.colors = cols; m.triangles = tris;
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        private static float HorizDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
