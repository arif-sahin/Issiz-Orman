using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;

namespace IssizOrman.UI
{
    /// <summary>
    /// Valheim / Tunic-inspired Göktürk (Noto Sans Old Turkic U+10C00..U+10C48) -> TR / EN wave decoding UI (v3).
    /// Renders two distinct atmospheric experiences using Dynamic SDF TextMeshPro fonts (full UTF-32 support, Guardrail #15):
    /// 1. Inscription Tablet Modal (860x560 obsidian hairline tablet with 6 strict non-overlapping anchor zones
    ///    + auto-sized body text guaranteed >=28px clear above Close button).
    /// 2. Non-blocking Muscle-Memory Awakening Banner (e.g., MEM_SWORD_01 on grasping the Relic 1H Sword).
    /// </summary>
    public class RuneDecodeOverlay : MonoBehaviour
    {
        [Header("Decode Timings (Unscaled Seconds)")]
        public float runeHoldDuration = 0.85f;
        public float waveDecodeDuration = 1.40f;
        public float memoryHoldDuration = 4.20f;
        public float memoryFadeOutDuration = 0.90f;

        private const string DecodedBodyHex = "#EFE6D0";
        private const string RuneTurquoiseHex = "#57B3AA";
        private const string SparkGoldHex = "#DFAA5B";
        private const string TitleDecodedHex = "#DFC48C";

        // Soft codepoint-per-line caps tuned for 748px-wide inscription body so Old Turkic lines stay compact (4-5 lines)
        private const int HeaderRtlMaxGlyphs = 40;
        private const int ModalBodyRtlMaxGlyphs = 36;
        private const int BannerBodyRtlMaxGlyphs = 44;

        // SDF Fonts (loaded cleanly from Resources/Fonts; Cinzel/Alegreya include NotoSansOldTurkic_SDF fallback!)
        private TMP_FontAsset _fontOldTurkic;
        private TMP_FontAsset _fontDisplay;
        private TMP_FontAsset _fontBody;

        // Shared V3 Obsidian Hairline sprites harvested from DarkFantasyHudSkin or ForestUIManager
        private Sprite _spStonePanel;
        private Sprite _spLoreTablet;
        private Sprite _spBtnIron;
        private Sprite _spDivider;
        private Sprite _spIconRunestone;
        private Sprite _spSolid;

        // --- Mode A: Inscription Modal ---
        private GameObject _modalRoot;
        private CanvasGroup _modalGroup;
        private Image _modalRunestoneIcon;
        private Image _modalDividerImage;
        private Button _modalCloseButton;
        private TextMeshProUGUI _modalRuneHeaderTmp;
        private TextMeshProUGUI _modalTitleTmp;
        private TextMeshProUGUI _modalBodyTmp;
        private TextMeshProUGUI _modalCloseBtnLabel;
        private LoreSignDataSO _activeModalData;
        private string _modalGokturkTitleRtl;
        private List<List<string>> _modalRtlTitleWords;
        private string _modalTargetTitle;
        private string _modalGokturkBodyRtl;
        private List<List<string>> _modalRtlBodyWords;
        private string _modalTargetBody;
        private float _modalElapsed;
        private bool _modalOpen;
        private bool _modalDecodeFinished;
        private int _modalLastTickBucket;

        // --- Mode B: Muscle-Memory Awakening Banner ---
        private GameObject _bannerRoot;
        private CanvasGroup _bannerGroup;
        private TextMeshProUGUI _bannerRuneLineTmp;
        private TextMeshProUGUI _bannerMemoryTmp;
        private TextMeshProUGUI _bannerHintTmp;
        private LoreSignDataSO _activeBannerData;
        private string _bannerHintTr;
        private string _bannerHintEn;
        private string _bannerGokturkBodyRtl;
        private List<List<string>> _bannerRtlBodyWords;
        private string _bannerTargetBody;
        private float _bannerElapsed;
        private bool _bannerActive;
        private int _bannerLastTickBucket;

        public bool IsInscriptionModalOpen => _modalOpen;
        public bool IsMemoryBannerActive => _bannerActive;
        public bool IsModalStillDecoding => _modalOpen && !_modalDecodeFinished;

        private void Awake()
        {
            ResolveFontsAndSprites();
            BuildInscriptionModal();
            BuildMemoryBanner();
            LocalizationService.OnLanguageChanged += HandleLanguageChanged;
        }

