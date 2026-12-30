using UnityEngine;
using UnityEngine.Rendering;
using IssizOrman.Core;

namespace IssizOrman.Visuals
{
    /// <summary>
    /// Stylized Bloom-safe sword combat VFX controller (COMBAT_ANIMATION_RD_AND_HANDOFF.md §2.5 & §3.3).
    /// Replaces legacy inline VFX & duplicate TrailRenderer with a clean 2-layer architecture:
    /// 1) Catmull-Rom sub-sampled SwordBase <-> SwordTip ribbon active strictly during SwingStart..SwingEnd (Guardrail #11).
    /// 2) Blade-plane-tilted calligraphic crescent slash + Kut Darbesi shockwave with vertex-alpha sweep dissolve.
    /// 3) Unscaled-time directional impact sparks that burst vividly even during HitStop freeze frames.
    /// Strictly enforces Guardrail #3 (RGB <= 0.65, Alpha <= 0.45, Clamp01(Sin)), #12 (no ?. on Unity objects),
    /// and #19 (GpuResidentOptOut.Exclude on dynamic MPB renderers).
    /// </summary>
    [DisallowMultipleComponent]
    public class SwordSlashVfxController : MonoBehaviour
    {
        public const float MaxSafeRgbChannel = 0.65f;
        public const float MaxSafeSparkRgbChannel = 0.62f;
        public const float MaxSafeAlpha = 0.45f;

        private const int SlashArcSegments = 22;
        private const int MaxRawRibbonSlices = 18;
        private const int RibbonSubdivisionsPerSegment = 3;
        private const int MaxSmoothedRibbonSlices = 1 + (MaxRawRibbonSlices - 1) * RibbonSubdivisionsPerSegment;
        private const float SwordRibbonLifetime = 0.115f;
        private const float SwordRibbonMinStepDistance = 0.025f;
        private const float SwordRibbonMaxSingleFrameJump = 1.65f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private struct RibbonSlice
        {
            public Vector3 BaseWorld;
            public Vector3 TipWorld;
            public float Age;
        }

        private CharacterVisualRig _visualRig;
        private Texture2D _crescentTexture;
        private Texture2D _ribbonTexture;
        private Texture2D _softGlowTexture;
        private float _outerRadius = 1.38f;
        private float _innerRadius = 1.00f;
        private float _skillRange = 5.2f;

        private Material _crescentMaterial;
        private Material _ribbonMaterial;
        private Material _skillWaveMaterial;
        private Material _sparkMaterial;
        private Texture2D _fallbackSparkTexture;

        // Layer 1: Catmull-Rom smoothed sword ribbon
        private Transform _ribbonTransform;
        private Mesh _ribbonMesh;
        private MeshRenderer _ribbonRenderer;
        private readonly RibbonSlice[] _rawSlices = new RibbonSlice[MaxRawRibbonSlices];
        private int _rawSliceCount;
        private readonly Vector3[] _ribbonVerts = new Vector3[MaxSmoothedRibbonSlices * 2];
        private readonly Vector2[] _ribbonUvs = new Vector2[MaxSmoothedRibbonSlices * 2];
        private readonly Color[] _ribbonColors = new Color[MaxSmoothedRibbonSlices * 2];
        private readonly int[] _ribbonTris = new int[(MaxSmoothedRibbonSlices - 1) * 6];
        private bool _ribbonEmitting;
        private Color _ribbonTint = new Color(0.54f, 0.60f, 0.64f, 0.42f);
        private Vector3 _lastAimDirection = Vector3.forward;

        // Layer 2: Blade-plane tilted slash crescent
        private Transform _slashTransform;
        private MeshFilter _slashMeshFilter;
        private Renderer _slashRenderer;
        private Mesh[] _comboSlashMeshes;
        private Mesh _activeSlashMesh;
        private MaterialPropertyBlock _slashMpb;
        private readonly Color[] _slashDynamicColors = new Color[(SlashArcSegments + 1) * 2];
        private float _slashTimer;
        private float _slashDuration = 0.14f;
        private float _slashDelayTimer;
        private bool _slashPendingShow;
        private Vector3 _pendingSlashAim = Vector3.forward;
        private int _pendingSlashStep = 1;
        private float _slashSweepSign = 1f;
        private bool _slashIsFinisher;
        private Color _activeSlashTint = new Color(0.54f, 0.60f, 0.64f, 0.42f);

        // Kut Darbesi shockwave
        private Transform _skillWaveTransform;
        private Mesh _skillWaveMesh;
        private MeshRenderer _skillWaveRenderer;
        private MaterialPropertyBlock _skillWaveMpb;
        private float _skillWaveTimer;
        private float _skillWaveDuration = 0.34f;
        private Vector3 _skillWaveStartPos;
        private Vector3 _skillWaveDir = Vector3.forward;
        private Color _skillWaveTint = new Color(0.30f, 0.64f, 0.60f, 0.45f);

        // Layer 3: Unscaled directional impact sparks
        private ParticleSystem _hitSparksPs;

