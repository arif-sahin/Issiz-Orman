using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using IssizOrman.Player;
using IssizOrman.World;

namespace IssizOrman.UI
{
    public class ForestUIManager : MonoBehaviour
    {
        [Header("Core & Player References (Auto-Resolved if Empty)")]
        [SerializeField] private GameManager gameManager;
        [SerializeField] private HealthComponent playerHealth;
        [SerializeField] private PlayerController playerController;
        [SerializeField] private PlayerCombat playerCombat;
        [SerializeField] private PlayerInteractor playerInteractor;
        [SerializeField] private PlayerInventory playerInventory;
        [SerializeField] private PixelateToggle pixelateToggle;

        [Header("Panels")]
        [SerializeField] private GameObject mainMenuPanel;
        [SerializeField] private GameObject hudPanel;
        [SerializeField] private GameObject loreModalPanel;
        [SerializeField] private GameObject inventoryPanel;
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private GameObject endScreenPanel;

        [Header("Main Menu")]
        [SerializeField] private Button startButton;
        [SerializeField] private Button quitButton;

        [Header("HUD")]
        [SerializeField] private Slider hpSlider;
        [SerializeField] private Text hpText;
        [SerializeField] private Slider dashSlider;
        [SerializeField] private Text potionCountText;
        [SerializeField] private Text fangCountText;
        [SerializeField] private Text loreProgressText;
        [SerializeField] private Text objectiveText;
        [SerializeField] private GameObject interactPromptRoot;
        [SerializeField] private Text interactPromptText;
        [SerializeField] private Text toastText;
        [SerializeField] private Text pixelModeBadgeText;

        [Header("HUD Belt Slots & Icons (Optional)")]
        [SerializeField] private Image potionSlotIcon;
        [SerializeField] private Image fangSlotIcon;
        [SerializeField] private Image relicSlotIcon;
        [SerializeField] private Text relicBadgeText;
        [SerializeField] private CanvasGroup potionSlotGroup;
        [SerializeField] private CanvasGroup relicSlotGroup;

        [Header("Lore Modal")]
        [SerializeField] private Text loreTitleText;
        [SerializeField] private Text loreBodyText;
        [SerializeField] private Button loreCloseButton;
        [SerializeField] private Image loreRunestoneIcon;

        [Header("Inventory ([Tab])")]
        [SerializeField] private Text inventoryListText;
        [SerializeField] private Button usePotionButton;
        [SerializeField] private Button inventoryCloseButton;
        [SerializeField] private Image invPotionIcon;
        [SerializeField] private Text invPotionCountText;
        [SerializeField] private Image invFangIcon;
        [SerializeField] private Text invFangCountText;
        [SerializeField] private Image invRelicIcon;
        [SerializeField] private Text invRelicStatusText;

        [Header("Pause ([Esc])")]
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button togglePixelButton;
        [SerializeField] private Button pauseRestartButton;
        [SerializeField] private Button pauseMenuButton;

        [Header("Audio Toggle (Main Menu / Pause - Optional)")]
        [SerializeField] private Button muteAudioButton;
        [SerializeField] private Text muteAudioLabel;
        [SerializeField] private Button pauseMuteAudioButton;
        [SerializeField] private Text pauseMuteAudioLabel;

        [Header("End Screen (Victory / Defeat)")]
        [SerializeField] private Text endTitleText;
        [SerializeField] private Text endSubtitleText;
        [SerializeField] private Text endStatsText;
        [SerializeField] private Button endRestartButton;
        [SerializeField] private Button endMenuButton;
        [SerializeField] private Image endEmblemIcon;
        [SerializeField] private Sprite victoryEmblemSprite;
        [SerializeField] private Sprite defeatEmblemSprite;

        [Header("Optional Orhun Shrine / Skill Overrides (Auto-Harvested if Empty)")]
        [SerializeField] private Font displayFontOverride;
        [SerializeField] private Font bodyBoldFontOverride;
        [SerializeField] private Font bodyRegularFontOverride;
        [SerializeField] private Sprite stonePanelSpriteOverride;
        [SerializeField] private Sprite primaryButtonSpriteOverride;
        [SerializeField] private Sprite ironButtonSpriteOverride;
        [SerializeField] private Sprite slotFrameSpriteOverride;
        [SerializeField] private Sprite keycapSpriteOverride;
        [SerializeField] private Sprite dividerSpriteOverride;
        [SerializeField] private Sprite skillIconSpriteOverride;
        [SerializeField] private Sprite dashIconSpriteOverride;
        [SerializeField] private Sprite healthIconSpriteOverride;

        [Header("HUD Polish")]
        [SerializeField] private bool showPixelModeBadgeInHud = false;
        [SerializeField] private bool compactGameplayHud = false;

        [Header("Toast Settings")]
        [SerializeField] private float toastHoldDuration = 2.6f;
        [SerializeField] private float toastFadeDuration = 0.55f;

        private bool _subscribedGameManager;
        private bool _subscribedHealth;
        private bool _subscribedController;
        private bool _subscribedCombat;
        private bool _subscribedInteractor;
        private bool _subscribedInventory;
        private bool _subscribedPixelToggle;
        private bool _subscribedAudio;
        private bool _subscribedShrineEvents;
        private AudioManager _boundAudioManager;

        private float _toastTimer;
        private Color _toastBaseColor = new Color(0.96f, 0.88f, 0.65f, 1f);
        private bool _toastActive;

        // Harvested Orhun theme assets
        private Font _fontDisplayBold;
        private Font _fontBodyBold;
        private Font _fontBodyRegular;
        private Sprite _spStonePanel;
        private Sprite _spBtnPrimary;
        private Sprite _spBtnIron;
        private Sprite _spSlotFrame;
        private Sprite _spKeycap;
        private Sprite _spDivider;
        private Sprite _spIconRunestone;
        private Sprite _spIconFang;
        private Sprite _spIconPotion;
        private Sprite _spIconHealth;
        private Sprite _spIconDash;
        private Sprite _spIconRelic;
        private Sprite _spSolidFill;
        private RuneDecodeOverlay _runeDecodeOverlay;

        public RuneDecodeOverlay RuneOverlay => _runeDecodeOverlay;

        // Runtime-built HUD Active Skill Slot (Kut Darbesi)
        private GameObject _skillHudRoot;
        private Image _skillHudIcon;
        private Image _skillHudReadyGlow;
        private Image _skillHudCooldownOverlay;
        private Text _skillHudCooldownText;
        private bool _skillHudReady = true;

        // Runtime-built Kut Blessing Shrine Modal (3 choices + repeatable Çakal Dişi Takası)
        private struct BlessingCardWidgets
        {
            public KutBlessingType Type;
            public CanvasGroup Group;
            public Image FrameImage;
            public Image IconImage;
            public Button ActionButton;
            public Image ButtonImage;
            public Text ButtonLabel;
        }

        private struct ExchangeCardWidgets
        {
            public FangExchangeType Type;
            public CanvasGroup Group;
            public Button Button;
            public Text CostText;
        }

        private GameObject _kutShrineModalPanel;
        private Text _shrineSubtitleText;
        private Text _shrineFangCountText;
        private Button _shrineCloseButton;
        private readonly List<BlessingCardWidgets> _blessingCards = new List<BlessingCardWidgets>(3);
        private readonly List<ExchangeCardWidgets> _exchangeCards = new List<ExchangeCardWidgets>(3);

        private KutBlessingShrine _activeShrine;
        private GameObject _activeShrineInteractor;
        private bool _isKutShrineModalOpen;

        public bool IsKutShrineModalOpen => _isKutShrineModalOpen;

        private static readonly Color VictoryTitleColor = new Color(0.851f, 0.608f, 0.263f, 1f); // #D99B43
        private static readonly Color DefeatTitleColor = new Color(0.788f, 0.231f, 0.196f, 1f);  // #C93B32
        private static readonly Color DefaultRuneColor = new Color(0.310f, 0.659f, 0.627f, 1f);  // #4FA8A0
        private static readonly Color BoneTextColor = new Color(0.918f, 0.878f, 0.800f, 1f);     // #EAE0CC
        private static readonly Color MutedTextColor = new Color(0.659f, 0.612f, 0.537f, 1f);    // #A89C89
        private static readonly Color ObsidianCardTint = new Color(0.14f, 0.125f, 0.115f, 0.96f);
        private static readonly Color SelectedCardTint = new Color(0.16f, 0.24f, 0.23f, 0.98f);
        private static readonly Color ScrimModalColor = new Color(0.027f, 0.024f, 0.020f, 0.78f);
        private static readonly Color ActiveSlotColor = Color.white;
        private static readonly Color DimSlotColor = new Color(0.75f, 0.72f, 0.68f, 0.42f);
        private static readonly Color DimRelicColor = new Color(0.62f, 0.66f, 0.68f, 0.28f);
        private static readonly Color ActiveRelicTextColor = new Color(0.851f, 0.608f, 0.263f, 1f);
        private static readonly Color MutedRelicTextColor = new Color(0.659f, 0.612f, 0.537f, 1f);
        private static readonly Color UnaffordableCostColor = new Color(0.78f, 0.34f, 0.30f, 0.95f);

