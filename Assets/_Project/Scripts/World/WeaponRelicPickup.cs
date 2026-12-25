using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using IssizOrman.Player;

namespace IssizOrman.World
{
    /// <summary>
    /// Interactive world relic pickup for modular weapons (e.g., Relic 1H Sword embedded in mossy stone)
    /// or off-hand equipment (e.g., Kalkan Shield on Hand_L).
    /// Grasping the relic equips it onto PlayerCombat/CharacterVisualRig and triggers a Valheim-style
    /// Göktürk -> TR/EN muscle-memory awakening banner (STORY_BIBLE.md MEM_SWORD_01).
    /// </summary>
    public class WeaponRelicPickup : MonoBehaviour, IInteractable
    {
        [Header("Modular Equipment Payload")]
        public WeaponDefinition weaponToEquip;
        public OffHandDefinition offHandToEquip;

        [Header("Muscle-Memory Awakening Narrative (STORY_BIBLE.md)")]
        public LoreSignDataSO awakeningMemoryData;
        public string combatHintTr = "[Sol Tık] 3'lü Kılıç Kombosu  ·  [Boşluk] Sıyrıl";
        public string combatHintEn = "[LMB] 3-Hit Sword Combo  ·  [Space] Dodge Roll";

        [Header("Localized Interact Prompt")]
        public string promptTr = "[E] Kadim Kılıcı Kavra";
        public string promptEn = "[E] Grasp the Ancient Blade";

        [Header("Visuals (Blade Embedded In Stone Plinth)")]
        public GameObject pickupVisualRoot;
        public Light runePointLight;
        public Color runeAccentColor = new Color(0.24f, 0.60f, 0.64f, 1f);
        public bool subtleFloatWhenGrounded;
        public float pulseSpeed = 2.1f;

        private bool _collected;
        private float _baseLightIntensity = 1.6f;
        private Vector3 _visualRestLocalPos;
        private ParticleSystem _burstParticles;
        private Material _burstParticleMat;

        public bool IsCollected => _collected;

        public string PersistenceId
        {
            get
            {
                if (weaponToEquip != null && !string.IsNullOrWhiteSpace(weaponToEquip.weaponId))
                    return "weapon:" + weaponToEquip.weaponId;
                if (offHandToEquip != null && !string.IsNullOrWhiteSpace(offHandToEquip.offHandId))
                    return "offhand:" + offHandToEquip.offHandId;
                return gameObject.name;
            }
        }

        public string InteractPrompt => LocalizationService.Pick(promptTr, promptEn);

        public bool CanInteract
        {
            get
            {
                if (_collected)
                    return false;
                if (weaponToEquip == null && offHandToEquip == null)
                    return false;
                if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                    return false;
                return true;
            }
        }

        private void Awake()
        {
            if (pickupVisualRoot != null)
                _visualRestLocalPos = pickupVisualRoot.transform.localPosition;

            if (runePointLight != null)
            {
                _baseLightIntensity = runePointLight.intensity;
                runePointLight.color = ClampBloomSafe(runeAccentColor);
            }
        }

        private void OnDestroy()
        {
            if (_burstParticleMat != null)
            {
                Destroy(_burstParticleMat);
                _burstParticleMat = null;
            }
        }

        private void Update()
        {
            if (_collected)
                return;

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed);
            if (runePointLight != null)
            {
                runePointLight.intensity = _baseLightIntensity * Mathf.Lerp(0.72f, 1.25f, pulse);
            }

            if (subtleFloatWhenGrounded && pickupVisualRoot != null)
            {
                pickupVisualRoot.transform.localPosition = _visualRestLocalPos + Vector3.up * (Mathf.Sin(Time.time * 2.2f) * 0.05f);
            }
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract)
                return;

            PlayerCombat combat = interactor != null
                ? interactor.GetComponentInParent<PlayerCombat>()
                : FindFirstObjectByType<PlayerCombat>();

            if (combat == null)
                return;

            _collected = true;

            if (weaponToEquip != null)
            {
                combat.EquipWeapon(weaponToEquip, playFeedback: false);
            }

            if (offHandToEquip != null)
            {
                combat.EquipOffHand(offHandToEquip, playFeedback: false);
            }

            if (pickupVisualRoot != null)
            {
                pickupVisualRoot.SetActive(false);
            }