        public static Color ClampSafeVfxColor(Color color, float maxAlpha = MaxSafeAlpha)
        {
            return new Color(
                Mathf.Clamp(color.r, 0f, MaxSafeRgbChannel),
                Mathf.Clamp(color.g, 0f, MaxSafeRgbChannel),
                Mathf.Clamp(color.b, 0f, MaxSafeRgbChannel),
                Mathf.Clamp(color.a, 0f, Mathf.Min(MaxSafeAlpha, maxAlpha))
            );
        }

        public void Initialize(
            CharacterVisualRig visualRig,
            Transform existingSlashArcTransform,
            Texture2D crescentTexture,
            Texture2D ribbonTexture,
            Texture2D softGlowTexture,
            float outerRadius,
            float innerRadius,
            float skillRange)
        {
            _visualRig = visualRig;
            _slashTransform = existingSlashArcTransform;
            _crescentTexture = crescentTexture;
            _ribbonTexture = ribbonTexture;
            _softGlowTexture = softGlowTexture;
            _outerRadius = Mathf.Clamp(outerRadius, 1.18f, 1.54f);
            _innerRadius = Mathf.Clamp(innerRadius, 0.78f, _outerRadius - 0.34f);
            _skillRange = Mathf.Max(2.5f, skillRange);

            if (_slashMpb == null)
                _slashMpb = new MaterialPropertyBlock();
            if (_skillWaveMpb == null)
                _skillWaveMpb = new MaterialPropertyBlock();

            EnsureSlashArcVisual();
            EnsureSwordRibbonVisual();
            EnsureSkillWaveVisual();
            EnsureHitSparksSystem();
            RemoveLegacySwordTipTrail();

            HideSlashArc();
            HideSkillWave();
        }

        public void RebindVisualRig(CharacterVisualRig visualRig)
        {
            _visualRig = visualRig;
            RemoveLegacySwordTipTrail();
        }

        public void RemoveLegacySwordTipTrail()
        {
            if (_visualRig == null)
                return;

            Transform tip = _visualRig.SwordTipTransform;
            if (tip == null)
                return;

            TrailRenderer legacyTrail = tip.GetComponent<TrailRenderer>();
            if (legacyTrail != null)
            {
                legacyTrail.emitting = false;
                legacyTrail.Clear();
                legacyTrail.enabled = false;
            }
        }

        public void BeginSwordRibbon(Color tint, Vector3 aimDirection)
        {
            EnsureSwordRibbonVisual();
            RemoveLegacySwordTipTrail();

            _lastAimDirection = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : transform.forward;
            _ribbonTint = ClampSafeVfxColor(tint, MaxSafeAlpha);

            // Guardrail #11: Always wipe stale slices and seed slice 0 at the live SwingStart blade pose.
            _rawSliceCount = 0;
            if (_ribbonMesh != null)
                _ribbonMesh.Clear();
            if (_ribbonRenderer != null)
                _ribbonRenderer.enabled = false;

            ResolveClampedSwordEndpoints(out Vector3 baseWorld, out Vector3 tipWorld);
            _rawSlices[0] = new RibbonSlice
            {
                BaseWorld = baseWorld,
                TipWorld = tipWorld,
                Age = 0f
            };
            _rawSliceCount = 1;
            _ribbonEmitting = true;
        }

        public void StopSwordRibbon()
        {
            _ribbonEmitting = false;
        }

        public void ClearAllTrailsAndArcs()
        {
            _ribbonEmitting = false;
            _rawSliceCount = 0;
            if (_ribbonMesh != null)
                _ribbonMesh.Clear();
            if (_ribbonRenderer != null)
                _ribbonRenderer.enabled = false;

            _slashPendingShow = false;
            _slashDelayTimer = 0f;
            _slashTimer = 0f;
            HideSlashArc();

            _skillWaveTimer = 0f;
            HideSkillWave();
        }

        /// <summary>
        /// Queues or immediately displays the tilted calligraphic slash crescent for comboStep (1..3).
        /// Called at SwingStart with a crisp ~25ms lead-in delay so the crescent tracks the live blade arc.
        /// </summary>
        public void TriggerSlashCrescent(
            Vector3 aimDirection,
            int comboStep,
            float sweepSign,
            Color tint,
            float durationSeconds,
            float leadInDelaySeconds = 0.025f)
        {
            EnsureSlashArcVisual();
            if (_slashTransform == null)
                return;

            _pendingSlashAim = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : transform.forward;
            _pendingSlashStep = Mathf.Clamp(comboStep, 1, 3);
            _slashSweepSign = sweepSign >= 0f ? 1f : -1f;
            _slashIsFinisher = _pendingSlashStep >= 3;
            _activeSlashTint = ClampSafeVfxColor(tint, MaxSafeAlpha);
            _slashDuration = Mathf.Clamp(durationSeconds, 0.11f, 0.22f);

            if (leadInDelaySeconds > 0.001f)
            {
                _slashPendingShow = true;
                _slashDelayTimer = leadInDelaySeconds;
            }
            else
            {
                _slashPendingShow = false;
                ShowSlashCrescentNow();
            }
        }

