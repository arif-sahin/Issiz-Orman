using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using IssizOrman.Audio;
using IssizOrman.Data;
using IssizOrman.Player;

namespace IssizOrman.UI
{
    /// <summary>
    /// Unified Stylized Obsidian &amp; Hairline Bronze Settings Modal (AYARLAR / SETTINGS),
    /// opened from the single Settings item on both Main Menu and Pause Menu.
    /// Holds Language (TR / EN) selector + Music &amp; SFX sliders + Master Audio toggle,
    /// compatible with UI_Panel_ObsidianHairline / UI_Button_Hairline or procedural obsidian fallback.
    /// Strictly follows Guardrail #12 (explicit != null checks on all UnityEngine.Object references).
    /// </summary>
    public class DarkFantasyAudioModal : MonoBehaviour
    {
        // Stylized Obsidian & Hairline Bronze palette (#0E1318 matte obsidian + #B99A68 antique bronze)
        private static readonly Color BackdropScrimColor    = new Color(0.024f, 0.035f, 0.047f, 0.82f);
        private static readonly Color ObsidianSurfaceColor  = new Color(0.055f, 0.075f, 0.094f, 0.97f); // #0E1318
        private static readonly Color ObsidianButtonIdle    = new Color(0.078f, 0.102f, 0.129f, 0.95f); // #141A21
        private static readonly Color ObsidianButtonHover   = new Color(0.149f, 0.184f, 0.216f, 0.98f); // #262F37
        private static readonly Color ObsidianButtonActive  = new Color(0.133f, 0.161f, 0.184f, 0.98f); // #22292F
        private static readonly Color AntiqueBronzeColor    = new Color(0.725f, 0.604f, 0.408f, 1.00f); // #B99A68
        private static readonly Color AntiqueBronzeHairline = new Color(0.725f, 0.604f, 0.408f, 0.82f); // #B99A68 1.5px border
        private static readonly Color AntiqueBronzeMuted    = new Color(0.725f, 0.604f, 0.408f, 0.36f); // #B99A68 subtle idle border
        private static readonly Color ParchmentTextColor    = new Color(0.945f, 0.914f, 0.847f, 1.00f); // #F1E9D8
        private static readonly Color MutedSlateTextColor   = new Color(0.663f, 0.698f, 0.733f, 0.90f); // #A9B2BB

        private const float HairlineThickness = 1.5f;

        private TMP_Text _titleText;
        private TMP_Text _langSectionLabel;
        private TMP_Text _audioSectionLabel;
        private TMP_Text _trBtnLabel;
        private TMP_Text _enBtnLabel;
        private Button _trBtn;
        private Button _enBtn;
        private Image _trBtnBg;
        private Image _enBtnBg;
        private Image _trAccentLine;
        private Image _enAccentLine;
        private Image[] _trBorderEdges;
        private Image[] _enBorderEdges;
        private bool _usesSpriteButtons;
        private TMP_Text _muteBtnText;
        private TMP_Text _closeBtnText;
        private DarkFantasyAudioSlidersPanel _sliders;
        private PlayerController _playerController;
        private bool _isOpen;

        public bool IsOpen => _isOpen;

        public static DarkFantasyAudioModal Create(
            Transform canvasRoot,
            TMP_FontAsset displayFont,
            TMP_FontAsset bodyFont,
            Sprite panelSprite,
            Sprite btnSprite,
            Sprite dividerSprite,
            Sprite fillSprite,
            Sprite solidSprite)
        {
            GameObject overlay = new GameObject("SettingsModal");
            overlay.transform.SetParent(canvasRoot, false);
            overlay.transform.SetAsLastSibling();
            RectTransform ort = overlay.AddComponent<RectTransform>();
            ort.anchorMin = Vector2.zero;
            ort.anchorMax = Vector2.one;
            ort.offsetMin = Vector2.zero;
            ort.offsetMax = Vector2.zero;

            // Deep matte obsidian vignette backdrop (click outside card to dismiss)
            Image scrim = overlay.AddComponent<Image>();
            scrim.color = BackdropScrimColor;
            Button backdropBtn = overlay.AddComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;

            DarkFantasyAudioModal modal = overlay.AddComponent<DarkFantasyAudioModal>();
            backdropBtn.onClick.AddListener(modal.Close);
            modal.BuildCard(displayFont, bodyFont, panelSprite, btnSprite, dividerSprite, fillSprite, solidSprite);

            overlay.SetActive(false);
            return modal;
        }

