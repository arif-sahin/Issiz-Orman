using System;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using IssizOrman.Player;
using UnityEngine;

namespace IssizOrman.World
{
    /// <summary>
    /// Ancient Kut Blessing Shrine & Çakal Dişi (Jackal Fang) exchange anvil.
    /// Opens an interactive 3-choice Orhun Kut modal (1-of-3 roguelite blessing per run)
    /// while keeping Çakal Dişi exchanges repeatable as long as the player holds fangs.
    /// </summary>
    public class KutBlessingShrine : MonoBehaviour, IInteractable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Blessing (Legacy Serialized Fields Preserved)")]
        [SerializeField] private float damageMultiplier = 1.35f;
        [SerializeField] private string blessingToast = "Bozkurt Keskinliği kılıcına işlendi (+%35 Hasar)!";

        [Header("Visuals")]
        [SerializeField] private Light shrineGlowLight;
        [SerializeField] private Renderer runeRenderer;
        [SerializeField] private ParticleSystem blessingParticles;
        [SerializeField] private Color activeRuneColor = new Color(0.88f, 0.66f, 0.22f, 1f);
        [SerializeField] private Color spentRuneColor = new Color(0.28f, 0.50f, 0.48f, 1f);
        [SerializeField] private float activeGlowMin = 1.6f;
        [SerializeField] private float activeGlowMax = 2.8f;
        [SerializeField] private float spentGlowIntensity = 0.85f;

        private bool _blessingClaimed;
        private KutBlessingType _claimedBlessing = KutBlessingType.None;
        private MaterialPropertyBlock _mpb;
        private float _phaseOffset;
        private bool _subscribedToGameManager;

        /// <summary>
        /// Fired when the player interacts with a KutBlessingShrine so ForestUIManager opens the Orhun shrine modal.
        /// </summary>
        public static event Action<KutBlessingShrine, GameObject> OnShrineInteractionRequested;

        /// <summary>
        /// Fired whenever a blessing is claimed or a Çakal Dişi exchange completes on this shrine.
        /// </summary>
        public static event Action<KutBlessingShrine> OnShrineStateChanged;

        public bool IsUsed => _blessingClaimed;
        public bool BlessingClaimed => _blessingClaimed;
        public KutBlessingType ClaimedBlessing => _claimedBlessing;

        public string InteractPrompt => _blessingClaimed
            ? LocalizationService.Pick("[E] Kut Sunağı — Çakal Dişi Takası", "[E] Kut Shrine — Jackal Fang Exchange")
            : LocalizationService.Pick("[E] Kut Sunağı — Lütuf Seç & Diş Takası", "[E] Kut Shrine — Claim Blessing & Exchange");

        public bool CanInteract =>
            GameManager.Instance == null || GameManager.Instance.State == GameState.Playing;

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            GpuResidentOptOut.Exclude(runeRenderer);
            _phaseOffset = (transform.position.x + transform.position.z) * 0.41f;

            if (shrineGlowLight == null)
            {
                shrineGlowLight = GetComponentInChildren<Light>();
            }