        public void TriggerSkillShockwave(Vector3 aimDirection, Color tint, float durationSeconds)
        {
            EnsureSkillWaveVisual();
            if (_skillWaveTransform == null)
                return;

            _skillWaveDir = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : transform.forward;
            _skillWaveStartPos = ResolveSlashAnchorWorldPosition(0f);
            _skillWaveTint = ClampSafeVfxColor(tint, MaxSafeAlpha);
            _skillWaveDuration = Mathf.Max(0.18f, durationSeconds);
            _skillWaveTimer = _skillWaveDuration;

            _skillWaveTransform.gameObject.SetActive(true);
            _skillWaveTransform.position = _skillWaveStartPos;
            _skillWaveTransform.rotation = Quaternion.LookRotation(_skillWaveDir, Vector3.up);
            _skillWaveTransform.localScale = new Vector3(0.84f, 1f, 0.74f);
            UpdateSkillWaveVisual();
        }

        /// <summary>
        /// Emits directional impact sparks using unscaled particle simulation so HitStop freeze frames
        /// stay crisp and electric instead of freezing sparks in mid-air.
        /// </summary>
        public void SpawnDirectionalHitSparks(Vector3 worldPos, Vector3 hitDir, Color sparkTint, bool isHeavyFinisher)
        {
            EnsureHitSparksSystem();
            if (_hitSparksPs == null)
                return;

            Vector3 dir = hitDir;
            dir.y = isHeavyFinisher ? 0.34f : 0.26f;
            if (dir.sqrMagnitude < 0.001f)
                dir = Vector3.forward;

            Transform sparkTf = _hitSparksPs.transform;
            sparkTf.position = worldPos;
            sparkTf.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);

            ParticleSystem.MainModule main = _hitSparksPs.main;
            main.useUnscaledTime = true;
            main.startColor = new Color(
                Mathf.Clamp(sparkTint.r, 0f, MaxSafeSparkRgbChannel),
                Mathf.Clamp(sparkTint.g, 0f, MaxSafeSparkRgbChannel),
                Mathf.Clamp(sparkTint.b, 0f, MaxSafeSparkRgbChannel),
                Mathf.Clamp(sparkTint.a, 0f, MaxSafeAlpha)
            );

            int burstCount = isHeavyFinisher ? Random.Range(10, 14) : Random.Range(7, 11);
            _hitSparksPs.Emit(burstCount);
        }

        public void TickVisuals(float scaledDt, float unscaledDt)
        {
            if (scaledDt <= 0f && unscaledDt <= 0f)
                return;

            // Keep slash arcs responsive during HitStop (timeScale ~0.05) while pausing cleanly on menu pause (timeScale == 0).
            float vfxDt = Time.timeScale <= 0.0001f
                ? 0f
                : (Time.timeScale < 0.2f ? unscaledDt * 0.32f : scaledDt);

            if (vfxDt <= 0f)
                return;

            if (_slashPendingShow)
            {
                _slashDelayTimer -= vfxDt;
                if (_slashDelayTimer <= 0f)
                {
                    _slashPendingShow = false;
                    ShowSlashCrescentNow();
                }
            }

            if (_slashTimer > 0f)
            {
                _slashTimer -= vfxDt;
                UpdateSlashArcVisual();
                if (_slashTimer <= 0f)
                {
                    _slashTimer = 0f;
                    HideSlashArc();
                }
            }

            if (_skillWaveTimer > 0f)
            {
                _skillWaveTimer -= vfxDt;
                UpdateSkillWaveVisual();
                if (_skillWaveTimer <= 0f)
                {
                    _skillWaveTimer = 0f;
                    HideSkillWave();
                }
            }
        }

        public void LateTickRibbon(float scaledDt, float unscaledDt)
        {
            float ribbonDt = Time.timeScale <= 0.0001f
                ? 0f
                : (Time.timeScale < 0.2f ? unscaledDt * 0.22f : scaledDt);

            if (ribbonDt <= 0f)
                return;

            UpdateSwordRibbonMesh(ribbonDt);
        }

        private void OnDestroy()
        {
            if (_crescentMaterial != null) { Destroy(_crescentMaterial); _crescentMaterial = null; }
            if (_ribbonMaterial != null) { Destroy(_ribbonMaterial); _ribbonMaterial = null; }
            if (_skillWaveMaterial != null) { Destroy(_skillWaveMaterial); _skillWaveMaterial = null; }
            if (_sparkMaterial != null) { Destroy(_sparkMaterial); _sparkMaterial = null; }
            if (_fallbackSparkTexture != null) { Destroy(_fallbackSparkTexture); _fallbackSparkTexture = null; }

            if (_comboSlashMeshes != null)
            {
                for (int i = 0; i < _comboSlashMeshes.Length; i++)
                {
                    if (_comboSlashMeshes[i] != null)
                        Destroy(_comboSlashMeshes[i]);
                }
                _comboSlashMeshes = null;
            }

            if (_ribbonMesh != null) { Destroy(_ribbonMesh); _ribbonMesh = null; }
            if (_skillWaveMesh != null) { Destroy(_skillWaveMesh); _skillWaveMesh = null; }
        }