        public void Open()
        {
            if (_isOpen) return;
            _isOpen = true;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();

            if (_playerController == null)
                _playerController = FindFirstObjectByType<PlayerController>();
            if (_playerController != null)
                _playerController.SetExternalModalState(true, Close);

            if (_sliders != null)
                _sliders.SyncFromAudioManager();

            RefreshLocalizedTexts();
            PlayClickSfx();
        }

        public void Close()
        {
            if (!_isOpen) return;
            _isOpen = false;

            if (_playerController != null)
                _playerController.SetExternalModalState(false, null);

            PlayClickSfx();
            gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            LocalizationService.OnLanguageChanged += HandleLanguageChanged;
            AudioManager am = AudioManager.Instance;
            if (am != null)
                am.OnMuteChanged += HandleMuteChanged;
            RefreshLocalizedTexts();
        }

        private void OnDisable()
        {
            LocalizationService.OnLanguageChanged -= HandleLanguageChanged;
            AudioManager am = AudioManager.Instance;
            if (am != null)
                am.OnMuteChanged -= HandleMuteChanged;
        }

        private void Update()
        {
            if (_isOpen && (_playerController == null || !_playerController.isActiveAndEnabled))
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.escapeKey.wasPressedThisFrame)
                    Close();
            }
        }

        private static void PlayClickSfx()
        {
            AudioManager am = AudioManager.Instance;
            if (am != null)
                am.PlayUIClick();
        }

        private void HandleLanguageChanged(GameLanguage _) => RefreshLocalizedTexts();
        private void HandleMuteChanged(bool _) => RefreshLocalizedTexts();

        private void RefreshLocalizedTexts()
        {
            bool en = LocalizationService.IsEnglish;
            AudioManager am = AudioManager.Instance;
            bool muted = am != null && am.IsMuted;

            if (_titleText != null)
                _titleText.text = en ? "SETTINGS" : "AYARLAR";

            if (_langSectionLabel != null)
                _langSectionLabel.text = en ? "LANGUAGE" : "DİL";

            if (_audioSectionLabel != null)
                _audioSectionLabel.text = en ? "AUDIO" : "SES";

            // Highlight active language with matte obsidian elevation + crisp #B99A68 antique bronze hairline
            Color activeAccent = AntiqueBronzeColor;
            Color idleAccent   = new Color(AntiqueBronzeColor.r, AntiqueBronzeColor.g, AntiqueBronzeColor.b, 0f);

            if (_usesSpriteButtons)
            {
                Color activeBg = new Color(1.00f, 0.97f, 0.90f, 1.00f);
                Color idleBg   = new Color(0.70f, 0.74f, 0.78f, 0.84f);
                if (_trBtnBg != null) _trBtnBg.color = !en ? activeBg : idleBg;
                if (_enBtnBg != null) _enBtnBg.color =  en ? activeBg : idleBg;
            }
            else
            {
                ApplyProceduralButtonState(_trBtn, isActive: !en);
                ApplyProceduralButtonState(_enBtn, isActive:  en);
            }

            if (_trBtnLabel != null) _trBtnLabel.color = !en ? ParchmentTextColor : MutedSlateTextColor;
            if (_enBtnLabel != null) _enBtnLabel.color =  en ? ParchmentTextColor : MutedSlateTextColor;
            if (_trAccentLine != null) _trAccentLine.color = !en ? activeAccent : idleAccent;
            if (_enAccentLine != null) _enAccentLine.color =  en ? activeAccent : idleAccent;

            SetBorderColor(_trBorderEdges, !en ? AntiqueBronzeColor : AntiqueBronzeMuted);
            SetBorderColor(_enBorderEdges,  en ? AntiqueBronzeColor : AntiqueBronzeMuted);

            if (_muteBtnText != null)
            {
                _muteBtnText.text = en
                    ? (muted ? "MASTER AUDIO  —  <color=#C97A6B>MUTED</color>" : "MASTER AUDIO  —  <color=#85CCC6>ON</color>")
                    : (muted ? "TÜM SESLER  —  <color=#C97A6B>KAPALI</color>" : "TÜM SESLER  —  <color=#85CCC6>AÇIK</color>");
            }

            if (_closeBtnText != null)
                _closeBtnText.text = en ? "CLOSE" : "KAPAT";
        }

        private void BuildCard(
            TMP_FontAsset displayFont,
            TMP_FontAsset bodyFont,
            Sprite panelSprite,
            Sprite btnSprite,
            Sprite dividerSprite,
            Sprite fillSprite,
            Sprite solidSprite)
        {
            const float cardWidth = 680f;
            const float cardHeight = 580f;
            const float contentWidth = 540f;

            GameObject card = new GameObject("SettingsModalCard");
            card.transform.SetParent(transform, false);
            RectTransform crt = card.AddComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(cardWidth, cardHeight);

            bool hasStyledPanelSprite = panelSprite != null && panelSprite != solidSprite;
            Image cardImg = card.AddComponent<Image>();
            cardImg.sprite = hasStyledPanelSprite ? panelSprite : solidSprite;
            cardImg.type = hasStyledPanelSprite ? Image.Type.Sliced : Image.Type.Simple;
            cardImg.color = hasStyledPanelSprite ? new Color(1f, 1f, 1f, 0.98f) : ObsidianSurfaceColor;

            // Render crisp 1.5px antique bronze (#B99A68) hairline frame when using procedural obsidian surface
            if (!hasStyledPanelSprite)
            {
                CreateHairlineBorder(crt, solidSprite, AntiqueBronzeHairline, HairlineThickness);
            }

            _usesSpriteButtons = btnSprite != null && btnSprite != solidSprite;

            // Chiseled bone-to-bronze title
            _titleText = CreateSectionLabel(card.transform, "Title", displayFont, 26f, 38f, 5.0f,
                TextAlignmentOptions.Center, new Vector2(0.5f, 0.895f), Vector2.zero, new Vector2(560f, 52f));
            _titleText.enableVertexGradient = true;
            _titleText.colorGradient = DarkFantasyUiHelpers.TitleBronzeGradient;

            // Crisp hairline divider under title
            PlaceDivider(card.transform, "TopDivider", dividerSprite, solidSprite, new Vector2(0.5f, 0.815f), contentWidth);

            // --- SECTION 1: LANGUAGE ---
            _langSectionLabel = CreateSectionLabel(card.transform, "LangHeader", displayFont, 15f, 18f, 3.0f,
                TextAlignmentOptions.MidlineLeft, new Vector2(0.5f, 0.755f), Vector2.zero, new Vector2(contentWidth, 30f));
            _langSectionLabel.color = new Color(AntiqueBronzeColor.r, AntiqueBronzeColor.g, AntiqueBronzeColor.b, 0.96f);

            const float langBtnWidth = 260f;
            const float langBtnHalfOffset = 140f; // 260 + 20 gap + 260 = 540 contentWidth

            _trBtn = CreateModalButton(card.transform, "LangTurkishBtn", btnSprite, solidSprite, displayFont, 16f, 21f,
                new Vector2(0.5f, 0.665f), new Vector2(-langBtnHalfOffset, 0f), new Vector2(langBtnWidth, 52f),
                includeBottomAccent: true, out _trBtnLabel, out _trBtnBg, out _trAccentLine, out _trBorderEdges);
            _trBtnLabel.text = "TÜRKÇE";
            _trBtn.onClick.AddListener(() =>
            {
                PlayClickSfx();
                LocalizationService.SetLanguage(GameLanguage.Turkish);
                RefreshLocalizedTexts();
            });

            _enBtn = CreateModalButton(card.transform, "LangEnglishBtn", btnSprite, solidSprite, displayFont, 16f, 21f,
                new Vector2(0.5f, 0.665f), new Vector2(langBtnHalfOffset, 0f), new Vector2(langBtnWidth, 52f),
                includeBottomAccent: true, out _enBtnLabel, out _enBtnBg, out _enAccentLine, out _enBorderEdges);
            _enBtnLabel.text = "ENGLISH";
            _enBtn.onClick.AddListener(() =>
            {
                PlayClickSfx();
                LocalizationService.SetLanguage(GameLanguage.English);
                RefreshLocalizedTexts();
            });

            // Mid hairline divider
            PlaceDivider(card.transform, "MidDivider", dividerSprite, solidSprite, new Vector2(0.5f, 0.575f), contentWidth);

            // --- SECTION 2: AUDIO ---
            _audioSectionLabel = CreateSectionLabel(card.transform, "AudioHeader", displayFont, 15f, 18f, 3.0f,
                TextAlignmentOptions.MidlineLeft, new Vector2(0.5f, 0.515f), Vector2.zero, new Vector2(contentWidth, 30f));
            _audioSectionLabel.color = new Color(AntiqueBronzeColor.r, AntiqueBronzeColor.g, AntiqueBronzeColor.b, 0.96f);

            _sliders = DarkFantasyAudioSlidersPanel.Create(
                card.transform, "SettingsAudioSliders", bodyFont, solidSprite,
                fillSprite != null ? fillSprite : solidSprite, solidSprite,
                new Vector2(0.5f, 0.39f), new Vector2(0.5f, 0.39f), new Vector2(0.5f, 0.5f),
                Vector2.zero, width: contentWidth, compact: false);
            UpgradeSliderTypography(_sliders, contentWidth);

            Button muteBtn = CreateModalButton(card.transform, "MuteAllButton", btnSprite, solidSprite, displayFont, 16f, 21f,
                new Vector2(0.5f, 0.235f), Vector2.zero, new Vector2(contentWidth, 52f),
                includeBottomAccent: false, out _muteBtnText, out _, out _, out _);
            muteBtn.onClick.AddListener(() =>
            {
                AudioManager am = AudioManager.Instance;
                if (am == null) return;
                am.ToggleMute();
                if (!am.IsMuted) am.PlayUIClick();
                RefreshLocalizedTexts();
            });

            // Footer Close button
            Button closeBtn = CreateModalButton(card.transform, "CloseSettingsButton", btnSprite, solidSprite, displayFont, 16f, 20f,
                new Vector2(0.5f, 0.105f), Vector2.zero, new Vector2(240f, 52f),
                includeBottomAccent: false, out _closeBtnText, out _, out _, out _);
            closeBtn.onClick.AddListener(Close);
        }

        private static void UpgradeSliderTypography(DarkFantasyAudioSlidersPanel slidersPanel, float width)
        {
            if (slidersPanel == null) return;

            if (slidersPanel.transform is RectTransform panelRt)
            {
                panelRt.sizeDelta = new Vector2(width, 96f);
            }

            string[] rowNames = { "MusicRow", "SfxRow" };
            float[] rowY = { 27f, -27f };

            for (int i = 0; i < rowNames.Length; i++)
            {
                Transform rowTf = slidersPanel.transform.Find(rowNames[i]);
                if (rowTf == null) continue;

                if (rowTf is RectTransform rowRt)
                {
                    rowRt.anchoredPosition = new Vector2(0f, rowY[i]);
                    rowRt.sizeDelta = new Vector2(0f, 42f);
                }

                Transform lblTf = rowTf.Find("Label");
                if (lblTf != null)
                {
                    if (lblTf is RectTransform lrt)
                    {
                        lrt.sizeDelta = new Vector2(124f, 0f);
                    }
                    TMP_Text lblTmp = lblTf.GetComponent<TMP_Text>();
                    if (lblTmp != null)
                    {
                        lblTmp.fontSize = 20f;
                        lblTmp.enableAutoSizing = true;
                        lblTmp.fontSizeMin = 16f;
                        lblTmp.fontSizeMax = 20f;
                        lblTmp.characterSpacing = 1.5f;
                        lblTmp.textWrappingMode = TextWrappingModes.NoWrap;
                        lblTmp.overflowMode = TextOverflowModes.Ellipsis;
                        lblTmp.color = new Color(0.894f, 0.910f, 0.925f, 1f); // #E4E8EC
                    }
                }

                Transform valTf = rowTf.Find("Value");
                if (valTf != null)
                {
                    if (valTf is RectTransform vrt)
                    {
                        vrt.sizeDelta = new Vector2(70f, 0f);
                    }
                    TMP_Text valTmp = valTf.GetComponent<TMP_Text>();
                    if (valTmp != null)
                    {
                        valTmp.fontSize = 20f;
                        valTmp.enableAutoSizing = true;
                        valTmp.fontSizeMin = 16f;
                        valTmp.fontSizeMax = 20f;
                        valTmp.textWrappingMode = TextWrappingModes.NoWrap;
                        valTmp.overflowMode = TextOverflowModes.Ellipsis;
                        valTmp.color = ParchmentTextColor;
                    }
                }

                Transform slTf = rowTf.Find("Slider");
                if (slTf is RectTransform srt)
                {
                    srt.offsetMin = new Vector2(132f, -12f);
                    srt.offsetMax = new Vector2(-78f, 12f);
                }
            }
        }

        private static TMP_Text CreateSectionLabel(
            Transform parent,
            string name,
            TMP_FontAsset font,
            float minSize,
            float maxSize,
            float spacing,
            TextAlignmentOptions align,
            Vector2 anchor,
            Vector2 anchoredPos,
            Vector2 dims)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = dims;

            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = maxSize;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = minSize;
            tmp.fontSizeMax = maxSize;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.characterSpacing = spacing;
            bool fBold = font != null && font.name.IndexOf("Bold", System.StringComparison.OrdinalIgnoreCase) >= 0;
            tmp.fontStyle = fBold ? FontStyles.Normal : FontStyles.Bold;
            tmp.alignment = align;
            tmp.color = ParchmentTextColor;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void PlaceDivider(
            Transform parent,
            string name,
            Sprite dividerSprite,
            Sprite solidSprite,
            Vector2 anchor,
            float width)
        {
            bool hasDividerSprite = dividerSprite != null && dividerSprite != solidSprite;
            GameObject divGo = new GameObject(name);
            divGo.transform.SetParent(parent, false);
            RectTransform drt = divGo.AddComponent<RectTransform>();
            drt.anchorMin = anchor;
            drt.anchorMax = anchor;
            drt.pivot = new Vector2(0.5f, 0.5f);
            drt.sizeDelta = new Vector2(width, hasDividerSprite ? 10f : HairlineThickness);

            Image dImg = divGo.AddComponent<Image>();
            dImg.sprite = hasDividerSprite ? dividerSprite : solidSprite;
            dImg.color = hasDividerSprite
                ? new Color(AntiqueBronzeColor.r, AntiqueBronzeColor.g, AntiqueBronzeColor.b, 0.85f)
                : new Color(AntiqueBronzeColor.r, AntiqueBronzeColor.g, AntiqueBronzeColor.b, 0.52f);
            dImg.raycastTarget = false;
        }

        private static Button CreateModalButton(
            Transform parent,
            string name,
            Sprite btnSprite,
            Sprite solidSprite,
            TMP_FontAsset font,
            float minFontSize,
            float maxFontSize,
            Vector2 anchor,
            Vector2 anchoredPos,
            Vector2 size,
            bool includeBottomAccent,
            out TMP_Text label,
            out Image bgImg,
            out Image accentLine,
            out Image[] borderEdges)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            bool hasStyledBtnSprite = btnSprite != null && btnSprite != solidSprite;
            bgImg = go.AddComponent<Image>();
            bgImg.sprite = hasStyledBtnSprite ? btnSprite : solidSprite;
            bgImg.type = hasStyledBtnSprite ? Image.Type.Sliced : Image.Type.Simple;
            bgImg.color = hasStyledBtnSprite ? new Color(0.95f, 0.96f, 0.98f, 0.96f) : Color.white;

            borderEdges = hasStyledBtnSprite
                ? null
                : CreateHairlineBorder(rt, solidSprite, AntiqueBronzeHairline, HairlineThickness);

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            ColorBlock cb = btn.colors;
            if (hasStyledBtnSprite)
            {
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1.00f, 0.95f, 0.84f, 1.00f);
                cb.pressedColor = new Color(0.76f, 0.69f, 0.56f, 1.00f);
                cb.selectedColor = new Color(1.00f, 0.97f, 0.90f, 1.00f);
            }
            else
            {
                cb.normalColor = ObsidianButtonIdle;
                cb.highlightedColor = ObsidianButtonHover;
                cb.pressedColor = ObsidianSurfaceColor;
                cb.selectedColor = ObsidianButtonActive;
            }
            cb.fadeDuration = 0.08f;
            btn.colors = cb;

            accentLine = null;
            if (includeBottomAccent)
            {
                GameObject accentGo = new GameObject("ActiveBronzeAccent");
                accentGo.transform.SetParent(go.transform, false);
                RectTransform art = accentGo.AddComponent<RectTransform>();
                art.anchorMin = new Vector2(0f, 0f);
                art.anchorMax = new Vector2(1f, 0f);
                art.pivot = new Vector2(0.5f, 0f);
                art.offsetMin = new Vector2(10f, 1.5f);
                art.offsetMax = new Vector2(-10f, 1.5f + HairlineThickness);
                accentLine = accentGo.AddComponent<Image>();
                accentLine.sprite = solidSprite;
                accentLine.color = AntiqueBronzeColor;
                accentLine.raycastTarget = false;
            }

            GameObject lblGo = new GameObject("Label");
            lblGo.transform.SetParent(go.transform, false);
            RectTransform lrt = lblGo.AddComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(12f, 4f);
            lrt.offsetMax = new Vector2(-12f, -4f);

            label = lblGo.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.fontSize = maxFontSize;
            label.enableAutoSizing = true;
            label.fontSizeMin = minFontSize;
            label.fontSizeMax = maxFontSize;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.characterSpacing = 2.2f;
            bool lblBold = font != null && font.name.IndexOf("Bold", System.StringComparison.OrdinalIgnoreCase) >= 0;
            label.fontStyle = lblBold ? FontStyles.Normal : FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.color = ParchmentTextColor;
            label.raycastTarget = false;

            return btn;
        }

        private static Image[] CreateHairlineBorder(RectTransform parent, Sprite solidSprite, Color color, float thickness)
        {
            Image[] edges = new Image[4];
            edges[0] = CreateBorderEdge(parent, "BorderTop", solidSprite, color,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero);
            edges[1] = CreateBorderEdge(parent, "BorderBottom", solidSprite, color,
                new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness));
            edges[2] = CreateBorderEdge(parent, "BorderLeft", solidSprite, color,
                new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f));
            edges[3] = CreateBorderEdge(parent, "BorderRight", solidSprite, color,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-thickness, 0f), Vector2.zero);
            return edges;
        }

        private static Image CreateBorderEdge(
            RectTransform parent,
            string name,
            Sprite solidSprite,
            Color color,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax)
        {
            GameObject edgeGo = new GameObject(name);
            edgeGo.transform.SetParent(parent, false);
            RectTransform rt = edgeGo.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            Image img = edgeGo.AddComponent<Image>();
            img.sprite = solidSprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static void ApplyProceduralButtonState(Button btn, bool isActive)
        {
            if (btn == null) return;
            ColorBlock cb = btn.colors;
            cb.normalColor = isActive ? ObsidianButtonActive : ObsidianButtonIdle;
            cb.selectedColor = isActive ? ObsidianButtonActive : ObsidianButtonIdle;
            cb.highlightedColor = ObsidianButtonHover;
            cb.pressedColor = ObsidianSurfaceColor;
            btn.colors = cb;
        }

        private static void SetBorderColor(Image[] edges, Color color)
        {
            if (edges == null) return;
            for (int i = 0; i < edges.Length; i++)
            {
                if (edges[i] != null)
                    edges[i].color = color;
            }
        }
    }
}