        private void OnDestroy()
        {
            LocalizationService.OnLanguageChanged -= HandleLanguageChanged;
            if (_spSolid != null)
            {
                Destroy(_spSolid);
                _spSolid = null;
            }
        }

        public void ProvideThemeSprites(Sprite stonePanel, Sprite loreTablet, Sprite btnIron, Sprite divider, Sprite runestoneIcon)
        {
            if (stonePanel != null) _spStonePanel = stonePanel;
            if (loreTablet != null) _spLoreTablet = loreTablet;
            if (btnIron != null) _spBtnIron = btnIron;
            if (divider != null) _spDivider = divider;
            if (runestoneIcon != null) _spIconRunestone = runestoneIcon;
            ApplyThemeSpritesToWidgets();
        }

        /// <summary>
        /// Opens the Valheim-style Göktürk -> TR/EN inscription tablet modal.
        /// </summary>
        public void OpenInscription(LoreSignDataSO data)
        {
            if (data == null)
                return;

            ResolveFontsAndSprites();
            if (_modalRoot == null)
                BuildInscriptionModal();

            _activeModalData = data;
            _modalOpen = true;
            _modalDecodeFinished = false;
            _modalElapsed = 0f;
            _modalLastTickBucket = -1;

            PrepareModalGlyphStreams();

            if (_modalRunestoneIcon != null)
            {
                if (_spIconRunestone != null)
                {
                    _modalRunestoneIcon.color = Color.white;
                }
                else
                {
                    Color c = data.runeColor;
                    _modalRunestoneIcon.color = new Color(
                        Mathf.Clamp(c.r, 0.25f, 0.95f),
                        Mathf.Clamp(c.g, 0.35f, 0.95f),
                        Mathf.Clamp(c.b, 0.35f, 0.95f),
                        1f);
                }
            }

            RefreshModalStaticLabels();
            RenderModalDecodeFrame(0f);

            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();
            if (_modalGroup != null)
                _modalGroup.alpha = 1f;

            AudioManager audio = AudioManager.Instance;
            if (audio != null) audio.PlayRuneDecodeStart();
        }

        /// <summary>
        /// Immediately completes any in-progress modal wave decode (returns true if it consumed the press).
        /// </summary>
        public bool SkipModalDecodeIfRunning()
        {
            if (!_modalOpen || _modalDecodeFinished)
                return false;

            _modalElapsed = runeHoldDuration + waveDecodeDuration + 0.05f;
            _modalDecodeFinished = true;
            RenderModalDecodeFrame(1f);
            return true;
        }

        public void CloseInscription()
        {
            _modalOpen = false;
            _activeModalData = null;
            if (_modalRoot != null)
                _modalRoot.SetActive(false);
        }

        /// <summary>
        /// Displays the non-blocking atmospheric Muscle-Memory Awakening banner (e.g., MEM_SWORD_01).
        /// </summary>
        public void ShowMemoryAwakening(LoreSignDataSO data, string combatHintTr = null, string combatHintEn = null)
        {
            if (data == null)
                return;

            ResolveFontsAndSprites();
            if (_bannerRoot == null)
                BuildMemoryBanner();

            _activeBannerData = data;
            _bannerHintTr = combatHintTr;
            _bannerHintEn = combatHintEn;
            _bannerActive = true;
            _bannerElapsed = 0f;
            _bannerLastTickBucket = -1;

            PrepareBannerGlyphStreams();
            RenderBannerDecodeFrame(0f);

            _bannerRoot.SetActive(true);
            _bannerRoot.transform.SetAsLastSibling();
            if (_bannerGroup != null)
                _bannerGroup.alpha = 0f;
        }