        private void Awake()
        {
            EnsureTurkishSafeFonts();
            ApplyCompactHudLayout();
            ResolveReferences();
            ResolveOrhunThemeAssets();
            EnsureRuneDecodeOverlay();
            BuildActiveSkillHudSlot();
            BuildKutShrineModal();
            BindButtons();

            if (pixelModeBadgeText != null)
            {
                pixelModeBadgeText.gameObject.SetActive(showPixelModeBadgeInHud);
                if (!showPixelModeBadgeInHud)
                {
                    pixelModeBadgeText.text = string.Empty;
                }
            }

            if (toastText != null)
            {
                _toastBaseColor = toastText.color;
                toastText.text = string.Empty;
                toastText.gameObject.SetActive(false);
                if (toastText.GetComponent<Shadow>() == null)
                {
                    Shadow shadow = toastText.gameObject.AddComponent<Shadow>();
                    shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
                    shadow.effectDistance = new Vector2(1.5f, -1.5f);
                }
            }

            if (interactPromptRoot != null)
            {
                interactPromptRoot.SetActive(false);
            }

            if (dashSlider != null)
            {
                dashSlider.minValue = 0f;
                dashSlider.maxValue = 1f;
                dashSlider.value = 1f;
            }
        }

        private void Start()
        {
            ResolveReferences();
            SubscribeEvents();
            RefreshAllUI();
        }