            ApplyRuneVisuals(immediate: true);
        }

        private void OnEnable()
        {
            TrySubscribeGameManager();
        }

        private void Start()
        {
            TrySubscribeGameManager();
        }

        private void OnDisable()
        {
            if (_subscribedToGameManager && GameManager.Instance != null)
            {
                GameManager.Instance.OnRunStarted -= HandleRunStarted;
            }
            _subscribedToGameManager = false;
        }

        private void Update()
        {
            ApplyRuneVisuals(immediate: false);
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract)
                return;

            if (OnShrineInteractionRequested != null)
            {
                AudioManager.Instance?.PlayLoreOpen();
                OnShrineInteractionRequested.Invoke(this, interactor);
                return;
            }

            // Fallback safety when no UI listener is mounted in an isolated test scene.
            if (!_blessingClaimed)
            {
                TryClaimBlessing(KutBlessingType.BozkurtKeskinligi, interactor);
            }
        }

        /// <summary>
        /// Claims 1 of the 3 Kut Blessings (locks the Kut choice slot for this run while keeping fang exchange open).
        /// </summary>
        public bool TryClaimBlessing(KutBlessingType blessing, GameObject interactor)
        {
            if (_blessingClaimed || blessing == KutBlessingType.None)
                return false;

            PlayerCombat combat = ResolvePlayerComponent<PlayerCombat>(interactor);
            _blessingClaimed = true;
            _claimedBlessing = blessing;

            if (combat != null)
            {
                combat.ApplyKutBlessing(blessing);
            }
            else if (blessing == KutBlessingType.BozkurtKeskinligi)
            {
                GameManager.Instance?.GrantKutBlessing(damageMultiplier > 0f ? damageMultiplier : KutBlessingCatalog.BozkurtDamageMultiplier);
            }

            KutBlessingDefinition def = KutBlessingCatalog.GetBlessing(blessing);
            string toast = !string.IsNullOrEmpty(def.ToastMessage) ? def.ToastMessage : blessingToast;

            PlayShrineCelebration(shakeIntensity: 0.16f, shakeDuration: 0.14f);
            GameManager.Instance?.ShowToast(toast);
            OnShrineStateChanged?.Invoke(this);
            SaveManager.Instance?.SaveGame(showToast: false);
            return true;
        }

        /// <summary>
        /// Repeatable Çakal Dişi exchange for potions, max health + heal, or stacking sword damage.
        /// </summary>
        public bool TryExchangeFangs(FangExchangeType exchangeType, GameObject interactor, out string feedbackMessage)
        {
            feedbackMessage = string.Empty;

            PlayerInventory inventory = ResolvePlayerComponent<PlayerInventory>(interactor);
            if (inventory == null)
            {
                feedbackMessage = LocalizationService.Pick("Çanta bulunamadı!", "Satchel not found!");
                return false;
            }

            FangExchangeDefinition def = KutBlessingCatalog.GetExchange(exchangeType);
            if (!inventory.HasFangs(def.FangCost))
            {
                feedbackMessage = LocalizationService.Pick(
                    $"Yetersiz Çakal Dişi ({inventory.FangCount}/{def.FangCost})",
                    $"Not enough Jackal Fangs ({inventory.FangCount}/{def.FangCost})");
                GameManager.Instance?.ShowToast(feedbackMessage);
                return false;
            }

            switch (exchangeType)
            {
                case FangExchangeType.HealingPotion:
                    if (!inventory.TryExchangeFangsForPotion(def.FangCost, 1))
                    {
                        feedbackMessage = LocalizationService.Pick("İksir takası tamamlanamadı.", "Potion exchange failed.");
                        return false;
                    }
                    feedbackMessage = LocalizationService.Pick(
                        $"{def.FangCost} Çakal Dişi takas edildi → +1 Şifa İksiri!",
                        $"Exchanged {def.FangCost} Jackal Fangs → +1 Healing Potion!");
                    break;

                case FangExchangeType.MaxHealthAndHeal:
                    HealthComponent health = ResolvePlayerComponent<HealthComponent>(interactor);
                    if (health == null || health.IsDead)
                    {
                        feedbackMessage = LocalizationService.Pick("Can bileşeni bulunamadı!", "Health component not found!");
                        return false;
                    }

                    if (!inventory.TrySpendFangs(def.FangCost))
                        return false;

                    int newMax = health.MaxHealth + KutBlessingCatalog.MaxHealthExchangeBonus;
                    health.ResetHealth(newMax);
                    feedbackMessage = LocalizationService.Pick(
                        $"{def.FangCost} Çakal Dişi takas edildi → +{KutBlessingCatalog.MaxHealthExchangeBonus} Maks. Can & Tam Şifa!",
                        $"Exchanged {def.FangCost} Jackal Fangs → +{KutBlessingCatalog.MaxHealthExchangeBonus} Max HP & Full Heal!");
                    break;

                case FangExchangeType.SwordDamageBoost:
                    PlayerCombat combat = ResolvePlayerComponent<PlayerCombat>(interactor);
                    if (!inventory.TrySpendFangs(def.FangCost))
                        return false;

                    if (combat != null)
                    {
                        combat.ApplyFangDamageUpgrade(KutBlessingCatalog.DamageExchangeMultiplier);
                    }
                    else
                    {
                        GameManager.Instance?.GrantKutBlessing(KutBlessingCatalog.DamageExchangeMultiplier);
                    }

                    feedbackMessage = LocalizationService.Pick(
                        $"{def.FangCost} Çakal Dişi takas edildi → +%15 Kılıç Hasarı!",
                        $"Exchanged {def.FangCost} Jackal Fangs → +15% Sword Damage!");
                    break;

                default:
                    return false;
            }

            PlayShrineCelebration(shakeIntensity: 0.10f, shakeDuration: 0.10f);
            GameManager.Instance?.ShowToast(feedbackMessage);
            OnShrineStateChanged?.Invoke(this);
            SaveManager.Instance?.SaveGame(showToast: false);
            return true;
        }

        /// <summary>
        /// Silently restores a claimed Kut blessing visual state when loading a JSON save.
        /// </summary>
        public void RestoreClaimedSilent(KutBlessingType blessing)
        {
            if (blessing == KutBlessingType.None)
                return;

            _blessingClaimed = true;
            _claimedBlessing = blessing;
            ApplyRuneVisuals(immediate: true);
            OnShrineStateChanged?.Invoke(this);
        }

        /// <summary>
        /// Resets shrine blessing state cleanly when starting a fresh run.
        /// </summary>
        public void ResetShrineState()
        {
            _blessingClaimed = false;
            _claimedBlessing = KutBlessingType.None;
            ApplyRuneVisuals(immediate: true);
            OnShrineStateChanged?.Invoke(this);
        }

        private void PlayShrineCelebration(float shakeIntensity, float shakeDuration)
        {
            AudioManager.Instance?.PlayShrineBlessing();
            CameraFollow3D.Instance?.Shake(shakeIntensity, shakeDuration);

            if (blessingParticles != null)
            {
                blessingParticles.Play();
            }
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
            ResetShrineState();
        }

        private static T ResolvePlayerComponent<T>(GameObject interactor) where T : Component
        {
            if (interactor != null)
            {
                T found = interactor.GetComponent<T>();
                if (found == null)
                    found = interactor.GetComponentInParent<T>();
                if (found != null)
                    return found;
            }

            if (GameManager.Instance != null && GameManager.Instance.PlayerTransform != null)
            {
                T fromGm = GameManager.Instance.PlayerTransform.GetComponent<T>();
                if (fromGm != null)
                    return fromGm;
            }

            return FindFirstObjectByType<T>();
        }

        private void ApplyRuneVisuals(bool immediate)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 2.4f + _phaseOffset);
            Color targetColor = _blessingClaimed ? spentRuneColor : activeRuneColor;
            float targetIntensity = _blessingClaimed
                ? Mathf.Lerp(spentGlowIntensity * 0.78f, spentGlowIntensity * 1.15f, pulse)
                : Mathf.Lerp(activeGlowMin, activeGlowMax, pulse);

            if (shrineGlowLight != null)
            {
                shrineGlowLight.color = immediate
                    ? targetColor
                    : Color.Lerp(shrineGlowLight.color, targetColor, Time.deltaTime * 4f);
                shrineGlowLight.intensity = immediate
                    ? targetIntensity
                    : Mathf.Lerp(shrineGlowLight.intensity, targetIntensity, Time.deltaTime * 4f);
            }

            if (runeRenderer != null)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                runeRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, targetColor);
                _mpb.SetColor(ColorId, targetColor);
                _mpb.SetColor(EmissionColorId, targetColor * (_blessingClaimed ? 0.35f : 0.9f));
                runeRenderer.SetPropertyBlock(_mpb);
            }
        }
    }
}