        private void ShowSlashCrescentNow()
        {
            if (_slashTransform == null)
                return;

            int meshIdx = Mathf.Clamp(_pendingSlashStep - 1, 0, _comboSlashMeshes != null ? _comboSlashMeshes.Length - 1 : 0);
            if (_slashMeshFilter != null && _comboSlashMeshes != null && meshIdx < _comboSlashMeshes.Length)
            {
                _activeSlashMesh = _comboSlashMeshes[meshIdx];
                _slashMeshFilter.sharedMesh = _activeSlashMesh;
            }

            // Align crescent to each combo step's true 3D swing plane instead of a flat horizontal disc.
            float rollTilt;
            float pitchTilt;
            float heightBias;
            if (_pendingSlashStep == 1)
            {
                rollTilt = 16f;   // Right-to-left diagonal downward sweep
                pitchTilt = 6f;
                heightBias = 0.04f;
            }
            else if (_pendingSlashStep == 2)
            {
                rollTilt = -18f;  // Left-to-right rising backhand counter-slash
                pitchTilt = -5f;
                heightBias = -0.02f;
            }
            else
            {
                rollTilt = -30f;  // Heavy finisher diagonal cleave
                pitchTilt = 9f;
                heightBias = 0.08f;
            }

            _slashTimer = _slashDuration;
            _slashTransform.gameObject.SetActive(true);
            _slashTransform.position = ResolveSlashAnchorWorldPosition(heightBias);
            _slashTransform.rotation = Quaternion.LookRotation(_pendingSlashAim, Vector3.up) * Quaternion.Euler(pitchTilt, 0f, rollTilt);
            _slashTransform.localScale = Vector3.one;
            UpdateSlashArcVisual();
        }