        private void Update()
        {
            UpdateToastFade();
            UpdateActiveSkillHudGlow();

            // Fallback Escape handling when PlayerController is absent in isolated test scenes.
            if (_isKutShrineModalOpen && playerController == null)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.escapeKey.wasPressedThisFrame)
                {
                    CloseKutShrineModal();
                }
            }
        }

        private void OnDestroy()
        {
            if (_isKutShrineModalOpen)
            {
                CloseKutShrineModal(restoreTimeScale: false);
            }

            UnsubscribeEvents();
            UnbindButtons();
        }

        // =====================================================================
        // Reference Resolution & Subscriptions
        // =====================================================================

        private void ResolveReferences()
        {
            if (gameManager == null)
            {
                gameManager = GameManager.Instance != null
                    ? GameManager.Instance
                    : FindFirstObjectByType<GameManager>();
            }

            if (playerController == null)
            {
                playerController = FindFirstObjectByType<PlayerController>();
            }

            if (playerCombat == null)
            {
                playerCombat = playerController != null
                    ? playerController.GetComponent<PlayerCombat>()
                    : null;
                if (playerCombat == null)
                {
                    playerCombat = FindFirstObjectByType<PlayerCombat>();
                }
            }

            if (playerInteractor == null)
            {
                playerInteractor = playerController != null
                    ? playerController.GetComponent<PlayerInteractor>()
                    : null;
                if (playerInteractor == null)
                {
                    playerInteractor = FindFirstObjectByType<PlayerInteractor>();
                }
            }

            if (playerInventory == null)
            {
                playerInventory = playerController != null
                    ? playerController.GetComponent<PlayerInventory>()
                    : null;
                if (playerInventory == null)
                {
                    playerInventory = FindFirstObjectByType<PlayerInventory>();
                }
            }

            if (playerHealth == null)
            {
                if (playerController != null)
                {
                    playerHealth = playerController.GetComponent<HealthComponent>();
                }
                else if (gameManager != null && gameManager.PlayerTransform != null)
                {
                    playerHealth = gameManager.PlayerTransform.GetComponent<HealthComponent>();
                }
            }

            if (pixelateToggle == null)
            {
                pixelateToggle = PixelateToggle.Instance != null
                    ? PixelateToggle.Instance
                    : FindFirstObjectByType<PixelateToggle>();
            }
        }

        private void EnsureRuneDecodeOverlay()
        {
            _runeDecodeOverlay = GetComponent<RuneDecodeOverlay>();
            if (_runeDecodeOverlay == null)
            {
                _runeDecodeOverlay = gameObject.AddComponent<RuneDecodeOverlay>();
            }

            Sprite loreTablet = FindSpriteInHierarchy(loreModalPanel != null ? loreModalPanel : gameObject, "ui_frame_lore_tablet");
            _runeDecodeOverlay.ProvideThemeSprites(
                _spStonePanel,
                PickValid(loreTablet, _spStonePanel),
                _spBtnIron,
                _spDivider,
                _spIconRunestone);
        }

        private void SubscribeEvents()
        {
            if (gameManager != null && !_subscribedGameManager)
            {
                gameManager.OnGameStateChanged += HandleGameStateChanged;
                gameManager.OnRunStarted += HandleRunStarted;
                gameManager.OnLoreOpened += HandleLoreOpened;
                gameManager.OnMemoryAwakeningTriggered += HandleMemoryAwakeningTriggered;
                gameManager.OnLoreProgressChanged += HandleLoreProgressChanged;
                gameManager.OnObjectiveChanged += HandleObjectiveChanged;
                gameManager.OnToastMessage += HandleToastMessage;
                gameManager.OnRunEnded += HandleRunEnded;
                _subscribedGameManager = true;
            }

            if (playerHealth != null && !_subscribedHealth)
            {
                playerHealth.OnHealthChanged += HandleHealthChanged;
                _subscribedHealth = true;
            }

            if (playerController != null && !_subscribedController)
            {
                playerController.OnDashCooldownChanged += HandleDashCooldownChanged;
                _subscribedController = true;
            }

            if (playerCombat != null && !_subscribedCombat)
            {
                playerCombat.OnActiveSkillUnlockedChanged += HandleActiveSkillUnlockedChanged;
                playerCombat.OnActiveSkillCooldownChanged += HandleActiveSkillCooldownChanged;
                playerCombat.OnKutBlessingChanged += HandleKutBlessingChanged;
                _subscribedCombat = true;
            }

            if (playerInteractor != null && !_subscribedInteractor)
            {
                playerInteractor.OnTargetChanged += HandleInteractTargetChanged;
                _subscribedInteractor = true;
            }

            if (playerInventory != null && !_subscribedInventory)
            {
                playerInventory.OnInventoryChanged += HandleInventoryChanged;
                _subscribedInventory = true;
            }

            if (pixelateToggle != null && !_subscribedPixelToggle)
            {
                pixelateToggle.OnPixelModeChanged += HandlePixelModeChanged;
                _subscribedPixelToggle = true;
            }

            if (!_subscribedAudio)
            {
                _boundAudioManager = AudioManager.Instance != null
                    ? AudioManager.Instance
                    : FindFirstObjectByType<AudioManager>();
                if (_boundAudioManager != null)
                {
                    _boundAudioManager.OnMuteChanged += HandleAudioMuteChanged;
                    _subscribedAudio = true;
                }
            }

            if (!_subscribedShrineEvents)
            {
                KutBlessingShrine.OnShrineInteractionRequested += HandleShrineInteractionRequested;
                KutBlessingShrine.OnShrineStateChanged += HandleShrineStateChanged;
                _subscribedShrineEvents = true;
            }
        }

        private void UnsubscribeEvents()
        {
            if (gameManager != null && _subscribedGameManager)
            {
                gameManager.OnGameStateChanged -= HandleGameStateChanged;
                gameManager.OnRunStarted -= HandleRunStarted;
                gameManager.OnLoreOpened -= HandleLoreOpened;
                gameManager.OnMemoryAwakeningTriggered -= HandleMemoryAwakeningTriggered;
                gameManager.OnLoreProgressChanged -= HandleLoreProgressChanged;
                gameManager.OnObjectiveChanged -= HandleObjectiveChanged;
                gameManager.OnToastMessage -= HandleToastMessage;
                gameManager.OnRunEnded -= HandleRunEnded;
                _subscribedGameManager = false;
            }

            if (playerHealth != null && _subscribedHealth)
            {
                playerHealth.OnHealthChanged -= HandleHealthChanged;
                _subscribedHealth = false;
            }

            if (playerController != null && _subscribedController)
            {
                playerController.OnDashCooldownChanged -= HandleDashCooldownChanged;
                _subscribedController = false;
            }

            if (playerCombat != null && _subscribedCombat)
            {
                playerCombat.OnActiveSkillUnlockedChanged -= HandleActiveSkillUnlockedChanged;
                playerCombat.OnActiveSkillCooldownChanged -= HandleActiveSkillCooldownChanged;
                playerCombat.OnKutBlessingChanged -= HandleKutBlessingChanged;
                _subscribedCombat = false;
            }

            if (playerInteractor != null && _subscribedInteractor)
            {
                playerInteractor.OnTargetChanged -= HandleInteractTargetChanged;
                _subscribedInteractor = false;
            }

            if (playerInventory != null && _subscribedInventory)
            {
                playerInventory.OnInventoryChanged -= HandleInventoryChanged;
                _subscribedInventory = false;
            }

            if (pixelateToggle != null && _subscribedPixelToggle)
            {
                pixelateToggle.OnPixelModeChanged -= HandlePixelModeChanged;
                _subscribedPixelToggle = false;
            }

            if (_boundAudioManager != null && _subscribedAudio)
            {
                _boundAudioManager.OnMuteChanged -= HandleAudioMuteChanged;
                _boundAudioManager = null;
                _subscribedAudio = false;
            }

            if (_subscribedShrineEvents)
            {
                KutBlessingShrine.OnShrineInteractionRequested -= HandleShrineInteractionRequested;
                KutBlessingShrine.OnShrineStateChanged -= HandleShrineStateChanged;
                _subscribedShrineEvents = false;
            }
        }

        private void BindButtons()
        {
            if (startButton != null) startButton.onClick.AddListener(OnStartClicked);
            if (quitButton != null) quitButton.onClick.AddListener(OnQuitClicked);
            if (loreCloseButton != null) loreCloseButton.onClick.AddListener(OnLoreCloseClicked);
            if (usePotionButton != null) usePotionButton.onClick.AddListener(OnUsePotionClicked);
            if (inventoryCloseButton != null) inventoryCloseButton.onClick.AddListener(OnInventoryCloseClicked);
            if (resumeButton != null) resumeButton.onClick.AddListener(OnResumeClicked);
            if (togglePixelButton != null) togglePixelButton.onClick.AddListener(OnTogglePixelClicked);
            if (pauseRestartButton != null) pauseRestartButton.onClick.AddListener(OnRestartClicked);
            if (pauseMenuButton != null) pauseMenuButton.onClick.AddListener(OnReturnToMenuClicked);
            if (endRestartButton != null) endRestartButton.onClick.AddListener(OnRestartClicked);
            if (endMenuButton != null) endMenuButton.onClick.AddListener(OnReturnToMenuClicked);
            if (muteAudioButton != null) muteAudioButton.onClick.AddListener(OnMuteAudioClicked);
            if (pauseMuteAudioButton != null) pauseMuteAudioButton.onClick.AddListener(OnMuteAudioClicked);
            if (_shrineCloseButton != null) _shrineCloseButton.onClick.AddListener(OnShrineCloseClicked);
        }

        private void UnbindButtons()
        {
            if (startButton != null) startButton.onClick.RemoveListener(OnStartClicked);
            if (quitButton != null) quitButton.onClick.RemoveListener(OnQuitClicked);
            if (loreCloseButton != null) loreCloseButton.onClick.RemoveListener(OnLoreCloseClicked);
            if (usePotionButton != null) usePotionButton.onClick.RemoveListener(OnUsePotionClicked);
            if (inventoryCloseButton != null) inventoryCloseButton.onClick.RemoveListener(OnInventoryCloseClicked);
            if (resumeButton != null) resumeButton.onClick.RemoveListener(OnResumeClicked);
            if (togglePixelButton != null) togglePixelButton.onClick.RemoveListener(OnTogglePixelClicked);
            if (pauseRestartButton != null) pauseRestartButton.onClick.RemoveListener(OnRestartClicked);
            if (pauseMenuButton != null) pauseMenuButton.onClick.RemoveListener(OnReturnToMenuClicked);
            if (endRestartButton != null) endRestartButton.onClick.RemoveListener(OnRestartClicked);
            if (endMenuButton != null) endMenuButton.onClick.RemoveListener(OnReturnToMenuClicked);
            if (muteAudioButton != null) muteAudioButton.onClick.RemoveListener(OnMuteAudioClicked);
            if (pauseMuteAudioButton != null) pauseMuteAudioButton.onClick.RemoveListener(OnMuteAudioClicked);
            if (_shrineCloseButton != null) _shrineCloseButton.onClick.RemoveListener(OnShrineCloseClicked);

            for (int i = 0; i < _blessingCards.Count; i++)
            {
                if (_blessingCards[i].ActionButton != null)
                    _blessingCards[i].ActionButton.onClick.RemoveAllListeners();
            }

            for (int i = 0; i < _exchangeCards.Count; i++)
            {
                if (_exchangeCards[i].Button != null)
                    _exchangeCards[i].Button.onClick.RemoveAllListeners();
            }
        }

        private void EnsureTurkishSafeFonts()
        {
            Font legacyFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (legacyFont == null)
            {
                return;
            }

            Text[] allTexts = GetComponentsInChildren<Text>(true);
            for (int i = 0; i < allTexts.Length; i++)
            {
                if (allTexts[i] != null && allTexts[i].font == null)
                {
                    allTexts[i].font = legacyFont;
                }
            }
        }

        private void ApplyCompactHudLayout()
        {
            if (!compactGameplayHud)
            {
                return;
            }

            if (hpSlider != null && hpSlider.transform.parent is RectTransform vitalsRect
                && vitalsRect.name == "VitalsBox")
            {
                vitalsRect.localScale = new Vector3(0.84f, 0.84f, 1f);
                vitalsRect.anchoredPosition = new Vector2(182f, -76f);
            }

            if (objectiveText != null && objectiveText.transform.parent is RectTransform objRect
                && objRect.name == "ObjectiveBox")
            {
                if (!showPixelModeBadgeInHud)
                {
                    objRect.sizeDelta = new Vector2(objRect.sizeDelta.x, 88f);
                    if (objectiveText.rectTransform != null)
                    {
                        objectiveText.rectTransform.anchoredPosition = new Vector2(
                            objectiveText.rectTransform.anchoredPosition.x, -26f);
                    }

                    if (loreProgressText != null && loreProgressText.rectTransform != null)
                    {
                        loreProgressText.rectTransform.anchoredPosition = new Vector2(
                            loreProgressText.rectTransform.anchoredPosition.x, -18f);
                    }
                }

                objRect.localScale = new Vector3(0.86f, 0.86f, 1f);
                objRect.anchoredPosition = new Vector2(-232f, -58f);
            }

            if (potionCountText != null && potionCountText.transform.parent is RectTransform quickBarRect
                && quickBarRect.name == "QuickBar")
            {
                quickBarRect.localScale = new Vector3(0.82f, 0.82f, 1f);
                quickBarRect.anchoredPosition = new Vector2(0f, 52f);
            }

            if (interactPromptRoot != null && interactPromptRoot.transform is RectTransform promptRect)
            {
                promptRect.localScale = new Vector3(0.86f, 0.86f, 1f);
                promptRect.anchoredPosition = new Vector2(0f, 126f);
            }

            if (toastText != null && toastText.rectTransform != null)
            {
                toastText.rectTransform.anchoredPosition = new Vector2(0f, -110f);
            }
        }

        // =====================================================================
        // Orhun / Yenisey Theme Harvesting & Runtime Panel Construction
        // =====================================================================

        private static T PickValid<T>(params T[] candidates) where T : UnityEngine.Object
        {
            if (candidates == null)
                return null;

            for (int i = 0; i < candidates.Length; i++)
            {
                if (candidates[i] != null)
                    return candidates[i];
            }

            return null;
        }

        private void ResolveOrhunThemeAssets()
        {
            Font fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _fontDisplayBold = PickValid(
                displayFontOverride,
                loreTitleText != null ? loreTitleText.font : null,
                endTitleText != null ? endTitleText.font : null,
                startButton != null && startButton.GetComponentInChildren<Text>(true) != null
                    ? startButton.GetComponentInChildren<Text>(true).font
                    : null,
                fallback);

            _fontBodyBold = PickValid(
                bodyBoldFontOverride,
                hpText != null ? hpText.font : null,
                objectiveText != null ? objectiveText.font : null,
                potionCountText != null ? potionCountText.font : null,
                _fontDisplayBold);

            _fontBodyRegular = PickValid(
                bodyRegularFontOverride,
                loreBodyText != null ? loreBodyText.font : null,
                inventoryListText != null ? inventoryListText.font : null,
                _fontBodyBold);

            _spStonePanel = PickValid(
                stonePanelSpriteOverride,
                FindSpriteInHierarchy(pausePanel, "ui_frame_stone_panel"),
                FindSpriteInHierarchy(inventoryPanel, "ui_frame_stone_panel"),
                FindSpriteInHierarchy(loreModalPanel, "ui_frame_lore_tablet"),
                FindFirstSlicedSprite(loreModalPanel));

            _spBtnPrimary = PickValid(
                primaryButtonSpriteOverride,
                startButton != null && startButton.image != null ? startButton.image.sprite : null);

            _spBtnIron = PickValid(
                ironButtonSpriteOverride,
                loreCloseButton != null && loreCloseButton.image != null ? loreCloseButton.image.sprite : null,
                resumeButton != null && resumeButton.image != null ? resumeButton.image.sprite : null,
                _spBtnPrimary);

            _spSlotFrame = PickValid(
                slotFrameSpriteOverride,
                potionSlotIcon != null && potionSlotIcon.transform.parent != null &&
                potionSlotIcon.transform.parent.GetComponent<Image>() != null
                    ? potionSlotIcon.transform.parent.GetComponent<Image>().sprite
                    : null,
                _spStonePanel);

            _spKeycap = PickValid(
                keycapSpriteOverride,
                FindSpriteByChildName(hudPanel, "KeycapQ"));

            _spDivider = PickValid(
                dividerSpriteOverride,
                FindSpriteByChildName(loreModalPanel, "LoreDivider"),
                FindSpriteByChildName(mainMenuPanel, "TitleDivider"));

            _spIconRunestone = PickValid(
                skillIconSpriteOverride,
                loreRunestoneIcon != null ? loreRunestoneIcon.sprite : null,
                FindSpriteByChildName(hudPanel, "HudRunestoneIcon"));

            _spIconFang = PickValid(
                fangSlotIcon != null ? fangSlotIcon.sprite : null,
                invFangIcon != null ? invFangIcon.sprite : null);

            _spIconPotion = PickValid(
                potionSlotIcon != null ? potionSlotIcon.sprite : null,
                invPotionIcon != null ? invPotionIcon.sprite : null);

            _spIconHealth = PickValid(
                healthIconSpriteOverride,
                FindSpriteByChildName(hudPanel, "HealthCrestIcon"),
                defeatEmblemSprite);

            _spIconDash = PickValid(
                dashIconSpriteOverride,
                FindSpriteByChildName(hudPanel, "DashWingIcon"));

            _spIconRelic = PickValid(
                relicSlotIcon != null ? relicSlotIcon.sprite : null,
                invRelicIcon != null ? invRelicIcon.sprite : null,
                victoryEmblemSprite);

            _spSolidFill = CreateRuntimeWhiteSprite();
        }

        private void BuildActiveSkillHudSlot()
        {
            if (hudPanel == null || _skillHudRoot != null)
                return;

            // Sits neatly next to Bottom-Left Belt Slots (Potion x=117, Fang x=191, Relic x=265 -> Skill x=352).
            _skillHudRoot = CreateSlicedObject(
                hudPanel.transform,
                "KutSkillBeltSlot",
                _spSlotFrame,
                Color.white,
                new Vector2(0f, 0f),
                new Vector2(0f, 0f),
                new Vector2(68f, 68f),
                new Vector2(352f, 66f),
                raycastTarget: false
            );

            // Subtle turquoise ready border glow
            GameObject glowGo = CreateSlicedObject(
                _skillHudRoot.transform,
                "ReadyGlowFrame",
                _spSlotFrame != null ? _spSlotFrame : _spSolidFill,
                new Color(DefaultRuneColor.r, DefaultRuneColor.g, DefaultRuneColor.b, 0.34f),
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(74f, 74f),
                Vector2.zero,
                raycastTarget: false
            );
            _skillHudReadyGlow = glowGo.GetComponent<Image>();

            // Skill crest icon
            _skillHudIcon = CreateIconObject(
                _skillHudRoot.transform,
                "SkillIcon",
                _spIconRunestone != null ? _spIconRunestone : _spIconRelic,
                DefaultRuneColor,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(42f, 42f),
                Vector2.zero
            );

            // Radial 360 cooldown sweep overlay
            GameObject cdOverlayGo = new GameObject("CooldownOverlay");
            cdOverlayGo.transform.SetParent(_skillHudRoot.transform, false);
            RectTransform cdRt = cdOverlayGo.AddComponent<RectTransform>();
            cdRt.anchorMin = new Vector2(0.5f, 0.5f);
            cdRt.anchorMax = new Vector2(0.5f, 0.5f);
            cdRt.sizeDelta = new Vector2(58f, 58f);
            cdRt.anchoredPosition = Vector2.zero;
            _skillHudCooldownOverlay = cdOverlayGo.AddComponent<Image>();
            _skillHudCooldownOverlay.sprite = _spSolidFill;
            _skillHudCooldownOverlay.type = Image.Type.Filled;
            _skillHudCooldownOverlay.fillMethod = Image.FillMethod.Radial360;
            _skillHudCooldownOverlay.fillOrigin = (int)Image.Origin360.Top;
            _skillHudCooldownOverlay.fillClockwise = false;
            _skillHudCooldownOverlay.fillAmount = 0f;
            _skillHudCooldownOverlay.color = new Color(0.04f, 0.05f, 0.06f, 0.72f);
            _skillHudCooldownOverlay.raycastTarget = false;

            // Numeric seconds remaining
            _skillHudCooldownText = CreateTextObject(
                _skillHudRoot.transform,
                "CooldownText",
                string.Empty,
                _fontBodyBold,
                20,
                BoneTextColor,
                TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(60f, 30f),
                Vector2.zero,
                addShadow: true
            );

            // Keycap badge ("F") at top-left
            GameObject keycapGo = CreateSlicedObject(
                _skillHudRoot.transform,
                "KeycapF",
                _spKeycap,
                Color.white,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(22f, 22f),
                new Vector2(9f, -9f),
                raycastTarget: false
            );
            CreateTextObject(
                keycapGo.transform,
                "KeyFText",
                "F",
                _fontDisplayBold,
                12,
                VictoryTitleColor,
                TextAnchor.MiddleCenter,
                Vector2.zero,
                Vector2.one,
                Vector2.zero,
                Vector2.zero,
                addShadow: false
            );

            // Compact binding whisper beneath slot ("SAĞ TIK / F")
            CreateTextObject(
                _skillHudRoot.transform,
                "SkillKeyLabel",
                "SAĞ TIK / F",
                _fontBodyBold,
                12,
                VictoryTitleColor,
                TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(96f, 20f),
                new Vector2(0f, -15f),
                addShadow: true
            );

            _skillHudRoot.SetActive(false);
        }

        private void BuildKutShrineModal()
        {
            if (_kutShrineModalPanel != null)
                return;

            // Fullscreen obsidian scrim (blocks world clicks cleanly)
            _kutShrineModalPanel = new GameObject("KutShrineModalPanel");
            _kutShrineModalPanel.transform.SetParent(transform, false);
            RectTransform modalRt = _kutShrineModalPanel.AddComponent<RectTransform>();
            modalRt.anchorMin = Vector2.zero;
            modalRt.anchorMax = Vector2.one;
            modalRt.offsetMin = Vector2.zero;
            modalRt.offsetMax = Vector2.zero;
            Image scrimImg = _kutShrineModalPanel.AddComponent<Image>();
            scrimImg.color = ScrimModalColor;
            scrimImg.raycastTarget = true;

            // Carved-stone Orhun shrine frame
            GameObject cardRoot = CreateSlicedObject(
                _kutShrineModalPanel.transform,
                "KutShrineStoneFrame",
                _spStonePanel,
                Color.white,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(1090f, 676f),
                Vector2.zero,
                raycastTarget: true
            );

            // Header emblem + title + subtitle + Orhun divider
            CreateIconObject(
                cardRoot.transform,
                "ShrineEmblem",
                _spIconRunestone != null ? _spIconRunestone : _spIconRelic,
                VictoryTitleColor,
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(40f, 40f),
                new Vector2(0f, -38f)
            );

            CreateTextObject(
                cardRoot.transform,
                "ShrineTitle",
                "KUT SUNAĞI",
                _fontDisplayBold,
                32,
                VictoryTitleColor,
                TextAnchor.MiddleCenter,
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(640f, 42f),
                new Vector2(0f, -80f),
                addShadow: true
            );

            _shrineSubtitleText = CreateTextObject(
                cardRoot.transform,
                "ShrineSubtitle",
                "Koşun için bir Kut Lütfu seç veya Çakal Dişlerini takas et",
                _fontBodyRegular,
                18,
                BoneTextColor,
                TextAnchor.MiddleCenter,
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(880f, 28f),
                new Vector2(0f, -114f),
                addShadow: false
            );

            if (_spDivider != null)
            {
                CreateIconObject(
                    cardRoot.transform,
                    "HeaderDivider",
                    _spDivider,
                    Color.white,
                    new Vector2(0.5f, 1f),
                    new Vector2(0.5f, 1f),
                    new Vector2(540f, 18f),
                    new Vector2(0f, -138f)
                );
            }

            // Section 1: 3 Kut Blessing Cards (1-of-3 choice)
            KutBlessingType[] blessingOrder =
            {
                KutBlessingType.BozkurtKeskinligi,
                KutBlessingType.YelAdimi,
                KutBlessingType.KutDarbesi
            };

            Sprite[] blessingIcons =
            {
                _spIconRelic != null ? _spIconRelic : _spIconFang,
                _spIconDash != null ? _spIconDash : _spIconRunestone,
                _spIconRunestone != null ? _spIconRunestone : _spIconRelic
            };

            float[] cardOffsetsX = { -334f, 0f, 334f };
            _blessingCards.Clear();

            for (int i = 0; i < blessingOrder.Length; i++)
            {
                KutBlessingType type = blessingOrder[i];
                KutBlessingDefinition def = KutBlessingCatalog.GetBlessing(type);

                GameObject cardGo = CreateSlicedObject(
                    cardRoot.transform,
                    $"BlessingCard_{type}",
                    _spSlotFrame != null ? _spSlotFrame : _spStonePanel,
                    ObsidianCardTint,
                    new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f),
                    new Vector2(314f, 258f),
                    new Vector2(cardOffsetsX[i], 54f),
                    raycastTarget: true
                );

                CanvasGroup cg = cardGo.AddComponent<CanvasGroup>();
                Image frameImg = cardGo.GetComponent<Image>();

                Image iconImg = CreateIconObject(
                    cardGo.transform,
                    "CardIcon",
                    blessingIcons[i],
                    def.AccentColor,
                    new Vector2(0.5f, 1f),
                    new Vector2(0.5f, 1f),
                    new Vector2(44f, 44f),
                    new Vector2(0f, -36f)
                );

                CreateTextObject(
                    cardGo.transform,
                    "CardTitle",
                    def.Title,
                    _fontDisplayBold,
                    19,
                    def.AccentColor,
                    TextAnchor.MiddleCenter,
                    new Vector2(0.5f, 1f),
                    new Vector2(0.5f, 1f),
                    new Vector2(284f, 30f),
                    new Vector2(0f, -76f),
                    addShadow: true
                );

                CreateTextObject(
                    cardGo.transform,
                    "CardTag",
                    def.CategoryTag,
                    _fontBodyBold,
                    13,
                    MutedTextColor,
                    TextAnchor.MiddleCenter,
                    new Vector2(0.5f, 1f),
                    new Vector2(0.5f, 1f),
                    new Vector2(284f, 22f),
                    new Vector2(0f, -100f),
                    addShadow: false
                );

                Text descText = CreateTextObject(
                    cardGo.transform,
                    "CardDesc",
                    def.Description,
                    _fontBodyRegular,
                    16,
                    BoneTextColor,
                    TextAnchor.UpperCenter,
                    new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f),
                    new Vector2(276f, 84f),
                    new Vector2(0f, -24f),
                    addShadow: false
                );
                descText.lineSpacing = 1.18f;

                Button chooseBtn = CreateForgedButtonObject(
                    cardGo.transform,
                    $"Choose_{type}",
                    "LÜTFU SEÇ",
                    _fontDisplayBold,
                    16,
                    _spBtnPrimary != null ? _spBtnPrimary : _spBtnIron,
                    BoneTextColor,
                    new Vector2(0.5f, 0f),
                    new Vector2(0.5f, 0f),
                    new Vector2(218f, 44f),
                    new Vector2(0f, 32f),
                    out Text btnLabel
                );

                KutBlessingType capturedType = type;
                chooseBtn.onClick.AddListener(() => OnBlessingChoiceClicked(capturedType));

                _blessingCards.Add(new BlessingCardWidgets
                {
                    Type = type,
                    Group = cg,
                    FrameImage = frameImg,
                    IconImage = iconImg,
                    ActionButton = chooseBtn,
                    ButtonImage = chooseBtn.image,
                    ButtonLabel = btnLabel
                });
            }

            // Mid Divider separating Kut Blessing from Çakal Dişi Takası
            if (_spDivider != null)
            {
                CreateIconObject(
                    cardRoot.transform,
                    "MidDivider",
                    _spDivider,
                    Color.white,
                    new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f),
                    new Vector2(720f, 16f),
                    new Vector2(0f, -92f)
                );
            }

            // Section 2 Header: Çakal Dişi Takası + Live Fang Count
            CreateIconObject(
                cardRoot.transform,
                "ExchangeFangIcon",
                _spIconFang,
                Color.white,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(30f, 30f),
                new Vector2(-248f, -124f)
            );

            CreateTextObject(
                cardRoot.transform,
                "ExchangeHeader",
                "ÇAKAL DİŞİ TAKASI",
                _fontDisplayBold,
                21,
                VictoryTitleColor,
                TextAnchor.MiddleLeft,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(340f, 32f),
                new Vector2(-56f, -124f),
                addShadow: true
            );

            _shrineFangCountText = CreateTextObject(
                cardRoot.transform,
                "ShrineFangCount",
                "Mevcut Diş: 0",
                _fontBodyBold,
                20,
                BoneTextColor,
                TextAnchor.MiddleRight,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(260f, 32f),
                new Vector2(356f, -124f),
                addShadow: true
            );

            // Section 2: 3 Repeatable Çakal Dişi Exchange Buttons
            FangExchangeType[] exchangeOrder =
            {
                FangExchangeType.HealingPotion,
                FangExchangeType.MaxHealthAndHeal,
                FangExchangeType.SwordDamageBoost
            };

            Sprite[] exchangeIcons =
            {
                _spIconPotion != null ? _spIconPotion : _spIconFang,
                _spIconHealth != null ? _spIconHealth : _spIconRelic,
                _spIconRelic != null ? _spIconRelic : _spIconFang
            };

            _exchangeCards.Clear();
            for (int i = 0; i < exchangeOrder.Length; i++)
            {
                FangExchangeType exType = exchangeOrder[i];
                FangExchangeDefinition def = KutBlessingCatalog.GetExchange(exType);

                GameObject btnGo = CreateSlicedObject(
                    cardRoot.transform,
                    $"Exchange_{exType}",
                    _spBtnIron != null ? _spBtnIron : _spSlotFrame,
                    Color.white,
                    new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f),
                    new Vector2(314f, 94f),
                    new Vector2(cardOffsetsX[i], -196f),
                    raycastTarget: true
                );

                CanvasGroup cg = btnGo.AddComponent<CanvasGroup>();
                Button btn = btnGo.AddComponent<Button>();
                btn.targetGraphic = btnGo.GetComponent<Image>();
                ColorBlock cb = btn.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1f, 0.96f, 0.86f, 1f);
                cb.pressedColor = new Color(0.84f, 0.78f, 0.70f, 1f);
                cb.disabledColor = new Color(0.60f, 0.58f, 0.56f, 0.75f);
                btn.colors = cb;

                CreateIconObject(
                    btnGo.transform,
                    "ExchangeIcon",
                    exchangeIcons[i],
                    Color.white,
                    new Vector2(0f, 0.5f),
                    new Vector2(0f, 0.5f),
                    new Vector2(40f, 40f),
                    new Vector2(34f, 0f)
                );

                CreateTextObject(
                    btnGo.transform,
                    "ExchangeTitle",
                    def.Title,
                    _fontDisplayBold,
                    15,
                    BoneTextColor,
                    TextAnchor.MiddleLeft,
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f),
                    new Vector2(238f, 24f),
                    new Vector2(182f, -22f),
                    addShadow: true
                );

                Text costText = CreateTextObject(
                    btnGo.transform,
                    "ExchangeCost",
                    $"{def.FangCost} Çakal Dişi",
                    _fontBodyBold,
                    15,
                    VictoryTitleColor,
                    TextAnchor.MiddleLeft,
                    new Vector2(0f, 0.5f),
                    new Vector2(0f, 0.5f),
                    new Vector2(238f, 22f),
                    new Vector2(182f, -2f),
                    addShadow: false
                );

                CreateTextObject(
                    btnGo.transform,
                    "ExchangeSummary",
                    def.EffectSummary,
                    _fontBodyRegular,
                    13,
                    MutedTextColor,
                    TextAnchor.MiddleLeft,
                    new Vector2(0f, 0f),
                    new Vector2(0f, 0f),
                    new Vector2(238f, 26f),
                    new Vector2(182f, 20f),
                    addShadow: false
                );

                FangExchangeType capturedEx = exType;
                btn.onClick.AddListener(() => OnFangExchangeClicked(capturedEx));

                _exchangeCards.Add(new ExchangeCardWidgets
                {
                    Type = exType,
                    Group = cg,
                    Button = btn,
                    CostText = costText
                });
            }

            // Footer Close Button
            _shrineCloseButton = CreateForgedButtonObject(
                cardRoot.transform,
                "ShrineCloseButton",
                "AYRIL  [ESC]",
                _fontDisplayBold,
                18,
                _spBtnIron != null ? _spBtnIron : _spBtnPrimary,
                BoneTextColor,
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(256f, 48f),
                new Vector2(0f, 42f),
                out _
            );

            _kutShrineModalPanel.SetActive(false);
        }

        // =====================================================================
        // Kut Shrine Modal Open / Close / Refresh
        // =====================================================================

        public void OpenKutShrineModal(KutBlessingShrine shrine, GameObject interactor)
        {
            if (shrine == null)
                return;

            if (gameManager != null && gameManager.State != GameState.Playing)
                return;

            ResolveReferences();
            if (_kutShrineModalPanel == null)
            {
                ResolveOrhunThemeAssets();
                BuildKutShrineModal();
                if (_shrineCloseButton != null)
                {
                    _shrineCloseButton.onClick.RemoveListener(OnShrineCloseClicked);
                    _shrineCloseButton.onClick.AddListener(OnShrineCloseClicked);
                }
            }

            _activeShrine = shrine;
            _activeShrineInteractor = interactor;
            _isKutShrineModalOpen = true;

            HitStopManager.Instance?.CancelHitStop();
            Time.timeScale = 0f;

            playerController?.SetExternalModalState(true, () => CloseKutShrineModal());

            SetActiveSafe(interactPromptRoot, false);
            if (_kutShrineModalPanel != null)
            {
                _kutShrineModalPanel.transform.SetAsLastSibling();
                SetActiveSafe(_kutShrineModalPanel, true);
            }

            RefreshKutShrineModal();
        }

        public void CloseKutShrineModal(bool restoreTimeScale = true)
        {
            if (!_isKutShrineModalOpen)
            {
                SetActiveSafe(_kutShrineModalPanel, false);
                return;
            }

            _isKutShrineModalOpen = false;
            _activeShrine = null;
            _activeShrineInteractor = null;

            SetActiveSafe(_kutShrineModalPanel, false);
            playerController?.SetExternalModalState(false, null);

            if (restoreTimeScale && (gameManager == null || gameManager.State == GameState.Playing))
            {
                Time.timeScale = 1f;
            }

            if (playerInteractor != null && (gameManager == null || gameManager.State == GameState.Playing))
            {
                HandleInteractTargetChanged(playerInteractor.CurrentTarget);
            }
        }

        private void RefreshKutShrineModal()
        {
            if (_kutShrineModalPanel == null)
                return;

            bool blessingClaimed = (_activeShrine != null && _activeShrine.BlessingClaimed)
                || (playerCombat != null && playerCombat.ActiveKutBlessing != KutBlessingType.None);
            KutBlessingType claimedType = _activeShrine != null && _activeShrine.ClaimedBlessing != KutBlessingType.None
                ? _activeShrine.ClaimedBlessing
                : (playerCombat != null ? playerCombat.ActiveKutBlessing : KutBlessingType.None);

            if (_shrineSubtitleText != null)
            {
                if (blessingClaimed && claimedType != KutBlessingType.None)
                {
                    KutBlessingDefinition def = KutBlessingCatalog.GetBlessing(claimedType);
                    _shrineSubtitleText.text = $"Aktif Kut Lütfu: {def.Title}  ·  Çakal Dişlerini dilediğince takas edebilirsin";
                }
                else
                {
                    _shrineSubtitleText.text = "Koşun için bir Kut Lütfu seç veya Çakal Dişlerini takas et";
                }
            }

            for (int i = 0; i < _blessingCards.Count; i++)
            {
                BlessingCardWidgets card = _blessingCards[i];
                bool isChosen = blessingClaimed && claimedType == card.Type;
                bool isLocked = blessingClaimed && !isChosen;

                if (card.Group != null)
                {
                    card.Group.alpha = isLocked ? 0.45f : 1f;
                }

                if (card.FrameImage != null)
                {
                    card.FrameImage.color = isChosen ? SelectedCardTint : ObsidianCardTint;
                }

                if (card.ActionButton != null)
                {
                    card.ActionButton.interactable = !blessingClaimed;
                }

                if (card.ButtonImage != null)
                {
                    Sprite targetSprite = (!blessingClaimed && _spBtnPrimary != null)
                        ? _spBtnPrimary
                        : (_spBtnIron != null ? _spBtnIron : _spBtnPrimary);
                    if (targetSprite != null)
                        card.ButtonImage.sprite = targetSprite;
                }

                if (card.ButtonLabel != null)
                {
                    if (isChosen)
                    {
                        card.ButtonLabel.text = "KUŞANILDI";
                        card.ButtonLabel.color = DefaultRuneColor;
                    }
                    else if (isLocked)
                    {
                        card.ButtonLabel.text = "KİLİTLİ";
                        card.ButtonLabel.color = MutedTextColor;
                    }
                    else
                    {
                        card.ButtonLabel.text = "LÜTFU SEÇ";
                        card.ButtonLabel.color = BoneTextColor;
                    }
                }
            }

            int fangs = playerInventory != null ? playerInventory.FangCount : 0;
            if (_shrineFangCountText != null)
            {
                _shrineFangCountText.text = $"Mevcut Diş: {fangs}";
                _shrineFangCountText.color = fangs > 0 ? VictoryTitleColor : MutedTextColor;
            }

            for (int i = 0; i < _exchangeCards.Count; i++)
            {
                ExchangeCardWidgets ex = _exchangeCards[i];
                int cost = KutBlessingCatalog.GetExchangeCost(ex.Type);
                bool affordable = fangs >= cost;

                if (ex.Button != null)
                {
                    ex.Button.interactable = affordable;
                }

                if (ex.Group != null)
                {
                    ex.Group.alpha = affordable ? 1f : 0.48f;
                }

                if (ex.CostText != null)
                {
                    ex.CostText.text = affordable
                        ? $"{cost} Çakal Dişi"
                        : $"{cost} Çakal Dişi (Yetersiz)";
                    ex.CostText.color = affordable ? VictoryTitleColor : UnaffordableCostColor;
                }
            }
        }

        // =====================================================================
        // Full UI Refresh
        // =====================================================================

        public void RefreshAllUI()
        {
            if (playerHealth != null)
            {
                HandleHealthChanged(playerHealth.CurrentHealth, playerHealth.MaxHealth);
            }

            if (playerController != null)
            {
                HandleDashCooldownChanged(playerController.DashCooldownNormalized);
            }

            if (playerCombat != null)
            {
                HandleActiveSkillUnlockedChanged(playerCombat.IsActiveSkillUnlocked);
                HandleActiveSkillCooldownChanged(
                    playerCombat.ActiveSkillCooldownRemaining,
                    playerCombat.ActiveSkillCooldownNormalized
                );
            }
            else
            {
                HandleActiveSkillUnlockedChanged(false);
            }

            HandleInventoryChanged();

            if (gameManager != null)
            {
                HandleLoreProgressChanged(gameManager.LoreSignsReadCount, gameManager.TotalLoreSigns);
                HandleObjectiveChanged(gameManager.CurrentObjectiveText);
                HandleGameStateChanged(gameManager.State);
            }
            else
            {
                HandleGameStateChanged(GameState.MainMenu);
            }

            if (pixelateToggle != null)
            {
                HandlePixelModeChanged(pixelateToggle.IsPixelMode);
            }
            else
            {
                HandlePixelModeChanged(false);
            }

            if (playerInteractor != null)
            {
                HandleInteractTargetChanged(playerInteractor.CurrentTarget);
            }

            AudioManager am = _boundAudioManager != null ? _boundAudioManager : AudioManager.Instance;
            HandleAudioMuteChanged(am != null && am.IsMuted);
        }

        // =====================================================================
        // Event Handlers
        // =====================================================================

        private void HandleGameStateChanged(GameState newState)
        {
            if (newState != GameState.Playing && _isKutShrineModalOpen)
            {
                CloseKutShrineModal(restoreTimeScale: false);
            }

            SetActiveSafe(mainMenuPanel, newState == GameState.MainMenu);

            bool showHud = newState == GameState.Playing
                || newState == GameState.LoreReading
                || newState == GameState.InventoryOpen
                || newState == GameState.Paused;
            SetActiveSafe(hudPanel, showHud);

            bool useRuneDecodeModal = _runeDecodeOverlay != null;
            SetActiveSafe(loreModalPanel, !useRuneDecodeModal && newState == GameState.LoreReading);
            if (useRuneDecodeModal && newState != GameState.LoreReading)
            {
                _runeDecodeOverlay.CloseInscription();
            }
            SetActiveSafe(inventoryPanel, newState == GameState.InventoryOpen);
            SetActiveSafe(pausePanel, newState == GameState.Paused);
            SetActiveSafe(endScreenPanel, newState == GameState.Victory || newState == GameState.Defeat);

            if (newState == GameState.InventoryOpen)
            {
                RefreshInventoryPanel();
            }
            else if (newState == GameState.Victory)
            {
                PopulateEndScreen(true);
            }
            else if (newState == GameState.Defeat)
            {
                PopulateEndScreen(false);
            }

            if (newState != GameState.Playing)
            {
                SetActiveSafe(interactPromptRoot, false);
            }
            else if (playerInteractor != null)
            {
                HandleInteractTargetChanged(playerInteractor.CurrentTarget);
            }
        }

        private void HandleRunStarted()
        {
            if (_isKutShrineModalOpen)
            {
                CloseKutShrineModal(restoreTimeScale: false);
            }

            HandleActiveSkillUnlockedChanged(playerCombat != null && playerCombat.IsActiveSkillUnlocked);
            HandleActiveSkillCooldownChanged(0f, 0f);
        }

        private void HandleShrineInteractionRequested(KutBlessingShrine shrine, GameObject interactor)
        {
            OpenKutShrineModal(shrine, interactor);
        }

        private void HandleShrineStateChanged(KutBlessingShrine shrine)
        {
            if (_isKutShrineModalOpen)
            {
                RefreshKutShrineModal();
            }
        }

        private void HandleActiveSkillUnlockedChanged(bool unlocked)
        {
            SetActiveSafe(_skillHudRoot, unlocked);
            if (unlocked && playerCombat != null)
            {
                HandleActiveSkillCooldownChanged(
                    playerCombat.ActiveSkillCooldownRemaining,
                    playerCombat.ActiveSkillCooldownNormalized
                );
            }
        }

        private void HandleActiveSkillCooldownChanged(float remainingSeconds, float normalized)
        {
            float clampedNorm = Mathf.Clamp01(normalized);
            bool ready = remainingSeconds <= 0.01f;
            _skillHudReady = ready;

            if (_skillHudCooldownOverlay != null)
            {
                _skillHudCooldownOverlay.fillAmount = ready ? 0f : clampedNorm;
            }

            if (_skillHudCooldownText != null)
            {
                _skillHudCooldownText.text = ready ? string.Empty : $"{remainingSeconds:0.0}";
            }

            if (_skillHudIcon != null)
            {
                _skillHudIcon.color = ready ? DefaultRuneColor : DimSlotColor;
            }

            if (_skillHudReadyGlow != null && !ready)
            {
                Color c = _skillHudReadyGlow.color;
                c.a = 0f;
                _skillHudReadyGlow.color = c;
            }
        }

        private void HandleKutBlessingChanged(KutBlessingType blessing)
        {
            if (_isKutShrineModalOpen)
            {
                RefreshKutShrineModal();
            }
        }

        private void HandleHealthChanged(int current, int max)
        {
            int safeMax = Mathf.Max(1, max);
            int safeCurrent = Mathf.Clamp(current, 0, safeMax);

            if (hpSlider != null)
            {
                hpSlider.minValue = 0f;
                hpSlider.maxValue = safeMax;
                hpSlider.value = safeCurrent;
            }

            if (hpText != null)
            {
                hpText.text = $"{safeCurrent} / {safeMax}";
            }

            UpdateUsePotionButtonState();
        }

        private void HandleDashCooldownChanged(float cooldownNormalized)
        {
            if (dashSlider != null)
            {
                dashSlider.minValue = 0f;
                dashSlider.maxValue = 1f;
                dashSlider.value = 1f - Mathf.Clamp01(cooldownNormalized);
            }
        }

        private void HandleInteractTargetChanged(IInteractable target)
        {
            bool canShow = !_isKutShrineModalOpen
                && target != null
                && target.CanInteract
                && (gameManager == null || gameManager.State == GameState.Playing);

            SetActiveSafe(interactPromptRoot, canShow);

            if (canShow && interactPromptText != null)
            {
                interactPromptText.text = string.IsNullOrEmpty(target.InteractPrompt)
                    ? "[E] Etkileşim"
                    : target.InteractPrompt;
            }
        }

        private void HandleInventoryChanged()
        {
            int potions = playerInventory != null ? playerInventory.PotionCount : 0;
            int fangs = playerInventory != null ? playerInventory.FangCount : 0;
            bool hasRelic = (playerInventory != null && playerInventory.HasRelic)
                || (gameManager != null && gameManager.HasSacredRelic);

            if (potionCountText != null)
            {
                potionCountText.text = $"{potions}";
            }

            if (fangCountText != null)
            {
                fangCountText.text = $"{fangs}";
            }

            if (relicBadgeText != null)
            {
                relicBadgeText.text = hasRelic ? "1" : string.Empty;
            }

            if (potionSlotGroup != null)
            {
                potionSlotGroup.alpha = potions > 0 ? 1f : 0.42f;
            }

            if (potionSlotIcon != null)
            {
                potionSlotIcon.color = (potions > 0 || potionSlotGroup != null) ? ActiveSlotColor : DimSlotColor;
            }

            if (fangSlotIcon != null)
            {
                fangSlotIcon.color = fangs > 0 ? ActiveSlotColor : DimSlotColor;
            }

            if (relicSlotGroup != null)
            {
                relicSlotGroup.alpha = hasRelic ? 1f : 0.25f;
            }

            if (relicSlotIcon != null)
            {
                if (hasRelic)
                {
                    relicSlotIcon.color = ActiveSlotColor;
                }
                else
                {
                    relicSlotIcon.color = relicSlotGroup != null
                        ? new Color(0.68f, 0.72f, 0.74f, 1f)
                        : DimRelicColor;
                }
            }

            RefreshInventoryPanel();
            UpdateUsePotionButtonState();

            if (_isKutShrineModalOpen)
            {
                RefreshKutShrineModal();
            }
        }

        private void HandleLoreOpened(LoreSignDataSO data)
        {
            if (_runeDecodeOverlay != null && data != null)
            {
                SetActiveSafe(loreModalPanel, false);
                _runeDecodeOverlay.OpenInscription(data);
                return;
            }

            if (loreTitleText != null)
            {
                loreTitleText.text = data != null && !string.IsNullOrWhiteSpace(data.title)
                    ? data.GetLocalizedTitle()
                    : "Kadim Yazıt";
            }

            if (loreBodyText != null)
            {
                loreBodyText.text = data != null && !string.IsNullOrWhiteSpace(data.bodyText)
                    ? data.GetLocalizedBody()
                    : "Taşın üzerindeki eski harfler zamanla silinmiş...";
            }

            if (loreRunestoneIcon != null)
            {
                Color tint = data != null ? data.runeColor : DefaultRuneColor;
                tint.a = 1f;
                loreRunestoneIcon.color = tint;
            }
        }

        private void HandleMemoryAwakeningTriggered(LoreSignDataSO data, string combatHintTr, string combatHintEn)
        {
            if (_runeDecodeOverlay != null && data != null)
            {
                _runeDecodeOverlay.ShowMemoryAwakening(data, combatHintTr, combatHintEn);
            }
        }

        private void HandleLoreProgressChanged(int readCount, int totalCount)
        {
            if (loreProgressText != null)
            {
                int safeTotal = Mathf.Max(1, totalCount);
                loreProgressText.text = $"{readCount} / {safeTotal}";
                loreProgressText.color = readCount >= safeTotal ? ActiveRelicTextColor : BoneTextColor;
            }
        }

        private void HandleObjectiveChanged(string objective)
        {
            if (objectiveText != null)
            {
                if (string.IsNullOrWhiteSpace(objective))
                {
                    objectiveText.text = "Orman patikasını takip et";
                }
                else
                {
                    string cleaned = objective.Trim();
                    if (cleaned.StartsWith("Hedef:"))
                    {
                        cleaned = cleaned.Substring("Hedef:".Length).TrimStart();
                    }

                    objectiveText.text = string.IsNullOrWhiteSpace(cleaned)
                        ? "Orman patikasını takip et"
                        : cleaned;
                }
            }
        }

        private void HandleToastMessage(string message)
        {
            if (toastText == null || string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            toastText.text = message;
            toastText.color = _toastBaseColor;
            toastText.gameObject.SetActive(true);
            _toastTimer = toastHoldDuration + toastFadeDuration;
            _toastActive = true;
        }

        private void HandlePixelModeChanged(bool isPixelMode)
        {
            if (pixelModeBadgeText != null)
            {
                pixelModeBadgeText.gameObject.SetActive(showPixelModeBadgeInHud);
                pixelModeBadgeText.text = showPixelModeBadgeInHud
                    ? (isPixelMode ? "[F2] Görünüm: 3D-Pixel" : "[F2] Görünüm: 3D Low-Poly")
                    : string.Empty;
            }

            if (togglePixelButton != null)
            {
                Text btnLabel = togglePixelButton.GetComponentInChildren<Text>(true);
                if (btnLabel != null)
                {
                    btnLabel.text = isPixelMode
                        ? "GÖRÜNÜM: 3D-PİXEL [F2]"
                        : "GÖRÜNÜM: LOW-POLY [F2]";
                }
            }
        }

        private void HandleAudioMuteChanged(bool isMuted)
        {
            string label = isMuted ? "SES: KAPALI" : "SES: AÇIK";

            if (muteAudioLabel != null)
            {
                muteAudioLabel.text = label;
            }
            else if (muteAudioButton != null)
            {
                Text childText = muteAudioButton.GetComponentInChildren<Text>(true);
                if (childText != null)
                {
                    childText.text = label;
                }
            }

            if (pauseMuteAudioLabel != null)
            {
                pauseMuteAudioLabel.text = label;
            }
            else if (pauseMuteAudioButton != null)
            {
                Text childText = pauseMuteAudioButton.GetComponentInChildren<Text>(true);
                if (childText != null)
                {
                    childText.text = label;
                }
            }
        }

        private void HandleRunEnded(bool victory)
        {
            if (_isKutShrineModalOpen)
            {
                CloseKutShrineModal(restoreTimeScale: false);
            }

            PopulateEndScreen(victory);

            if (victory)
            {
                AudioManager.Instance?.PlayVictory();
            }
            else
            {
                AudioManager.Instance?.PlayDefeat();
            }
        }

        // =====================================================================
        // Inventory & End Screen Formatting
        // =====================================================================

        private void RefreshInventoryPanel()
        {
            int potions = playerInventory != null ? playerInventory.PotionCount : 0;
            int fangs = playerInventory != null ? playerInventory.FangCount : 0;
            bool hasRelic = (playerInventory != null && playerInventory.HasRelic)
                || (gameManager != null && gameManager.HasSacredRelic);

            if (invPotionCountText != null)
            {
                invPotionCountText.text = $"x{potions}";
            }

            if (invPotionIcon != null)
            {
                invPotionIcon.color = potions > 0 ? ActiveSlotColor : DimSlotColor;
            }

            if (invFangCountText != null)
            {
                invFangCountText.text = $"x{fangs}";
            }

            if (invFangIcon != null)
            {
                invFangIcon.color = fangs > 0 ? ActiveSlotColor : DimSlotColor;
            }

            if (invRelicStatusText != null)
            {
                invRelicStatusText.text = hasRelic ? "Alındı" : "Kayıp";
                invRelicStatusText.color = hasRelic ? ActiveRelicTextColor : MutedRelicTextColor;
            }

            if (invRelicIcon != null)
            {
                invRelicIcon.color = hasRelic ? ActiveSlotColor : DimRelicColor;
            }

            if (inventoryListText == null)
            {
                return;
            }

            if (playerInventory == null || playerInventory.ItemCounts == null || playerInventory.ItemCounts.Count == 0)
            {
                inventoryListText.text = "Çantan boş — orman patikasında ganimet ve şifa iksiri ara.";
                return;
            }

            StringBuilder sb = new StringBuilder();
            bool anyEntry = false;

            foreach (KeyValuePair<LootItemSO, int> entry in playerInventory.ItemCounts)
            {
                if (entry.Key == null || entry.Value <= 0)
                {
                    continue;
                }

                if (anyEntry)
                {
                    sb.Append("  •  ");
                }

                anyEntry = true;
                string itemName = string.IsNullOrWhiteSpace(entry.Key.displayName)
                    ? entry.Key.itemType.ToString()
                    : entry.Key.displayName;

                sb.Append(itemName);
                sb.Append(" x");
                sb.Append(entry.Value);

                if (entry.Key.itemType == LootItemType.HealingPotion && entry.Key.healAmount > 0)
                {
                    sb.Append($" (+{entry.Key.healAmount} Can)");
                }
            }

            inventoryListText.text = anyEntry
                ? sb.ToString()
                : "Çantan boş — orman patikasında ganimet ve şifa iksiri ara.";
        }

        private void UpdateUsePotionButtonState()
        {
            if (usePotionButton == null)
            {
                return;
            }

            bool hasPotion = playerInventory != null && playerInventory.PotionCount > 0;
            bool needsHeal = playerHealth == null || playerHealth.CurrentHealth < playerHealth.MaxHealth;
            usePotionButton.interactable = hasPotion && needsHeal;
        }

        private void PopulateEndScreen(bool victory)
        {
            if (endEmblemIcon != null)
            {
                Sprite targetSprite = victory ? victoryEmblemSprite : defeatEmblemSprite;
                if (targetSprite != null)
                {
                    endEmblemIcon.sprite = targetSprite;
                    endEmblemIcon.color = Color.white;
                }
                else
                {
                    endEmblemIcon.color = victory ? VictoryTitleColor : DefeatTitleColor;
                }
            }

            if (endTitleText != null)
            {
                endTitleText.text = victory
                    ? "KADİM SUNAK UYANDI"
                    : "KARANLIĞA DÜŞTÜN";
                endTitleText.color = victory ? VictoryTitleColor : DefeatTitleColor;
            }

            if (endSubtitleText != null)
            {
                endSubtitleText.text = victory
                    ? "Kara Çakal alt edildi. Issız Orman'ın sisi dağılıyor."
                    : "Orman sessizliğe gömüldü… Ama demir yeniden dövülebilir.";
            }

            if (endStatsText != null)
            {
                float elapsed = gameManager != null ? gameManager.RunElapsedSeconds : 0f;
                int minutes = Mathf.FloorToInt(elapsed / 60f);
                int seconds = Mathf.FloorToInt(elapsed % 60f);

                int jackals = gameManager != null ? gameManager.JackalsDefeated : 0;
                int loreRead = gameManager != null ? gameManager.LoreSignsReadCount : 0;
                int loreTotal = gameManager != null ? Mathf.Max(1, gameManager.TotalLoreSigns) : 1;
                int fangs = playerInventory != null ? playerInventory.FangCount : 0;
                int fangsSpent = playerInventory != null ? playerInventory.TotalFangsSpent : 0;
                bool alphaDefeated = gameManager != null && gameManager.AlphaDefeated;
                bool hasRelic = (gameManager != null && gameManager.HasSacredRelic)
                    || (playerInventory != null && playerInventory.HasRelic);
                KutBlessingType chosenBlessing = playerCombat != null
                    ? playerCombat.ActiveKutBlessing
                    : KutBlessingType.None;
                string blessingName = KutBlessingCatalog.GetBlessing(chosenBlessing).Title;

                StringBuilder sb = new StringBuilder();
                sb.AppendLine($"Geçen Süre:  {minutes:00}:{seconds:00}");
                sb.AppendLine($"Alt Edilen Çakal:  {jackals}  ·  Alfa: {(alphaDefeated ? "Yenildi" : "Hayatta")}");
                sb.AppendLine($"Seçilen Kut:  {blessingName}");
                sb.AppendLine($"Çakal Dişi:  {fangs}  (Takas Edilen: {fangsSpent})");
                sb.AppendLine($"Okunan Yazıt:  {loreRead} / {loreTotal}");
                sb.Append($"Kutlu Damga:  {(hasRelic ? "Alındı" : "Kayıp")}");

                endStatsText.text = sb.ToString();
            }
        }

        private void UpdateToastFade()
        {
            if (!_toastActive || toastText == null)
            {
                return;
            }

            _toastTimer -= Time.unscaledDeltaTime;
            if (_toastTimer <= 0f)
            {
                _toastActive = false;
                toastText.text = string.Empty;
                toastText.gameObject.SetActive(false);
                return;
            }

            if (_toastTimer < toastFadeDuration && toastFadeDuration > 0.001f)
            {
                float alpha = Mathf.Clamp01(_toastTimer / toastFadeDuration);
                Color c = _toastBaseColor;
                c.a = _toastBaseColor.a * alpha;
                toastText.color = c;
            }
        }

        private void UpdateActiveSkillHudGlow()
        {
            if (_skillHudReadyGlow == null || _skillHudRoot == null || !_skillHudRoot.activeInHierarchy)
                return;

            if (!_skillHudReady)
                return;

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.1f);
            Color c = DefaultRuneColor;
            c.a = Mathf.Lerp(0.16f, 0.36f, pulse);
            _skillHudReadyGlow.color = c;
        }

        // =====================================================================
        // Button Callbacks
        // =====================================================================

        private void OnBlessingChoiceClicked(KutBlessingType blessing)
        {
            if (_activeShrine == null)
                return;

            AudioManager.Instance?.PlayUIClick();
            if (_activeShrine.TryClaimBlessing(blessing, _activeShrineInteractor))
            {
                RefreshKutShrineModal();
                if (playerCombat != null)
                {
                    HandleActiveSkillUnlockedChanged(playerCombat.IsActiveSkillUnlocked);
                }
            }
        }

        private void OnFangExchangeClicked(FangExchangeType exchangeType)
        {
            if (_activeShrine == null)
                return;

            AudioManager.Instance?.PlayUIClick();
            if (_activeShrine.TryExchangeFangs(exchangeType, _activeShrineInteractor, out _))
            {
                RefreshKutShrineModal();
            }
        }

        private void OnShrineCloseClicked()
        {
            AudioManager.Instance?.PlayUIClick();
            CloseKutShrineModal();
        }

        private void OnStartClicked()
        {
            AudioManager.Instance?.PlayUIClick();
            gameManager?.StartGame();
        }

        private void OnQuitClicked()
        {
            AudioManager.Instance?.PlayUIClick();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void OnLoreCloseClicked()
        {
            AudioManager.Instance?.PlayUIClick();
            gameManager?.CloseLoreSign();
        }

        private void OnUsePotionClicked()
        {
            AudioManager.Instance?.PlayUIClick();
            if (playerInventory != null && playerInventory.TryUseHealingPotion())
            {
                RefreshInventoryPanel();
                UpdateUsePotionButtonState();
            }
        }

        private void OnInventoryCloseClicked()
        {
            AudioManager.Instance?.PlayUIClick();
            gameManager?.ToggleInventory();
        }

        private void OnResumeClicked()
        {
            AudioManager.Instance?.PlayUIClick();
            gameManager?.TogglePause();
        }

        private void OnTogglePixelClicked()
        {
            AudioManager.Instance?.PlayUIClick();
            pixelateToggle?.TogglePixelMode();
        }

        private void OnRestartClicked()
        {
            AudioManager.Instance?.PlayUIClick();
            CloseKutShrineModal(restoreTimeScale: false);
            gameManager?.RestartGame();
        }

        private void OnReturnToMenuClicked()
        {
            AudioManager.Instance?.PlayUIClick();
            CloseKutShrineModal(restoreTimeScale: false);
            gameManager?.ReturnToMainMenu();
        }

        private void OnMuteAudioClicked()
        {
            AudioManager am = _boundAudioManager != null ? _boundAudioManager : AudioManager.Instance;
            if (am == null)
            {
                return;
            }

            am.ToggleMute();
            HandleAudioMuteChanged(am.IsMuted);
            if (!am.IsMuted)
            {
                am.PlayUIClick();
            }
        }

        // =====================================================================
        // Runtime Orhun UI Helper Factories
        // =====================================================================

        private static GameObject CreateSlicedObject(
            Transform parent,
            string name,
            Sprite sprite,
            Color color,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 sizeDelta,
            Vector2 anchoredPos,
            bool raycastTarget)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = anchoredPos;

            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            img.raycastTarget = raycastTarget;
            return go;
        }

        private static Image CreateIconObject(
            Transform parent,
            string name,
            Sprite sprite,
            Color color,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 sizeDelta,
            Vector2 anchoredPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = anchoredPos;

            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.color = sprite != null ? color : new Color(color.r, color.g, color.b, 0.25f);
            img.raycastTarget = false;
            return img;
        }

        private static Text CreateTextObject(
            Transform parent,
            string name,
            string content,
            Font font,
            int fontSize,
            Color color,
            TextAnchor alignment,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 sizeDelta,
            Vector2 anchoredPos,
            bool addShadow)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = anchoredPos;

            Text txt = go.AddComponent<Text>();
            txt.text = content;
            txt.font = font;
            txt.fontSize = fontSize;
            txt.color = color;
            txt.alignment = alignment;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;

            if (addShadow)
            {
                Shadow sh = go.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
                sh.effectDistance = new Vector2(1.4f, -1.4f);
            }

            return txt;
        }

        private static Button CreateForgedButtonObject(
            Transform parent,
            string name,
            string label,
            Font font,
            int fontSize,
            Sprite sprite,
            Color textColor,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 sizeDelta,
            Vector2 anchoredPos,
            out Text labelText)
        {
            GameObject go = CreateSlicedObject(
                parent,
                name,
                sprite,
                Color.white,
                anchorMin,
                anchorMax,
                sizeDelta,
                anchoredPos,
                raycastTarget: true
            );

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1f, 0.96f, 0.86f, 1f);
            cb.pressedColor = new Color(0.84f, 0.78f, 0.70f, 1f);
            cb.disabledColor = new Color(0.62f, 0.60f, 0.58f, 0.78f);
            btn.colors = cb;

            labelText = CreateTextObject(
                go.transform,
                "Label",
                label,
                font,
                fontSize,
                textColor,
                TextAnchor.MiddleCenter,
                Vector2.zero,
                Vector2.one,
                Vector2.zero,
                Vector2.zero,
                addShadow: true
            );

            return btn;
        }

        private static Sprite FindSpriteInHierarchy(GameObject root, string spriteNameContains)
        {
            if (root == null || string.IsNullOrEmpty(spriteNameContains))
                return null;

            Image[] images = root.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                Image img = images[i];
                if (img != null && img.sprite != null &&
                    img.sprite.name.IndexOf(spriteNameContains, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return img.sprite;
                }
            }

            return null;
        }

        private static Sprite FindFirstSlicedSprite(GameObject root)
        {
            if (root == null)
                return null;

            Image[] images = root.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                Image img = images[i];
                if (img != null && img.sprite != null && img.type == Image.Type.Sliced)
                    return img.sprite;
            }

            return null;
        }

        private static Sprite FindSpriteByChildName(GameObject root, string childName)
        {
            if (root == null || string.IsNullOrEmpty(childName))
                return null;

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null && transforms[i].name == childName)
                {
                    Image img = transforms[i].GetComponent<Image>();
                    if (img != null && img.sprite != null)
                        return img.sprite;
                }
            }

            return null;
        }

        private static Sprite CreateRuntimeWhiteSprite()
        {
            Texture2D tex = Texture2D.whiteTexture;
            return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static void SetActiveSafe(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
            {
                target.SetActive(active);
            }
        }
    }
}