        public void HideMemoryBannerImmediate()
        {
            _bannerActive = false;
            _activeBannerData = null;
            if (_bannerRoot != null)
                _bannerRoot.SetActive(false);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
                return;

            if (_modalOpen && _activeModalData != null)
            {
                _modalElapsed += dt;
                float decodeProgress = ComputeDecodeProgress(_modalElapsed);
                RenderModalDecodeFrame(decodeProgress);

                if (decodeProgress > 0.01f && decodeProgress < 0.99f)
                {
                    int bucket = Mathf.FloorToInt(decodeProgress * 14f);
                    if (bucket != _modalLastTickBucket)
                    {
                        _modalLastTickBucket = bucket;
                        AudioManager audio = AudioManager.Instance;
                        if (audio != null) audio.PlayRuneDecodeTick();
                    }
                }
                else if (decodeProgress >= 1f)
                {
                    _modalDecodeFinished = true;
                }
            }

            if (_bannerActive && _activeBannerData != null)
            {
                _bannerElapsed += dt;

                float totalBeforeFade = runeHoldDuration + waveDecodeDuration + memoryHoldDuration;
                float alpha;
                if (_bannerElapsed < 0.30f)
                {
                    alpha = Mathf.Clamp01(_bannerElapsed / 0.30f);
                }
                else if (_bannerElapsed <= totalBeforeFade)
                {
                    alpha = 1f;
                }
                else
                {
                    float fadeOutProgress = (_bannerElapsed - totalBeforeFade) / Mathf.Max(0.15f, memoryFadeOutDuration);
                    alpha = 1f - Mathf.Clamp01(fadeOutProgress);
                    if (fadeOutProgress >= 1f)
                    {
                        HideMemoryBannerImmediate();
                        return;
                    }
                }

                if (_bannerGroup != null)
                    _bannerGroup.alpha = alpha;

                float decodeProgress = ComputeDecodeProgress(_bannerElapsed);
                RenderBannerDecodeFrame(decodeProgress);

                if (decodeProgress > 0.01f && decodeProgress < 0.99f)
                {
                    int bucket = Mathf.FloorToInt(decodeProgress * 12f);
                    if (bucket != _bannerLastTickBucket)
                    {
                        _bannerLastTickBucket = bucket;
                        AudioManager audio = AudioManager.Instance;
                        if (audio != null) audio.PlayRuneDecodeTick();
                    }
                }
            }
        }

        private float ComputeDecodeProgress(float elapsed)
        {
            if (elapsed <= runeHoldDuration)
                return 0f;
            float t = (elapsed - runeHoldDuration) / Mathf.Max(0.25f, waveDecodeDuration);
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
        }

        private void PrepareModalGlyphStreams()
        {
            if (_activeModalData == null)
                return;

            string gTitleLogical = _activeModalData.GetGokturkTitle();
            string gBodyLogical = _activeModalData.GetGokturkBody();

            _modalGokturkTitleRtl = OldTurkicTransliterator.FormatLogicalToVisualRtl(gTitleLogical, HeaderRtlMaxGlyphs);
            _modalRtlTitleWords = OldTurkicTransliterator.ExtractVisualRtlRuneWords(gTitleLogical);
            _modalTargetTitle = _activeModalData.GetLocalizedTitle();

            _modalGokturkBodyRtl = OldTurkicTransliterator.FormatLogicalToVisualRtl(gBodyLogical, ModalBodyRtlMaxGlyphs);
            _modalRtlBodyWords = OldTurkicTransliterator.ExtractVisualRtlRuneWords(gBodyLogical);
            _modalTargetBody = _activeModalData.GetLocalizedBody();

            if (_modalRuneHeaderTmp != null)
            {
                _modalRuneHeaderTmp.text = _modalGokturkTitleRtl;
            }
        }

        private void PrepareBannerGlyphStreams()
        {
            if (_activeBannerData == null)
                return;

            string gTitleLogical = _activeBannerData.GetGokturkTitle();
            string gBodyLogical = _activeBannerData.GetGokturkBody();

            _bannerGokturkBodyRtl = OldTurkicTransliterator.FormatLogicalToVisualRtl(gBodyLogical, BannerBodyRtlMaxGlyphs);
            _bannerRtlBodyWords = OldTurkicTransliterator.ExtractVisualRtlRuneWords(gBodyLogical);
            _bannerTargetBody = _activeBannerData.GetLocalizedBody();

            if (_bannerRuneLineTmp != null)
            {
                string headerLogical = !string.IsNullOrWhiteSpace(gTitleLogical) ? gTitleLogical : gBodyLogical;
                _bannerRuneLineTmp.text = OldTurkicTransliterator.FormatLogicalToVisualRtl(headerLogical, HeaderRtlMaxGlyphs);
            }

            if (_bannerHintTmp != null)
            {
                string hint = LocalizationService.Pick(_bannerHintTr, _bannerHintEn);
                _bannerHintTmp.text = hint;
                _bannerHintTmp.gameObject.SetActive(!string.IsNullOrWhiteSpace(hint));
            }
        }