        private void UpdateSlashArcVisual()
        {
            if (_slashTransform == null)
                return;

            float duration = Mathf.Max(0.10f, _slashDuration);
            float elapsed = Mathf.Clamp(duration - _slashTimer, 0f, duration);
            float progress = Mathf.Clamp01(elapsed / duration);

            // Crisp calligraphic head sweep (~48% duration) + smooth tail dissolve (~52% duration).
            float sweepHead = Mathf.Clamp01(elapsed / Mathf.Max(0.045f, duration * 0.48f));
            float sweepTail = Mathf.Clamp01((elapsed - duration * 0.24f) / Mathf.Max(0.055f, duration * 0.76f));

            float scaleBoost = Mathf.Lerp(0.92f, _slashIsFinisher ? 1.16f : 1.09f, sweepHead);
            _slashTransform.localScale = new Vector3(scaleBoost, 1f, scaleBoost);

            Color safeTint = ClampSafeVfxColor(_activeSlashTint, MaxSafeAlpha);
            bool appliedVertexSweep = false;

            if (_activeSlashMesh != null && _activeSlashMesh.vertexCount == _slashDynamicColors.Length)
            {
                Color innerColor = new Color(safeTint.r * 0.68f, safeTint.g * 0.66f, safeTint.b * 0.62f, 0f);
                for (int i = 0; i <= SlashArcSegments; i++)
                {
                    float uRaw = (float)i / SlashArcSegments;
                    float uSweep = _slashSweepSign >= 0f ? (1f - uRaw) : uRaw;

                    float headMask = Mathf.Clamp01((sweepHead - uSweep + 0.20f) / 0.20f);
                    float tailMask = Mathf.Clamp01((uSweep - sweepTail + 0.34f) / 0.34f);

                    // Guardrail #3: Strictly clamp Sin(u * PI) to [0, 1] before fractional Pow.
                    float tipTaper = Mathf.Clamp01(Mathf.Sin(uRaw * Mathf.PI));
                    float taperAlpha = Mathf.Pow(tipTaper, 0.45f);

                    float outerAlpha = Mathf.Clamp(safeTint.a * headMask * tailMask * taperAlpha, 0f, MaxSafeAlpha);
                    float innerAlpha = outerAlpha * 0.22f;

                    int vi = i * 2;
                    _slashDynamicColors[vi] = new Color(innerColor.r, innerColor.g, innerColor.b, innerAlpha);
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
            if (_slashTransform != null)
                _slashTransform.gameObject.SetActive(false);
        }

        private void UpdateSkillWaveVisual()
        {
            if (_skillWaveTransform == null)
                return;

            float duration = Mathf.Max(0.18f, _skillWaveDuration);
            float progress = 1f - Mathf.Clamp01(_skillWaveTimer / duration);
            float eased = 1f - (1f - progress) * (1f - progress);

            float travelDist = Mathf.Lerp(0.20f, _skillRange * 0.65f, eased);
            _skillWaveTransform.position = _skillWaveStartPos + _skillWaveDir * travelDist;
            _skillWaveTransform.rotation = Quaternion.LookRotation(_skillWaveDir, Vector3.up);

            float widthScale = Mathf.Lerp(0.88f, 1.66f, eased);
            float depthScale = Mathf.Lerp(0.78f, 1.42f, eased);
            _skillWaveTransform.localScale = new Vector3(widthScale, 1f, depthScale);

            if (_skillWaveRenderer != null)
            {
                // Guardrail #3: Strictly clamp Sin to [0, 1] before fractional Pow to prevent NaN HDR Bloom.
                float pulse = Mathf.Clamp01(Mathf.Sin(progress * Mathf.PI));
                float fade = Mathf.Clamp01((1f - progress * 0.72f) * Mathf.Pow(pulse, 0.25f) * 1.25f);
                Color safeTint = ClampSafeVfxColor(_skillWaveTint, MaxSafeAlpha);
                Color c = new Color(safeTint.r, safeTint.g, safeTint.b, Mathf.Clamp(safeTint.a * fade, 0f, MaxSafeAlpha));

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

        private void UpdateSwordRibbonMesh(float dt)
        {
            if (_ribbonMesh == null || _ribbonRenderer == null || _ribbonTransform == null)
                return;

            // Age raw slices and compact expired entries in-place (zero-GC).
            int writeIdx = 0;
            for (int i = 0; i < _rawSliceCount; i++)
            {
                RibbonSlice s = _rawSlices[i];
                s.Age += dt;
                if (s.Age < SwordRibbonLifetime)
                {
                    _rawSlices[writeIdx++] = s;
                }
            }
            _rawSliceCount = writeIdx;

            if (_ribbonEmitting && _visualRig != null)
            {
                ResolveClampedSwordEndpoints(out Vector3 baseWorld, out Vector3 tipWorld);

                // Guardrail #11: Reset ribbon if a cross-fade or teleport causes a single-frame jump > 1.65m.
                if (_rawSliceCount > 0)
                {
                    float jumpSqr = (tipWorld - _rawSlices[_rawSliceCount - 1].TipWorld).sqrMagnitude;
                    if (jumpSqr > SwordRibbonMaxSingleFrameJump * SwordRibbonMaxSingleFrameJump)
                    {
                        _rawSlices[0] = new RibbonSlice { BaseWorld = baseWorld, TipWorld = tipWorld, Age = 0f };
                        _rawSliceCount = 1;
                        _ribbonRenderer.enabled = false;
                        return;
                    }
                }

                bool shouldPush = _rawSliceCount == 0 ||
                                  (tipWorld - _rawSlices[_rawSliceCount - 1].TipWorld).sqrMagnitude >=
                                  (SwordRibbonMinStepDistance * SwordRibbonMinStepDistance);

                if (shouldPush)
                {
                    if (_rawSliceCount >= MaxRawRibbonSlices)
                    {
                        for (int i = 1; i < MaxRawRibbonSlices; i++)
                        {
                            _rawSlices[i - 1] = _rawSlices[i];
                        }
                        _rawSliceCount = MaxRawRibbonSlices - 1;
                    }

                    _rawSlices[_rawSliceCount++] = new RibbonSlice
                    {
                        BaseWorld = baseWorld,
                        TipWorld = tipWorld,
                        Age = 0f
                    };
                }
            }

            if (_rawSliceCount < 2)
            {
                _ribbonRenderer.enabled = false;
                return;
            }

            // Catmull-Rom sub-sampling (3 sub-steps per raw segment) produces razor-smooth curved arcs even at 30 FPS.
            int rawSegments = _rawSliceCount - 1;
            int outSliceCount = 1 + rawSegments * RibbonSubdivisionsPerSegment;
            if (outSliceCount > MaxSmoothedRibbonSlices)
                outSliceCount = MaxSmoothedRibbonSlices;

            Color safeTint = ClampSafeVfxColor(_ribbonTint, MaxSafeAlpha);
            int outIdx = 0;

            for (int seg = 0; seg < rawSegments; seg++)
            {
                int i0 = Mathf.Max(0, seg - 1);
                int i1 = seg;
                int i2 = seg + 1;
                int i3 = Mathf.Min(_rawSliceCount - 1, seg + 2);

                int subSteps = (seg == rawSegments - 1) ? RibbonSubdivisionsPerSegment + 1 : RibbonSubdivisionsPerSegment;
                for (int sub = 0; sub < subSteps && outIdx < outSliceCount; sub++)
                {
                    float t = (float)sub / RibbonSubdivisionsPerSegment;
                    Vector3 bPos = EvalCatmullRom(_rawSlices[i0].BaseWorld, _rawSlices[i1].BaseWorld, _rawSlices[i2].BaseWorld, _rawSlices[i3].BaseWorld, t);
                    Vector3 tPos = EvalCatmullRom(_rawSlices[i0].TipWorld, _rawSlices[i1].TipWorld, _rawSlices[i2].TipWorld, _rawSlices[i3].TipWorld, t);
                    float age = Mathf.Lerp(_rawSlices[i1].Age, _rawSlices[i2].Age, t);

                    float life = 1f - Mathf.Clamp01(age / SwordRibbonLifetime);
                    float u = outSliceCount > 1 ? (float)outIdx / (outSliceCount - 1) : 1f;
                    float headTailFade = life * life * Mathf.Clamp01(u * 2.4f);

                    int vi = outIdx * 2;
                    _ribbonVerts[vi] = _ribbonTransform.InverseTransformPoint(bPos);
                    _ribbonVerts[vi + 1] = _ribbonTransform.InverseTransformPoint(tPos);
                    _ribbonUvs[vi] = new Vector2(u, 0f);
                    _ribbonUvs[vi + 1] = new Vector2(u, 1f);

                    _ribbonColors[vi] = new Color(safeTint.r * 0.72f, safeTint.g * 0.72f, safeTint.b * 0.72f, Mathf.Clamp(safeTint.a * headTailFade * 0.14f, 0f, MaxSafeAlpha));
                    _ribbonColors[vi + 1] = new Color(safeTint.r, safeTint.g, safeTint.b, Mathf.Clamp(safeTint.a * headTailFade, 0f, MaxSafeAlpha));
                    outIdx++;
                }
            }

            int vertCount = outIdx * 2;
            int quadCount = Mathf.Max(0, outIdx - 1);
            for (int i = 0; i < quadCount; i++)
            {
                int vi = i * 2;
                int ti = i * 6;
                _ribbonTris[ti] = vi;
                _ribbonTris[ti + 1] = vi + 1;
                _ribbonTris[ti + 2] = vi + 2;

                _ribbonTris[ti + 3] = vi + 2;
                _ribbonTris[ti + 4] = vi + 1;
                _ribbonTris[ti + 5] = vi + 3;
            }

            Vector3 collapsePos = vertCount > 0 ? _ribbonVerts[vertCount - 1] : Vector3.zero;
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

            _ribbonMesh.vertices = _ribbonVerts;
            _ribbonMesh.uv = _ribbonUvs;
            _ribbonMesh.colors = _ribbonColors;
            _ribbonMesh.triangles = _ribbonTris;
            _ribbonMesh.RecalculateBounds();
            _ribbonRenderer.enabled = true;
        }

        private static Vector3 EvalCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3
            );
        }

        private Vector3 ResolveSlashAnchorWorldPosition(float heightBias)
        {
            Vector3 anchor = _visualRig != null
                ? _visualRig.GetSlashOriginWorldPosition()
                : transform.position + Vector3.up * 1.05f;

            float minPlaneY = transform.position.y + 0.88f;
            float maxPlaneY = transform.position.y + 1.32f;
            float targetY = transform.position.y + 1.06f + heightBias;

            if (_visualRig != null && _visualRig.SwordTipTransform != null)
            {
                float midBladeY = 0.5f * (_visualRig.GetSwordBaseWorldPosition().y + _visualRig.GetSwordTipWorldPosition().y);
                targetY = Mathf.Lerp(targetY, midBladeY, 0.55f);
            }

            anchor.y = Mathf.Clamp(targetY, minPlaneY, maxPlaneY);
            return anchor;
        }

        private void ResolveClampedSwordEndpoints(out Vector3 baseWorld, out Vector3 tipWorld)
        {
            if (_visualRig != null)
            {
                baseWorld = _visualRig.GetSwordBaseWorldPosition();
                tipWorld = _visualRig.GetSwordTipWorldPosition();
            }
            else
            {
                baseWorld = transform.position + Vector3.up * 1.04f;
                tipWorld = baseWorld + _lastAimDirection * 1.06f;
            }

            float minGroundSafeY = transform.position.y + 0.14f;
            if (baseWorld.y < minGroundSafeY) baseWorld.y = minGroundSafeY;
            if (tipWorld.y < minGroundSafeY) tipWorld.y = minGroundSafeY;

            if ((tipWorld - baseWorld).sqrMagnitude < 0.04f)
            {
                Vector3 dir = _lastAimDirection.sqrMagnitude > 0.001f ? _lastAimDirection : transform.forward;
                tipWorld = baseWorld + dir.normalized * 1.04f;
            }
        }

        private void EnsureSwordRibbonVisual()
        {
            if (_ribbonTransform != null)
                return;

            GameObject ribbonObj = new GameObject("SwordRibbonVisual");
            ribbonObj.transform.SetParent(transform, false);
            ribbonObj.transform.localPosition = Vector3.zero;
            ribbonObj.transform.localRotation = Quaternion.identity;
            ribbonObj.transform.localScale = Vector3.one;

            _ribbonMesh = new Mesh { name = "ProceduralSwordRibbon_CatmullRom" };
            _ribbonMesh.MarkDynamic();

            MeshFilter mf = ribbonObj.AddComponent<MeshFilter>();
            mf.sharedMesh = _ribbonMesh;

            MeshRenderer mr = ribbonObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetOrCreateRibbonMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            GpuResidentOptOut.Exclude(mr);

            _ribbonTransform = ribbonObj.transform;
            _ribbonRenderer = mr;
            _ribbonRenderer.enabled = false;
        }

        private void EnsureSlashArcVisual()
        {
            if (_comboSlashMeshes == null)
            {
                _comboSlashMeshes = new Mesh[3];
                _comboSlashMeshes[0] = BuildCrescentMesh(_innerRadius, _outerRadius + 0.06f, 126f, SlashArcSegments, false);
                _comboSlashMeshes[1] = BuildCrescentMesh(Mathf.Max(0.76f, _innerRadius - 0.06f), _outerRadius + 0.12f, 138f, SlashArcSegments, false);
                _comboSlashMeshes[2] = BuildCrescentMesh(Mathf.Max(0.70f, _innerRadius - 0.14f), _outerRadius + 0.30f, 162f, SlashArcSegments, true);
            }

            if (_slashTransform != null)
            {
                _slashRenderer = _slashTransform.GetComponentInChildren<Renderer>(true);
                GpuResidentOptOut.Exclude(_slashRenderer);
                _slashMeshFilter = _slashTransform.GetComponentInChildren<MeshFilter>(true);
                if (_slashMeshFilter != null)
                {
                    _activeSlashMesh = _comboSlashMeshes[0];
                    _slashMeshFilter.sharedMesh = _activeSlashMesh;
                }
                if (_slashRenderer != null)
                {
                    _slashRenderer.sharedMaterial = GetOrCreateCrescentMaterial();
                }
                return;
            }

            GameObject arcObj = new GameObject("SlashArcVisual");
            arcObj.transform.SetParent(transform, false);
            arcObj.transform.localPosition = new Vector3(0f, 1.04f, 0f);

            _activeSlashMesh = _comboSlashMeshes[0];
            _slashMeshFilter = arcObj.AddComponent<MeshFilter>();
            _slashMeshFilter.sharedMesh = _activeSlashMesh;

            MeshRenderer mr = arcObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetOrCreateCrescentMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            GpuResidentOptOut.Exclude(mr);

            _slashTransform = arcObj.transform;
            _slashRenderer = mr;
        }

        private void EnsureSkillWaveVisual()
        {
            if (_skillWaveTransform != null)
                return;

            GameObject waveObj = new GameObject("KutDarbesiShockwaveVisual");
            waveObj.transform.SetParent(transform, false);
            waveObj.transform.localPosition = new Vector3(0f, 0.96f, 0f);

            _skillWaveMesh = BuildSkillShockwaveMesh(0.88f, 2.15f, 132f, 24);

            MeshFilter mf = waveObj.AddComponent<MeshFilter>();
            mf.sharedMesh = _skillWaveMesh;

            MeshRenderer mr = waveObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetOrCreateSkillWaveMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            GpuResidentOptOut.Exclude(mr);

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
            main.useUnscaledTime = true; // Burst vividly during HitStop freeze frames!
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.11f, 0.16f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5.2f, 8.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.17f);
            main.gravityModifier = 0.35f;
            main.maxParticles = 80;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.startColor = new Color(0.58f, 0.56f, 0.50f, 0.44f);

            ParticleSystem.EmissionModule emission = _hitSparksPs.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = _hitSparksPs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.08f;

            ParticleSystem.ColorOverLifetimeModule colOverLife = _hitSparksPs.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient fadeGrad = new Gradient();
            fadeGrad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.76f, 0.72f, 0.66f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLife.color = new ParticleSystem.MinMaxGradient(fadeGrad);

            ParticleSystem.SizeOverLifetimeModule sizeOverLife = _hitSparksPs.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.12f));

