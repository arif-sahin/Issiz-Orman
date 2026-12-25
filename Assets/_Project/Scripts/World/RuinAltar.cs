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

        [SerializeField] private Light altarGlowLight;
        [SerializeField] private Renderer runeRenderer;
        [SerializeField] private GameObject activeParticlesRoot;
        [SerializeField] private Color dormantColor = new Color(0.25f, 0.42f, 0.55f, 1f);
        [SerializeField] private Color awakenedColor = new Color(1f, 0.78f, 0.25f, 1f);
        [SerializeField] private float dormantIntensity = 0.85f;
        [SerializeField] private float awakenedIntensity = 3.8f;

        private bool _activated;
        private MaterialPropertyBlock _mpb;

        public bool IsAwakened =>
            GameManager.Instance != null &&
            (GameManager.Instance.AlphaDefeated || GameManager.Instance.HasSacredRelic);

        public string InteractPrompt =>
            IsAwakened
                ? LocalizationService.Pick("[E] Kadim Sunağı Mühürle (Zafer)", "[E] Seal the Ancient Altar (Victory)")
                : LocalizationService.Pick("[E] Kadim Sunağı İncele", "[E] Inspect the Ancient Altar");

        public bool CanInteract =>
            !_activated && (GameManager.Instance == null || GameManager.Instance.State == GameState.Playing);

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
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

            if (IsAwakened)
            {
                _activated = true;
                AudioManager.Instance?.PlayVictory();
                GameManager.Instance?.TriggerVictory();
            }
            else
            {
                AudioManager.Instance?.PlayLoreOpen();
                GameManager.Instance?.ShowToast(LocalizationService.Pick(
                    "Kadim Sunak mühürlü! Önce Kara Çakal'ı (Alfa) alt et.",
                    "The Ancient Altar is sealed! Defeat the Black Jackal (Alpha) first."));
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
                runeRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, targetColor);
                _mpb.SetColor(ColorId, targetColor);
                _mpb.SetColor(EmissionColorId, targetColor * (awakened ? 2.2f : 0.6f));
                runeRenderer.SetPropertyBlock(_mpb);
            }
        }
    }
}