        private void RenderModalDecodeFrame(float progress01)
        {
            if (_modalTitleTmp != null)
            {
                _modalTitleTmp.text = OldTurkicTransliterator.BuildWaveDecodedRichText(
                    _modalGokturkTitleRtl, _modalRtlTitleWords, _modalTargetTitle, progress01, Time.unscaledTime,
                    TitleDecodedHex, RuneTurquoiseHex, SparkGoldHex);
            }

            if (_modalBodyTmp != null)
            {
                _modalBodyTmp.text = OldTurkicTransliterator.BuildWaveDecodedRichText(
                    _modalGokturkBodyRtl, _modalRtlBodyWords, _modalTargetBody, progress01, Time.unscaledTime,
                    DecodedBodyHex, RuneTurquoiseHex, SparkGoldHex);
            }
        }

        private void RenderBannerDecodeFrame(float progress01)
        {
            if (_bannerMemoryTmp != null)
            {
                _bannerMemoryTmp.text = OldTurkicTransliterator.BuildWaveDecodedRichText(
                    _bannerGokturkBodyRtl, _bannerRtlBodyWords, _bannerTargetBody, progress01, Time.unscaledTime,
                    DecodedBodyHex, RuneTurquoiseHex, SparkGoldHex);
            }
        }

        private void HandleLanguageChanged(GameLanguage lang)
        {
            if (_modalOpen && _activeModalData != null)
            {
                PrepareModalGlyphStreams();
                RefreshModalStaticLabels();
                // Replay a snappy shimmer wave when switching TR <-> EN
                _modalElapsed = Mathf.Max(0f, runeHoldDuration - 0.12f);
                _modalDecodeFinished = false;
                RenderModalDecodeFrame(0f);
                AudioManager audio = AudioManager.Instance;
                if (audio != null) audio.PlayRuneDecodeTick();
            }

            if (_bannerActive && _activeBannerData != null)
            {
                PrepareBannerGlyphStreams();
                RenderBannerDecodeFrame(ComputeDecodeProgress(_bannerElapsed));
            }
        }

        private void RefreshModalStaticLabels()
        {
            if (_modalCloseBtnLabel != null)
            {
                _modalCloseBtnLabel.text = LocalizationService.IsEnglish ? "CLOSE  [E / ESC]" : "KAPAT  [E / ESC]";
            }
        }

        private void ResolveFontsAndSprites()
        {
            if (_fontOldTurkic == null)
                _fontOldTurkic = Resources.Load<TMP_FontAsset>("Fonts/NotoSansOldTurkic_SDF");
            if (_fontDisplay == null)
                _fontDisplay = Resources.Load<TMP_FontAsset>("Fonts/Philosopher_Bold_SDF");
            if (_fontBody == null)
                _fontBody = Resources.Load<TMP_FontAsset>("Fonts/Philosopher_Regular_SDF");

            // Guardrail #15: Ensure runtime fallback link so Old Turkic supplementary-plane glyphs render seamlessly
            EnsureFallback(_fontDisplay, _fontOldTurkic);
            EnsureFallback(_fontBody, _fontOldTurkic);

            if (_spSolid == null)
            {
                _spSolid = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
            }
        }

        private static void EnsureFallback(TMP_FontAsset primary, TMP_FontAsset fallback)
        {
            if (primary == null || fallback == null)
                return;

            if (primary.fallbackFontAssetTable == null)
                primary.fallbackFontAssetTable = new List<TMP_FontAsset>();

            if (!primary.fallbackFontAssetTable.Contains(fallback))
                primary.fallbackFontAssetTable.Add(fallback);
        }

