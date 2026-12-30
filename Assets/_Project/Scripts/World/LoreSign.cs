using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using UnityEngine;

namespace IssizOrman.World
{
    public class LoreSign : MonoBehaviour, IInteractable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private LoreSignDataSO data;
        [SerializeField] private Light runeGlowLight;
        [SerializeField] private Transform pulseVisual;
        [SerializeField] private Renderer runeRenderer;
        [SerializeField] private float pulseSpeed = 2.2f;
        [SerializeField] private float bobAmplitude = 0.06f;
        [SerializeField] private float glowMinIntensity = 1.2f;
        [SerializeField] private float glowMaxIntensity = 2.6f;

        private Vector3 _initialVisualLocalPos;
        private MaterialPropertyBlock _mpb;
        private float _phaseOffset;

        public LoreSignDataSO Data => data;

        public string InteractPrompt
        {
            get
            {
                string prefix = LocalizationService.IsEnglish ? "[E] Read: " : "[E] Oku: ";
                string title = data != null ? data.GetLocalizedTitle() : (LocalizationService.IsEnglish ? "Inscription" : "Yazıt");
                return prefix + title;
            }
        }

        public bool CanInteract =>
            data != null && (GameManager.Instance == null || GameManager.Instance.State == GameState.Playing);

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            GpuResidentOptOut.Exclude(runeRenderer);
            _phaseOffset = (transform.position.x + transform.position.z) * 0.37f;

            if (pulseVisual != null)
            {
                _initialVisualLocalPos = pulseVisual.localPosition;
            }

            ApplyRuneColor();
        }

        private void Update()
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed + _phaseOffset);

            if (runeGlowLight != null)
            {
                runeGlowLight.intensity = Mathf.Lerp(glowMinIntensity, glowMaxIntensity, pulse);
            }

            if (pulseVisual != null)
            {
                Vector3 pos = _initialVisualLocalPos;
                pos.y += (pulse - 0.5f) * 2f * bobAmplitude;
                pulseVisual.localPosition = pos;
            }
        }

        public void SetData(LoreSignDataSO newData)
        {
            data = newData;
            ApplyRuneColor();
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract)
            {
                return;
            }

            AudioManager.Instance?.PlayLoreOpen();
            GameManager.Instance?.OpenLoreSign(data);
        }

        private void ApplyRuneColor()
        {
            if (data == null)
            {
                return;
            }

            if (runeGlowLight != null)
            {
                runeGlowLight.color = data.runeColor;
            }

            if (runeRenderer != null)
            {
                // Guardrail #3: Clamp emission strictly to RGB <= 0.65 to stay Bloom-safe
                Color safeEmission = new Color(
                    Mathf.Clamp(data.runeColor.r, 0f, 0.65f),
                    Mathf.Clamp(data.runeColor.g, 0f, 0.65f),
                    Mathf.Clamp(data.runeColor.b, 0f, 0.65f),
                    1f);
                runeRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, data.runeColor);
                _mpb.SetColor(EmissionColorId, safeEmission);
                runeRenderer.SetPropertyBlock(_mpb);
            }
        }
    }
}