            SpawnAwakeningBurst();
            AudioManager.Instance?.PlayMemoryAwakening();
            CameraFollow3D.Instance?.AddImpactFeedback(Vector3.forward, 0.14f, 0.14f, 0.18f, 0.22f);

            if (awakeningMemoryData != null)
            {
                GameManager.Instance?.TriggerMemoryAwakening(awakeningMemoryData, combatHintTr, combatHintEn);
            }
            else if (weaponToEquip != null)
            {
                string msg = LocalizationService.IsEnglish
                    ? $"Equipped: {weaponToEquip.GetLocalizedName(true)}"
                    : $"Kuşanıldı: {weaponToEquip.GetLocalizedName(false)}";
                GameManager.Instance?.ShowToast(msg);
            }
            else if (offHandToEquip != null)
            {
                string msg = LocalizationService.IsEnglish
                    ? $"Equipped: {offHandToEquip.GetLocalizedName(true)}"
                    : $"Kuşanıldı: {offHandToEquip.GetLocalizedName(false)}";
                GameManager.Instance?.ShowToast(msg);
            }

            StartCoroutine(FadeOutLightRoutine());
            SaveManager.Instance?.RecordRelicCollectedAndSave(PersistenceId);
        }

        /// <summary>
        /// Silently hides the relic visual and light when restoring a save where it was already taken.
        /// </summary>
        public void RestoreCollectedSilent()
        {
            _collected = true;
            if (pickupVisualRoot != null)
            {
                pickupVisualRoot.SetActive(false);
            }

            if (runePointLight != null)
            {
                runePointLight.intensity = 0f;
                runePointLight.enabled = false;
            }
        }

        private IEnumerator FadeOutLightRoutine()
        {
            if (runePointLight == null)
                yield break;

            float startInt = runePointLight.intensity;
            float elapsed = 0f;
            const float dur = 0.85f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                runePointLight.intensity = Mathf.Lerp(startInt, 0f, t);
                yield return null;
            }
            runePointLight.enabled = false;
        }

        private void SpawnAwakeningBurst()
        {
            if (_burstParticles == null)
            {
                GameObject fx = new GameObject("AwakeningRuneBurstVFX");
                fx.transform.SetParent(transform, false);
                fx.transform.localPosition = Vector3.up * 0.9f;
                _burstParticles = fx.AddComponent<ParticleSystem>();
                _burstParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                ParticleSystem.MainModule main = _burstParticles.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.8f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
                main.gravityModifier = -0.22f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                Color safe = ClampBloomSafe(runeAccentColor);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(safe.r, safe.g, safe.b, 0.44f),
                    new Color(0.64f, 0.46f, 0.24f, 0.40f));

                ParticleSystem.EmissionModule em = _burstParticles.emission;
                em.enabled = false;

                ParticleSystem.ShapeModule shape = _burstParticles.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.25f;

                ParticleSystem.SizeOverLifetimeModule sol = _burstParticles.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

                ParticleSystemRenderer psr = fx.GetComponent<ParticleSystemRenderer>();
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                            ?? Shader.Find("Sprites/Default");
                _burstParticleMat = new Material(sh) { name = "AwakeningBurst_RuntimeMat" };
                if (_burstParticleMat.HasProperty("_Surface"))
                {
                    _burstParticleMat.SetFloat("_Surface", 1f);
                    _burstParticleMat.SetFloat("_ZWrite", 0f);
                    _burstParticleMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    _burstParticleMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    _burstParticleMat.renderQueue = (int)RenderQueue.Transparent;
                    _burstParticleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                }
                Texture2D glowTex = Resources.Load<Texture2D>("VFX/Tex_SoftGlowParticle");
                if (glowTex != null)
                {
                    _burstParticleMat.mainTexture = glowTex;
                    if (_burstParticleMat.HasProperty("_BaseMap"))
                        _burstParticleMat.SetTexture("_BaseMap", glowTex);
                }
                psr.sharedMaterial = _burstParticleMat;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            _burstParticles.Emit(24);
        }

        private static Color ClampBloomSafe(Color c)
        {
            return new Color(
                Mathf.Clamp(c.r, 0f, 0.65f),
                Mathf.Clamp(c.g, 0f, 0.65f),
                Mathf.Clamp(c.b, 0f, 0.65f),
                Mathf.Clamp01(c.a));
        }
    }
}