        private void ApplyThemeSpritesToWidgets()
        {
            if (_modalRoot != null)
            {
                Transform frame = _modalRoot.transform.Find("InscriptionTabletFrame");
                if (frame != null)
                {
                    Image bg = frame.GetComponent<Image>();
                    Sprite tabletSpr = _spLoreTablet != null ? _spLoreTablet : _spStonePanel;
                    if (bg != null && tabletSpr != null)
                    {
                        bg.sprite = tabletSpr;
                        bg.type = tabletSpr.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                        bg.color = Color.white;
                    }
                }

                if (_modalRunestoneIcon != null && _spIconRunestone != null)
                {
                    _modalRunestoneIcon.sprite = _spIconRunestone;
                    _modalRunestoneIcon.color = Color.white;
                    _modalRunestoneIcon.preserveAspect = true;
                }

                if (_modalDividerImage != null && _spDivider != null)
                {
                    _modalDividerImage.sprite = _spDivider;
                    _modalDividerImage.type = Image.Type.Simple;
                    _modalDividerImage.preserveAspect = true;
                    _modalDividerImage.color = Color.white;
                    _modalDividerImage.rectTransform.sizeDelta = new Vector2(360f, 14f);
                }

                if (_modalCloseButton != null && _spBtnIron != null)
                {
                    Image btnImg = _modalCloseButton.GetComponent<Image>();
                    if (btnImg != null)
                    {
                        btnImg.sprite = _spBtnIron;
                        btnImg.type = _spBtnIron.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                        btnImg.color = Color.white;
                    }
                }
            }

            if (_bannerRoot != null)
            {
                Image bg = _bannerRoot.GetComponent<Image>();
                if (bg != null && _spStonePanel != null)
                {
                    bg.sprite = _spStonePanel;
                    bg.type = _spStonePanel.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                    bg.color = Color.white;
                }
            }
        }