            ParticleSystemRenderer psr = sparkObj.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.lengthScale = 1.80f;
                psr.velocityScale = 0.055f;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
                psr.sharedMaterial = GetOrCreateSparkMaterial();
            }
        }

        private Material CreateTexturedUrpSlashMaterial(string matName, Texture2D tex)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");

            Material mat = new Material(shader) { name = matName };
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

        private Material GetOrCreateCrescentMaterial()
        {
            if (_crescentMaterial != null)
                return _crescentMaterial;

            if (_crescentTexture == null)
                _crescentTexture = Resources.Load<Texture2D>("VFX/Tex_SlashCrescent_URP");

            _crescentMaterial = CreateTexturedUrpSlashMaterial("SlashCrescent_URP_StylizedMat", _crescentTexture);
            return _crescentMaterial;
        }

        private Material GetOrCreateRibbonMaterial()
        {
            if (_ribbonMaterial != null)
                return _ribbonMaterial;

            if (_ribbonTexture == null)
                _ribbonTexture = Resources.Load<Texture2D>("VFX/Tex_SlashRibbon_URP");

            _ribbonMaterial = CreateTexturedUrpSlashMaterial("SlashRibbon_URP_StylizedMat", _ribbonTexture);
            return _ribbonMaterial;
        }

        private Material GetOrCreateSkillWaveMaterial()
        {
            if (_skillWaveMaterial != null)
                return _skillWaveMaterial;

            if (_crescentTexture == null)
                _crescentTexture = Resources.Load<Texture2D>("VFX/Tex_SlashCrescent_URP");

            _skillWaveMaterial = CreateTexturedUrpSlashMaterial("KutShockwave_URP_StylizedMat", _crescentTexture);
            return _skillWaveMaterial;
        }

        private Material GetOrCreateSparkMaterial()
        {
            if (_sparkMaterial != null)
                return _sparkMaterial;

            // Use Sprite-Unlit-Default first: guaranteed alpha-blended transparency in URP without opaque quad fallback.
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

            _sparkMaterial = new Material(shader) { name = "HeroHitSparks_Unscaled_RuntimeMat" };
            _sparkMaterial.color = Color.white;
            if (_sparkMaterial.HasProperty("_BaseColor"))
                _sparkMaterial.SetColor("_BaseColor", Color.white);

            // Always use pure white-RGB radial-alpha spark texture so AlphaBlend never draws black-background square fringes.
            Texture2D tex = GetOrCreateFallbackSparkTexture();
            if (tex != null)
            {
                _sparkMaterial.mainTexture = tex;
                if (_sparkMaterial.HasProperty("_BaseMap"))
                    _sparkMaterial.SetTexture("_BaseMap", tex);
                if (_sparkMaterial.HasProperty("_MainTex"))
                    _sparkMaterial.SetTexture("_MainTex", tex);
            }

            if (_sparkMaterial.HasProperty("_Surface"))
            {
                _sparkMaterial.SetFloat("_Surface", 1f);
                _sparkMaterial.SetFloat("_Blend", 0f);
                _sparkMaterial.SetFloat("_ZWrite", 0f);
                _sparkMaterial.SetOverrideTag("RenderType", "Transparent");
                _sparkMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                _sparkMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                _sparkMaterial.renderQueue = (int)RenderQueue.Transparent;
                _sparkMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            return _sparkMaterial;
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
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, radial * radial));
                }
            }

            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _fallbackSparkTexture = tex;
            return _fallbackSparkTexture;
        }

        private static Mesh BuildCrescentMesh(float innerRadius, float outerRadius, float totalAngleDeg, int segments, bool isFinisher)
        {
            Mesh mesh = new Mesh { name = isFinisher ? "ProceduralSlashCrescent_Finisher" : "ProceduralSlashCrescent_Stylized" };
            mesh.MarkDynamic();

            int vertCount = (segments + 1) * 2;
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color[] colors = new Color[vertCount];
            int[] tris = new int[segments * 6];

            float startRad = -totalAngleDeg * 0.5f * Mathf.Deg2Rad;
            float endRad = totalAngleDeg * 0.5f * Mathf.Deg2Rad;

            Color outerBladeEdge = isFinisher
                ? new Color(0.64f, 0.46f, 0.24f, 0.45f)
                : new Color(0.54f, 0.60f, 0.64f, 0.42f);
            Color innerTrail = isFinisher
                ? new Color(0.54f, 0.36f, 0.16f, 0.0f)
                : new Color(0.44f, 0.48f, 0.52f, 0.0f);

            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float angle = Mathf.Lerp(startRad, endRad, t);
                float sin = Mathf.Sin(angle);
                float cos = Mathf.Cos(angle);

                // Guardrail #3: Strictly clamp Sin(t * PI) to [0, 1] before fractional Pow.
                float tipTaper = Mathf.Clamp01(Mathf.Sin(t * Mathf.PI));
                float rInner = Mathf.Lerp(outerRadius - 0.04f, innerRadius, tipTaper);
                float rOuter = outerRadius;

                int vi = i * 2;
                verts[vi] = new Vector3(sin * rInner, 0f, cos * rInner);
                verts[vi + 1] = new Vector3(sin * rOuter, 0f, cos * rOuter);
                uvs[vi] = new Vector2(t, 0f);
                uvs[vi + 1] = new Vector2(t, 1f);

                colors[vi] = innerTrail;
                colors[vi + 1] = new Color(outerBladeEdge.r, outerBladeEdge.g, outerBladeEdge.b, outerBladeEdge.a * Mathf.Pow(tipTaper, 0.45f));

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
            Mesh mesh = new Mesh { name = "ProceduralKutShockwave_Stylized" };
            int vertCount = (segments + 1) * 2;
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color[] colors = new Color[vertCount];
            int[] tris = new int[segments * 6];

            float startRad = -totalAngleDeg * 0.5f * Mathf.Deg2Rad;
            float endRad = totalAngleDeg * 0.5f * Mathf.Deg2Rad;

            // Vertex alpha shapes the crescent taper (0 -> 1); MPB applies Bloom-safe color & alpha (RGB<=0.65, A<=0.45) cleanly without double-dimming.
            Color outerMask = new Color(1f, 1f, 1f, 1f);
            Color innerMask = new Color(0.95f, 0.85f, 0.65f, 0.14f);

            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float angle = Mathf.Lerp(startRad, endRad, t);
                float sin = Mathf.Sin(angle);
                float cos = Mathf.Cos(angle);

                float tipTaper = Mathf.Clamp01(Mathf.Sin(t * Mathf.PI));
                float rInner = Mathf.Lerp(outerRadius - 0.06f, innerRadius, tipTaper);
                float rOuter = outerRadius;

                int vi = i * 2;
                verts[vi] = new Vector3(sin * rInner, 0f, cos * rInner);
                verts[vi + 1] = new Vector3(sin * rOuter, 0f, cos * rOuter);
                uvs[vi] = new Vector2(t, 0f);
                uvs[vi + 1] = new Vector2(t, 1f);

                float edgeAlpha = Mathf.Pow(tipTaper, 0.42f);
                colors[vi] = new Color(innerMask.r, innerMask.g, innerMask.b, innerMask.a * edgeAlpha);
                colors[vi + 1] = new Color(outerMask.r, outerMask.g, outerMask.b, outerMask.a * edgeAlpha);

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
