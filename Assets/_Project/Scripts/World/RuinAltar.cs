using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using UnityEngine;

namespace IssizOrman.World
{
    public class RuinAltar : MonoBehaviour, IInteractable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // Guardrail #3: Keep HDR emission channels within the Bloom-safe ceiling so blue flame particles never wash out.
        private const float MaxBloomSafeEmissionChannel = 0.65f;

        [SerializeField] private Light altarGlowLight;
        [SerializeField] private Renderer runeRenderer;
        [SerializeField] private GameObject activeParticlesRoot;
        [SerializeField] private Color dormantColor = new Color(0.25f, 0.42f, 0.55f, 1f);
        [SerializeField] private Color awakenedColor = new Color(1f, 0.78f, 0.25f, 1f);
        [SerializeField] private float dormantIntensity = 0.85f;
        [SerializeField] private float awakenedIntensity = 3.8f;

        [Header("Threshold Gate Mode (Demo Finale)")]
        [SerializeField] private bool useThresholdGatePrompts;
        [SerializeField] private LoreSignDataSO victoryMemoryData;

        private bool _activated;
        private MaterialPropertyBlock _mpb;

        public bool IsAwakened =>
            GameManager.Instance != null &&
            (GameManager.Instance.AlphaDefeated || GameManager.Instance.HasSacredRelic);

        public string InteractPrompt
        {
            get
            {
                if (useThresholdGatePrompts)
                {
                    return IsAwakened
                        ? LocalizationService.Pick("[E] Kadim Geçitten Geç (Zafer)", "[E] Cross the Ancient Threshold (Victory)")
                        : LocalizationService.Pick("[E] Mühürlü Kadim Geçidi İncele", "[E] Inspect the Sealed Threshold Gate");
                }

                return IsAwakened
                    ? LocalizationService.Pick("[E] Kadim Sunağı Mühürle (Zafer)", "[E] Seal the Ancient Altar (Victory)")
                    : LocalizationService.Pick("[E] Kadim Sunağı İncele", "[E] Inspect the Ancient Altar");
            }
        }

        public bool CanInteract =>
            !_activated && (GameManager.Instance == null || GameManager.Instance.State == GameState.Playing);

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            GpuResidentOptOut.Exclude(runeRenderer);
            UpdateAltarVisuals(immediate: true);
        }

        private void Update()
        {
            UpdateAltarVisuals(immediate: false);
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract)
            {
                return;
            }

            // Guardrail #12: Use explicit != null checks on MonoBehaviour singletons (avoid null-conditional on UnityEngine.Object).
            GameManager gm = GameManager.Instance;
            AudioManager am = AudioManager.Instance;

            if (IsAwakened)
            {
                _activated = true;
                if (victoryMemoryData != null && gm != null)
                {
                    gm.TriggerMemoryAwakening(victoryMemoryData);
                }
                if (am != null)
                {
                    am.PlayVictory();
                }
                if (gm != null)
                {
                    gm.TriggerVictory();
                }
            }
            else
            {
                if (am != null)
                {
                    am.PlayLoreOpen();
                }
                string lockedMsg = useThresholdGatePrompts
                    ? LocalizationService.Pick(
                        "Kadim Geçit mühürlü! Önce Boz Alaca'yı (Alfa Kurt) alt et.",
                        "The Ancient Threshold is sealed! Defeat Boz Alaca (Alpha Wolf) first.")
                    : LocalizationService.Pick(
                        "Kadim Sunak mühürlü! Önce Kara Çakal'ı (Alfa) alt et.",
                        "The Ancient Altar is sealed! Defeat the Black Jackal (Alpha) first.");
                if (gm != null)
                {
                    gm.ShowToast(lockedMsg);
                }
            }
        }

        private void UpdateAltarVisuals(bool immediate)
        {
            bool awakened = IsAwakened;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * (awakened ? 3.2f : 1.4f));

            Color targetColor = awakened ? awakenedColor : dormantColor;
            float targetIntensity = awakened
                ? Mathf.Lerp(awakenedIntensity * 0.8f, awakenedIntensity * 1.15f, pulse)
                : Mathf.Lerp(dormantIntensity * 0.75f, dormantIntensity * 1.15f, pulse);

            if (altarGlowLight != null)
            {
                altarGlowLight.color = immediate
                    ? targetColor
                    : Color.Lerp(altarGlowLight.color, targetColor, Time.deltaTime * 4f);
                altarGlowLight.intensity = immediate
                    ? targetIntensity
                    : Mathf.Lerp(altarGlowLight.intensity, targetIntensity, Time.deltaTime * 4f);
            }

            if (activeParticlesRoot != null && activeParticlesRoot.activeSelf != awakened)
            {
                activeParticlesRoot.SetActive(awakened);
            }

            if (runeRenderer != null)
            {
                if (_mpb == null)
                {
                    _mpb = new MaterialPropertyBlock();
                }

                // Guardrail #3: Hue-preserving Bloom-safe emission ceiling (RGB <= 0.65) so sacred blue flames stay crisp.
                float desiredPeak = awakened
                    ? Mathf.Lerp(0.50f, MaxBloomSafeEmissionChannel, pulse)
                    : Mathf.Lerp(0.28f, 0.44f, pulse);
                float maxChannel = Mathf.Max(targetColor.r, Mathf.Max(targetColor.g, targetColor.b));
                float scale = maxChannel > 0.0001f
                    ? Mathf.Min(desiredPeak, MaxBloomSafeEmissionChannel / maxChannel)
                    : 0f;

                Color safeEmission = new Color(
                    Mathf.Clamp(targetColor.r * scale, 0f, MaxBloomSafeEmissionChannel),
                    Mathf.Clamp(targetColor.g * scale, 0f, MaxBloomSafeEmissionChannel),
                    Mathf.Clamp(targetColor.b * scale, 0f, MaxBloomSafeEmissionChannel),
                    1f);

                runeRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, targetColor);
                _mpb.SetColor(ColorId, targetColor);
                _mpb.SetColor(EmissionColorId, safeEmission);
                runeRenderer.SetPropertyBlock(_mpb);
            }
        }
    }
}