        private void BuildInscriptionModal()
        {
            if (_modalRoot != null)
                return;

            // Dim fullscreen backdrop
            _modalRoot = new GameObject("ValheimRuneInscriptionModal", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            _modalRoot.transform.SetParent(transform, false);
            RectTransform rootRt = _modalRoot.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            Image dim = _modalRoot.GetComponent<Image>();
            dim.color = new Color(0.025f, 0.040f, 0.055f, 0.78f);

            _modalGroup = _modalRoot.GetComponent<CanvasGroup>();
            _modalGroup.alpha = 1f;

            // Spacious 1060x680 obsidian hairline inscription tablet
            GameObject frame = new GameObject("InscriptionTabletFrame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(_modalRoot.transform, false);
            RectTransform frameRt = frame.GetComponent<RectTransform>();
            frameRt.anchorMin = new Vector2(0.5f, 0.5f);
            frameRt.anchorMax = new Vector2(0.5f, 0.5f);
            frameRt.pivot = new Vector2(0.5f, 0.5f);
            frameRt.sizeDelta = new Vector2(1060f, 680f);
            frameRt.anchoredPosition = Vector2.zero;

            Image frameImg = frame.GetComponent<Image>();
            Sprite tabletSpr = _spLoreTablet != null ? _spLoreTablet : _spStonePanel;
            if (tabletSpr != null)
            {
                frameImg.sprite = tabletSpr;
                frameImg.type = tabletSpr.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                frameImg.color = Color.white;
            }
            else
            {
                frameImg.sprite = _spSolid;
                frameImg.color = new Color(0.055f, 0.075f, 0.095f, 0.96f);
            }

            // ZONE 1 (anchorY 0.87..0.95): Top Rune Diamond Crest (44x44, centered at y=0.91)
            GameObject iconObj = new GameObject("RunestoneIcon", typeof(RectTransform), typeof(Image));
            iconObj.transform.SetParent(frame.transform, false);
            RectTransform iconRt = iconObj.GetComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0.5f, 0.91f);
            iconRt.anchorMax = new Vector2(0.5f, 0.91f);
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.sizeDelta = new Vector2(44f, 44f);
            iconRt.anchoredPosition = Vector2.zero;
            _modalRunestoneIcon = iconObj.GetComponent<Image>();
            _modalRunestoneIcon.raycastTarget = false;
            if (_spIconRunestone != null)
            {
                _modalRunestoneIcon.sprite = _spIconRunestone;
                _modalRunestoneIcon.color = Color.white;
                _modalRunestoneIcon.preserveAspect = true;
            }
            else
            {
                _modalRunestoneIcon.color = new Color(0.341f, 0.702f, 0.667f, 0.92f);
            }

            // ZONE 2 (anchorY 0.78..0.86, padX = 56): Orhun Rune Ceremonial Header
            _modalRuneHeaderTmp = CreateZoneTmpText(
                frame.transform,
                "ModalRuneHeader",
                _fontOldTurkic != null ? _fontOldTurkic : _fontDisplay,
                minFontSize: 20f,
                maxFontSize: 28f,
                new Color(0.341f, 0.702f, 0.667f, 0.96f), // #57B3AA pale turquoise
                TextAlignmentOptions.Center,
                new Vector2(0f, 0.78f), new Vector2(1f, 0.86f),
                padX: 56f);

            // ZONE 3 (anchorY 0.69..0.77, padX = 56): Localized Title
            _modalTitleTmp = CreateZoneTmpText(
                frame.transform,
                "ModalTitle",
                _fontDisplay != null ? _fontDisplay : _fontBody,
                minFontSize: 24f,
                maxFontSize: 34f,
                new Color(0.875f, 0.769f, 0.549f, 1f), // #DFC48C warm antique gold
                TextAlignmentOptions.Center,
                new Vector2(0f, 0.69f), new Vector2(1f, 0.77f),
                padX: 56f);
            bool titleFontBold = _fontDisplay != null && _fontDisplay.name.IndexOf("Bold", System.StringComparison.OrdinalIgnoreCase) >= 0;
            _modalTitleTmp.fontStyle = titleFontBold ? FontStyles.Normal : FontStyles.Bold;
            _modalTitleTmp.characterSpacing = 3f;

            // ZONE 4 (anchorY 0.655..0.68, width 480px): Hairline Divider
            GameObject divObj = new GameObject("ModalDivider", typeof(RectTransform), typeof(Image));
            divObj.transform.SetParent(frame.transform, false);
            RectTransform divRt = divObj.GetComponent<RectTransform>();
            divRt.anchorMin = new Vector2(0.5f, 0.665f);
            divRt.anchorMax = new Vector2(0.5f, 0.665f);
            divRt.pivot = new Vector2(0.5f, 0.5f);
            divRt.sizeDelta = new Vector2(480f, _spDivider != null ? 16f : 2f);
            divRt.anchoredPosition = Vector2.zero;
            _modalDividerImage = divObj.GetComponent<Image>();
            _modalDividerImage.raycastTarget = false;
            if (_spDivider != null)
            {
                _modalDividerImage.sprite = _spDivider;
                _modalDividerImage.type = Image.Type.Simple;
                _modalDividerImage.preserveAspect = true;
                _modalDividerImage.color = Color.white;
            }
            else
            {
                _modalDividerImage.color = new Color(0.725f, 0.604f, 0.408f, 0.65f);
            }

            // ZONE 5 (anchorY 0.19..0.64, padX = 64 -> 932x306px): Inscription Body (Orhun & Wave-Decoded TR/EN)
            _modalBodyTmp = CreateZoneTmpText(
                frame.transform,
                "ModalBody",
                _fontBody != null ? _fontBody : _fontDisplay,
                minFontSize: 19f,
                maxFontSize: 25f,
                new Color(0.918f, 0.894f, 0.843f, 1f), // #EAE4D7 crisp readable parchment
                TextAlignmentOptions.Center,
                new Vector2(0f, 0.19f), new Vector2(1f, 0.64f),
                padX: 64f);
            _modalBodyTmp.lineSpacing = 8f;

            // ZONE 6 (anchorY 0.095, centered 260x52 -> 38.6px clear empty space below body!): Close Button
            _modalCloseButton = CreateStyledButton(
                frame.transform,
                "CloseInscriptionButton",
                new Vector2(0.5f, 0.095f), new Vector2(0.5f, 0.095f),
                Vector2.zero, new Vector2(260f, 52f),
                out _modalCloseBtnLabel);
            _modalCloseButton.onClick.AddListener(() =>
            {
                AudioManager audio = AudioManager.Instance;
                if (audio != null) audio.PlayUIClick();
                if (!SkipModalDecodeIfRunning())
                {
                    GameManager gm = GameManager.Instance;
                    if (gm != null) gm.CloseLoreSign();
                }
            });

            _modalRoot.SetActive(false);
        }

        private void BuildMemoryBanner()
        {
            if (_bannerRoot != null)
                return;

            _bannerRoot = new GameObject("MemoryAwakeningBanner", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            _bannerRoot.transform.SetParent(transform, false);

            RectTransform rt = _bannerRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(960f, 170f);
            rt.anchoredPosition = new Vector2(0f, 156f);

            Image bg = _bannerRoot.GetComponent<Image>();
            if (_spStonePanel != null)
            {
                bg.sprite = _spStonePanel;
                bg.type = _spStonePanel.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                bg.color = Color.white;
            }
            else
            {
                bg.color = new Color(0.055f, 0.075f, 0.095f, 0.92f);
            }
            bg.raycastTarget = false;

            _bannerGroup = _bannerRoot.GetComponent<CanvasGroup>();
            _bannerGroup.alpha = 0f;
            _bannerGroup.blocksRaycasts = false;
            _bannerGroup.interactable = false;

            // Subtle Göktürk header line
            _bannerRuneLineTmp = CreateZoneTmpText(
                _bannerRoot.transform,
                "BannerRuneHeader",
                _fontOldTurkic != null ? _fontOldTurkic : _fontDisplay,
                minFontSize: 16f,
                maxFontSize: 22f,
                new Color(0.341f, 0.702f, 0.667f, 0.94f),
                TextAlignmentOptions.Center,
                new Vector2(0f, 0.72f), new Vector2(1f, 0.92f),
                padX: 48f);

            // Main Valheim-decoded muscle-memory sentence
            _bannerMemoryTmp = CreateZoneTmpText(
                _bannerRoot.transform,
                "BannerMemoryQuote",
                _fontBody != null ? _fontBody : _fontDisplay,
                minFontSize: 18f,
                maxFontSize: 25f,
                new Color(0.95f, 0.91f, 0.80f, 1f),
                TextAlignmentOptions.Center,
                new Vector2(0f, 0.28f), new Vector2(1f, 0.72f),
                padX: 48f);

            // Subtle antique bronze combat hint
            _bannerHintTmp = CreateZoneTmpText(
                _bannerRoot.transform,
                "BannerCombatHint",
                _fontDisplay != null ? _fontDisplay : _fontBody,
                minFontSize: 15f,
                maxFontSize: 19f,
                new Color(0.831f, 0.690f, 0.416f, 0.96f),
                TextAlignmentOptions.Center,
                new Vector2(0f, 0.06f), new Vector2(1f, 0.26f),
                padX: 48f);

            _bannerRoot.SetActive(false);
        }

        private TextMeshProUGUI CreateZoneTmpText(
            Transform parent,
            string objName,
            TMP_FontAsset fontAsset,
            float minFontSize,
            float maxFontSize,
            Color color,
            TextAlignmentOptions align,
            Vector2 anchorMin,
            Vector2 anchorMax,
            float padX)
        {
            GameObject obj = new GameObject(objName, typeof(RectTransform), typeof(TextMeshProUGUI));
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = new Vector2(padX, 0f);
            rt.offsetMax = new Vector2(-padX, 0f);

            TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
            if (fontAsset != null)
                tmp.font = fontAsset;
            tmp.fontSize = maxFontSize;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = minFontSize;
            tmp.fontSizeMax = maxFontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.isRightToLeftText = false;
            tmp.richText = true;
            tmp.raycastTarget = false;
            return tmp;
        }

        private Button CreateStyledButton(
            Transform parent,
            string objName,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 anchoredPos,
            Vector2 sizeDelta,
            out TextMeshProUGUI label)
        {
            GameObject btnObj = new GameObject(objName, typeof(RectTransform), typeof(Image), typeof(Button));
            btnObj.transform.SetParent(parent, false);
            RectTransform rt = btnObj.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;

            Image img = btnObj.GetComponent<Image>();
            if (_spBtnIron != null)
            {
                img.sprite = _spBtnIron;
                img.type = _spBtnIron.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                img.color = Color.white;
            }
            else
            {
                img.sprite = _spSolid;
                img.color = new Color(0.085f, 0.110f, 0.135f, 0.96f);
            }

            Button btn = btnObj.GetComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.normalColor = new Color(0.95f, 0.95f, 0.97f, 1f);
            cb.highlightedColor = Color.white;
            cb.selectedColor = Color.white;
            cb.pressedColor = new Color(0.84f, 0.80f, 0.74f, 1f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            btn.colors = cb;

            TMP_FontAsset btnFont = _fontDisplay != null ? _fontDisplay : _fontBody;
            label = CreateZoneTmpText(
                btnObj.transform,
                "Label",
                btnFont,
                minFontSize: 16f,
                maxFontSize: 20f,
                new Color(0.953f, 0.925f, 0.855f, 1f),
                TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one,
                padX: 12f);
            bool btnFontBold = btnFont != null && btnFont.name.IndexOf("Bold", System.StringComparison.OrdinalIgnoreCase) >= 0;
            label.fontStyle = btnFontBold ? FontStyles.Normal : FontStyles.Bold;
            label.characterSpacing = 2.0f;

            return btn;
        }
    }
}
