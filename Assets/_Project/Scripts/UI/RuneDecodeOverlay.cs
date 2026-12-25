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
    /// Valheim / Tunic-inspired Göktürk (Noto Sans Old Turkic U+10C00..U+10C48) -> TR / EN wave decoding UI (v2.0 D13).
    /// Renders two distinct atmospheric experiences using Dynamic SDF TextMeshPro fonts (full UTF-32 support):
    /// 1. Inscription Tablet Modal (LoreReading state) with Stage 1 Ancient Runes (0.0-0.85s) -> Stage 2 Wave Decode (0.85-2.25s) + live TR/EN toggle.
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
        private const string RuneTurquoiseHex = "#68BFC4";
        private const string SparkGoldHex = "#DFAA5B";
        private const string TitleDecodedHex = "#F4E8CD";

        // Soft codepoint-per-line caps for top-to-bottom authentic Visual-RTL wrapping inside stone tablets
        private const int HeaderRtlMaxGlyphs = 40;
        private const int ModalBodyRtlMaxGlyphs = 32;
        private const int BannerBodyRtlMaxGlyphs = 42;

        // SDF Fonts (loaded cleanly from Resources/Fonts; Cinzel/Alegreya include NotoSansOldTurkic_SDF fallback!)
        private TMP_FontAsset _fontOldTurkic;
        private TMP_FontAsset _fontDisplay;
        private TMP_FontAsset _fontBody;

        // Shared Orhun sprites harvested from UI folder or runtime fallback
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
        private TextMeshProUGUI _modalRuneHeaderTmp;
        private TextMeshProUGUI _modalTitleTmp;
        private TextMeshProUGUI _modalBodyTmp;
        private TextMeshProUGUI _modalLangBtnLabel;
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
                Color c = data.runeColor;
                _modalRunestoneIcon.color = new Color(
                    Mathf.Clamp(c.r, 0.25f, 0.95f),
                    Mathf.Clamp(c.g, 0.35f, 0.95f),
                    Mathf.Clamp(c.b, 0.35f, 0.95f),
                    1f);
            }

            RefreshModalStaticLabels();
            RenderModalDecodeFrame(0f);

            _modalRoot.SetActive(true);
            _modalRoot.transform.SetAsLastSibling();
            if (_modalGroup != null)
                _modalGroup.alpha = 1f;

            AudioManager.Instance?.PlayRuneDecodeStart();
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
                        AudioManager.Instance?.PlayRuneDecodeTick();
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

                // Fade-in over 0.30s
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
                        AudioManager.Instance?.PlayRuneDecodeTick();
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
                // Replay a snappy 0.55s shimmer wave when switching TR <-> EN
                _modalElapsed = Mathf.Max(0f, runeHoldDuration - 0.12f);
                _modalDecodeFinished = false;
                RenderModalDecodeFrame(0f);
                AudioManager.Instance?.PlayRuneDecodeTick();
            }

            if (_bannerActive && _activeBannerData != null)
            {
                PrepareBannerGlyphStreams();
                RenderBannerDecodeFrame(ComputeDecodeProgress(_bannerElapsed));
            }
        }

        private void RefreshModalStaticLabels()
        {
            if (_modalLangBtnLabel != null)
            {
                _modalLangBtnLabel.text = LocalizationService.IsEnglish ? "LANG: EN / TR" : "DİL: TR / EN";
            }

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
                _fontDisplay = Resources.Load<TMP_FontAsset>("Fonts/Cinzel_Bold_SDF");
            if (_fontBody == null)
                _fontBody = Resources.Load<TMP_FontAsset>("Fonts/Alegreya_Regular_SDF");

            // Ensure runtime fallback link so Old Turkic supplementary-plane glyphs render seamlessly inside Cinzel/Alegreya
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
                    if (bg != null && (_spLoreTablet != null || _spStonePanel != null))
                    {
                        bg.sprite = _spLoreTablet != null ? _spLoreTablet : _spStonePanel;
                        bg.type = Image.Type.Sliced;
                        bg.color = new Color(0.92f, 0.94f, 0.96f, 0.96f);
                    }
                }
                if (_modalRunestoneIcon != null && _spIconRunestone != null)
                {
                    _modalRunestoneIcon.sprite = _spIconRunestone;
                    _modalRunestoneIcon.preserveAspect = true;
                }
            }

            if (_bannerRoot != null)
            {
                Image bg = _bannerRoot.GetComponent<Image>();
                if (bg != null && _spStonePanel != null)
                {
                    bg.sprite = _spStonePanel;
                    bg.type = Image.Type.Sliced;
                    bg.color = new Color(0.11f, 0.14f, 0.17f, 0.92f);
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
            dim.color = new Color(0.03f, 0.05f, 0.07f, 0.72f);

            _modalGroup = _modalRoot.GetComponent<CanvasGroup>();
            _modalGroup.alpha = 1f;

            // Stone tablet panel
            GameObject frame = new GameObject("InscriptionTabletFrame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(_modalRoot.transform, false);
            RectTransform frameRt = frame.GetComponent<RectTransform>();
            frameRt.anchorMin = new Vector2(0.5f, 0.5f);
            frameRt.anchorMax = new Vector2(0.5f, 0.5f);
            frameRt.sizeDelta = new Vector2(820f, 470f);
            frameRt.anchoredPosition = Vector2.zero;

            Image frameImg = frame.GetComponent<Image>();
            if (_spLoreTablet != null || _spStonePanel != null)
            {
                frameImg.sprite = _spLoreTablet != null ? _spLoreTablet : _spStonePanel;
                frameImg.type = Image.Type.Sliced;
                frameImg.color = new Color(0.92f, 0.94f, 0.96f, 0.97f);
            }
            else
            {
                frameImg.sprite = _spSolid;
                frameImg.color = new Color(0.09f, 0.12f, 0.15f, 0.96f);
            }

            // Subtle turquoise rune border accent line at top
            GameObject topAccent = new GameObject("TopRuneAccent", typeof(RectTransform), typeof(Image));
            topAccent.transform.SetParent(frame.transform, false);
            RectTransform topRt = topAccent.GetComponent<RectTransform>();
            topRt.anchorMin = new Vector2(0.08f, 1f);
            topRt.anchorMax = new Vector2(0.92f, 1f);
            topRt.sizeDelta = new Vector2(0f, 3f);
            topRt.anchoredPosition = new Vector2(0f, -18f);
            topAccent.GetComponent<Image>().color = new Color(0.28f, 0.62f, 0.65f, 0.75f);

            // Runestone Emblem
            GameObject iconObj = new GameObject("RunestoneIcon", typeof(RectTransform), typeof(Image));
            iconObj.transform.SetParent(frame.transform, false);
            RectTransform iconRt = iconObj.GetComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0.5f, 1f);
            iconRt.anchorMax = new Vector2(0.5f, 1f);
            iconRt.sizeDelta = new Vector2(44f, 44f);
            iconRt.anchoredPosition = new Vector2(0f, -48f);
            _modalRunestoneIcon = iconObj.GetComponent<Image>();
            if (_spIconRunestone != null)
            {
                _modalRunestoneIcon.sprite = _spIconRunestone;
                _modalRunestoneIcon.preserveAspect = true;
            }
            else
            {
                _modalRunestoneIcon.color = new Color(0.32f, 0.65f, 0.68f, 0.85f);
            }

            // Engraved Old Turkic Header Line (always shows original Orhun script subtly above title)
            _modalRuneHeaderTmp = CreateTmpText(
                frame.transform,
                "ModalRuneHeader",
                _fontOldTurkic != null ? _fontOldTurkic : _fontDisplay,
                20f,
                new Color(0.38f, 0.72f, 0.75f, 0.82f),
                TextAlignmentOptions.Center,
                new Vector2(0.08f, 1f), new Vector2(0.92f, 1f),
                new Vector2(0f, -88f), new Vector2(0f, 34f));

            // Decoded Main Title
            _modalTitleTmp = CreateTmpText(
                frame.transform,
                "ModalTitle",
                _fontDisplay != null ? _fontDisplay : _fontBody,
                30f,
                new Color(0.95f, 0.90f, 0.78f, 1f),
                TextAlignmentOptions.Center,
                new Vector2(0.08f, 1f), new Vector2(0.92f, 1f),
                new Vector2(0f, -126f), new Vector2(0f, 44f));

            // Orhun Divider
            GameObject divObj = new GameObject("ModalDivider", typeof(RectTransform), typeof(Image));
            divObj.transform.SetParent(frame.transform, false);
            RectTransform divRt = divObj.GetComponent<RectTransform>();
            divRt.anchorMin = new Vector2(0.14f, 1f);
            divRt.anchorMax = new Vector2(0.86f, 1f);
            divRt.sizeDelta = new Vector2(0f, _spDivider != null ? 16f : 2f);
            divRt.anchoredPosition = new Vector2(0f, -158f);
            Image divImg = divObj.GetComponent<Image>();
            if (_spDivider != null)
            {
                divImg.sprite = _spDivider;
                divImg.color = new Color(0.86f, 0.74f, 0.48f, 0.85f);
            }
            else
            {
                divImg.color = new Color(0.75f, 0.58f, 0.30f, 0.65f);
            }

            // Main Decoded Body Text (Alegreya SDF with NotoSansOldTurkic SDF fallback!)
            _modalBodyTmp = CreateTmpText(
                frame.transform,
                "ModalBody",
                _fontBody != null ? _fontBody : _fontDisplay,
                25f,
                new Color(0.93f, 0.89f, 0.80f, 1f),
                TextAlignmentOptions.Center,
                new Vector2(0.09f, 0.22f), new Vector2(0.91f, 0.64f),
                Vector2.zero, Vector2.zero);
            _modalBodyTmp.lineSpacing = 12f;

            // Footer: TR | EN Language Switch Button
            Button langBtn = CreateStyledButton(
                frame.transform,
                "LanguageToggleButton",
                new Vector2(0.28f, 0f), new Vector2(0.28f, 0f),
                new Vector2(0f, 44f), new Vector2(210f, 44f),
                new Color(0.16f, 0.22f, 0.26f, 0.95f),
                out _modalLangBtnLabel);
            langBtn.onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayUIClick();
                LocalizationService.ToggleLanguage();
            });

            // Footer: Close Button
            Button closeBtn = CreateStyledButton(
                frame.transform,
                "CloseInscriptionButton",
                new Vector2(0.72f, 0f), new Vector2(0.72f, 0f),
                new Vector2(0f, 44f), new Vector2(230f, 44f),
                new Color(0.24f, 0.19f, 0.13f, 0.96f),
                out _modalCloseBtnLabel);
            closeBtn.onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayUIClick();
                if (!SkipModalDecodeIfRunning())
                {
                    GameManager.Instance?.CloseLoreSign();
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
            rt.sizeDelta = new Vector2(880f, 152f);
            rt.anchoredPosition = new Vector2(0f, 138f);

            Image bg = _bannerRoot.GetComponent<Image>();
            if (_spStonePanel != null)
            {
                bg.sprite = _spStonePanel;
                bg.type = Image.Type.Sliced;
            }
            bg.color = new Color(0.08f, 0.11f, 0.14f, 0.90f);
            bg.raycastTarget = false;

            _bannerGroup = _bannerRoot.GetComponent<CanvasGroup>();
            _bannerGroup.alpha = 0f;
            _bannerGroup.blocksRaycasts = false;
            _bannerGroup.interactable = false;

            // Top turquoise hairline
            GameObject topLine = new GameObject("BannerTopAccent", typeof(RectTransform), typeof(Image));
            topLine.transform.SetParent(_bannerRoot.transform, false);
            RectTransform topRt = topLine.GetComponent<RectTransform>();
            topRt.anchorMin = new Vector2(0.10f, 1f);
            topRt.anchorMax = new Vector2(0.90f, 1f);
            topRt.sizeDelta = new Vector2(0f, 2f);
            topRt.anchoredPosition = new Vector2(0f, -10f);
            Image tlImg = topLine.GetComponent<Image>();
            tlImg.color = new Color(0.32f, 0.65f, 0.68f, 0.72f);
            tlImg.raycastTarget = false;

            // Subtle Göktürk header line
            _bannerRuneLineTmp = CreateTmpText(
                _bannerRoot.transform,
                "BannerRuneHeader",
                _fontOldTurkic != null ? _fontOldTurkic : _fontDisplay,
                18f,
                new Color(0.40f, 0.74f, 0.77f, 0.85f),
                TextAlignmentOptions.Center,
                new Vector2(0.06f, 1f), new Vector2(0.94f, 1f),
                new Vector2(0f, -30f), new Vector2(0f, 28f));

            // Main Valheim-decoded muscle-memory sentence
            _bannerMemoryTmp = CreateTmpText(
                _bannerRoot.transform,
                "BannerMemoryQuote",
                _fontBody != null ? _fontBody : _fontDisplay,
                24f,
                new Color(0.95f, 0.91f, 0.80f, 1f),
                TextAlignmentOptions.Center,
                new Vector2(0.05f, 0.28f), new Vector2(0.95f, 0.72f),
                Vector2.zero, Vector2.zero);

            // Subtle amber combat hint
            _bannerHintTmp = CreateTmpText(
                _bannerRoot.transform,
                "BannerCombatHint",
                _fontDisplay != null ? _fontDisplay : _fontBody,
                15f,
                new Color(0.86f, 0.66f, 0.34f, 0.94f),
                TextAlignmentOptions.Center,
                new Vector2(0.06f, 0f), new Vector2(0.94f, 0f),
                new Vector2(0f, 22f), new Vector2(0f, 24f));

            _bannerRoot.SetActive(false);
        }

        private TextMeshProUGUI CreateTmpText(
            Transform parent,
            string objName,
            TMP_FontAsset fontAsset,
            float fontSize,
            Color color,
            TextAlignmentOptions align,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 anchoredPos,
            Vector2 sizeDelta)
        {
            GameObject obj = new GameObject(objName, typeof(RectTransform), typeof(TextMeshProUGUI));
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;

            TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
            if (fontAsset != null)
                tmp.font = fontAsset;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.Normal;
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
            Color bgTint,
            out TextMeshProUGUI label)
        {
            GameObject btnObj = new GameObject(objName, typeof(RectTransform), typeof(Image), typeof(Button));
            btnObj.transform.SetParent(parent, false);
            RectTransform rt = btnObj.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;

            Image img = btnObj.GetComponent<Image>();
            if (_spBtnIron != null)
            {
                img.sprite = _spBtnIron;
                img.type = Image.Type.Sliced;
            }
            img.color = bgTint;

            Button btn = btnObj.GetComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.highlightedColor = new Color(1.15f, 1.12f, 1.05f, 1f);
            cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            btn.colors = cb;

            label = CreateTmpText(
                btnObj.transform,
                "Label",
                _fontDisplay != null ? _fontDisplay : _fontBody,
                16f,
                new Color(0.95f, 0.90f, 0.78f, 1f),
                TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);

            return btn;
        }
    }
}
