using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using IssizOrman.Data;

namespace IssizOrman.UI
{
    /// <summary>
    /// Elevates the live UI Canvas across BOTH PF_GameUICanvas (Demo) and ForestCanvas (ForestPath_Main)
    /// into cohesive matte-obsidian + antique-bronze hairline Stylized Dark-Fantasy UI (V3):
    /// - Enforces CanvasScaler Expand mode (1920x1080) so 16:9, 16:10, 4:3, narrow Editor panes,
    ///   and 21:9 ultrawide NEVER crop UI off any edge.
    /// - Full-bleed Title Screen with ONE silky quadratic atmospheric left scrim (zero vertical seam),
    ///   optically centered Börü crest + ISSIZ ORMAN + filigree divider + VerticalLayoutGroup menu stack.
    /// - Safe-padded HUD (>=32px from all edges) with compact geometric Börü crest, angular HP/Dash bars,
    ///   hairline horizon compass, wrapped Top-Right objective, and 82x82 obsidian belt slots.
    /// - Zero-overflow matte obsidian hairline modals across Settings, Pause, Satchel, Kut Shrine,
    ///   Rune Inscription, and End Screen.
    /// </summary>
    [DefaultExecutionOrder(25)]
    public class DarkFantasyHudSkin : MonoBehaviour
    {
        [Header("Data-Driven Identity (Title & Biome Agnostic)")]
        public GameIdentitySO gameIdentity;

        [Header("TMP SDF Fonts")]
        public TMP_FontAsset displayFontSdf;
        public TMP_FontAsset bodyFontSdf;
        public TMP_FontAsset oldTurkicFontSdf;

        [Header("Turkic Dark-Fantasy UI Kit v2 / v3 Core Sprites")]
        public Sprite medallionTurkicBoru;
        public Sprite hudBarFrameIron;
        public Sprite barFillOxblood;
        public Sprite barFillStamina;
        public Sprite barFillDamageTrail;
        public Sprite panelSmokedLeather;
        public Sprite slotForgedIron;
        public Sprite promptPillLeather;
        public Sprite dividerFiligree;
        public Sprite hoverBrushWash;
        public Sprite compassBackdrop;
        public Sprite iconFlask;
        public Sprite iconWolfFang;
        public Sprite iconRunestone;

        [Header("Stylized Dark-Fantasy UI Kit v3 Extended Sprites (Optional)")]
        public Sprite cardSubtleSprite;
        public Sprite cardActiveSprite;
        public Sprite buttonHairlineSprite;
        public Sprite diamondMarkerSprite;
        public Sprite iconBlessingWolf;
        public Sprite iconBlessingWind;
        public Sprite iconBlessingKut;
        public Sprite iconRuneDiamond;

        private readonly List<DarkFantasyUiHelpers.TextMirror> _mirrors = new List<DarkFantasyUiHelpers.TextMirror>(64);
        private DarkFantasyAudioModal _settingsModal;
        private Slider _hpSlider;
        private Image _damageTrailImage;
        private float _displayedTrailValue = 1f;
        private float _trailHoldTimer;
        private Texture2D _softScrimTex;
        private Sprite _softScrimSprite;
        private Sprite _runtimeWhiteSprite;
        private bool _applied;

        private void Start()
        {
            if (_applied) return;
            _applied = true;

            EnforceMultiAspectCanvasScaler();

            Texture2D wt = Texture2D.whiteTexture;
            _runtimeWhiteSprite = Sprite.Create(wt, new Rect(0f, 0f, wt.width, wt.height), new Vector2(0.5f, 0.5f), 100f);

            ForwardSpritesToRuneOverlay();
            ApplyMainMenuSkin();
            ApplyGameplayHudSkin();
            ApplyModalPanelsSkin();
            DarkFantasyUiHelpers.SyncAllMirrors(_mirrors, gameIdentity, force: true);
        }

        private void OnEnable()
        {
            LocalizationService.OnLanguageChanged += HandleLanguageChanged;
        }

        private void OnDisable()
        {
            LocalizationService.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void OnDestroy()
        {
            if (_runtimeWhiteSprite != null) { Destroy(_runtimeWhiteSprite); _runtimeWhiteSprite = null; }
            if (_softScrimSprite != null)    { Destroy(_softScrimSprite);    _softScrimSprite = null; }
            if (_softScrimTex != null)       { Destroy(_softScrimTex);       _softScrimTex = null; }
        }

        private void HandleLanguageChanged(GameLanguage _)
        {
            DarkFantasyUiHelpers.SyncAllMirrors(_mirrors, gameIdentity, force: true);
        }

        private void LateUpdate()
        {
            DarkFantasyUiHelpers.SyncAllMirrors(_mirrors, gameIdentity, force: false);
            UpdateDamageTrail();
        }

        private void EnforceMultiAspectCanvasScaler()
        {
            CanvasScaler scaler = GetComponent<CanvasScaler>();
            if (scaler == null) return;

            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }

        private void ForwardSpritesToRuneOverlay()
        {
            RuneDecodeOverlay runeOverlay = GetComponent<RuneDecodeOverlay>();
            if (runeOverlay == null) return;

            Sprite panelSpr = panelSmokedLeather;
            Sprite btnSpr = DarkFantasyUiHelpers.PickValidSprite(buttonHairlineSprite, slotForgedIron, panelSmokedLeather);
            Sprite runeSpr = DarkFantasyUiHelpers.PickValidSprite(iconRuneDiamond, iconRunestone);
            runeOverlay.ProvideThemeSprites(panelSpr, panelSpr, btnSpr, dividerFiligree, runeSpr);
        }

        private Sprite ResolveMedallionSprite()
        {
            if (medallionTurkicBoru != null) return medallionTurkicBoru;
            if (gameIdentity != null && gameIdentity.medallionSprite != null) return gameIdentity.medallionSprite;
            return null;
        }

        private void PlaceMedallion(Transform parent, string objName, Vector2 anchor, Vector2 pivot, Vector2 pos, float size, bool asLastSibling)
        {
            Sprite active = ResolveMedallionSprite();
            if (active == null || parent == null) return;

            Transform existing = parent.Find(objName);
            GameObject med = existing != null ? existing.gameObject : new GameObject(objName);
            if (existing == null)
            {
                med.transform.SetParent(parent, false);
                med.AddComponent<RectTransform>();
                med.AddComponent<Image>();
            }
            if (asLastSibling) med.transform.SetAsLastSibling();

            RectTransform mrt = med.GetComponent<RectTransform>();
            mrt.anchorMin = anchor;
            mrt.anchorMax = anchor;
            mrt.pivot = pivot;
            mrt.anchoredPosition = pos;
            mrt.sizeDelta = new Vector2(size, size);

            Image mImg = med.GetComponent<Image>();
            mImg.sprite = active;
            mImg.color = Color.white;
            mImg.preserveAspect = true;
            mImg.raycastTarget = false;
        }

        private void ApplyMainMenuSkin()
        {
            Transform menuPanel = transform.Find("MainMenuPanel");
            if (menuPanel == null) return;

            // Ensure MainMenuPanel itself always stretches edge-to-edge (eliminates far-left 0..5% seam!)
            if (menuPanel is RectTransform mprt)
            {
                mprt.anchorMin = Vector2.zero;
                mprt.anchorMax = Vector2.one;
                mprt.pivot = new Vector2(0.5f, 0.5f);
                mprt.offsetMin = Vector2.zero;
                mprt.offsetMax = Vector2.zero;
            }

            // Prevent ForestUIManager.LayoutMainMenuCard from overwriting our V3 layout on language/save change
            ForestUIManager uiMgr = GetComponent<ForestUIManager>();
            if (uiMgr != null)
            {
                uiMgr.ExternalMainMenuManaged = true;
            }

            // 1. Hide ALL legacy scrims/vignettes/backdrops and create ONE full-bleed silky atmospheric gradient!
            ApplySilkyLeftAtmosphericScrim(menuPanel);

            Transform legacyCard = menuPanel.Find("TitleCard");
            Transform sourceContainer = legacyCard != null ? legacyCard : menuPanel;

            // Hide ALL clutter text & extra buttons
            HideAny(menuPanel, "MainMenuControlsHint", "MainMenuVersionStamp", "WhisperControls", "MainMenuBottomScrim");
            HideAny(sourceContainer, "TitleSub", "Subtitle", "SaveSummaryText", "MainMenuLangButton", "TitleDiamondCap", "MenuActionSeparator");

            // 2. Clean Left-Column Editorial Container (x = 96..576, width 480px, centered vertically around y = +20)
            Transform colTf = menuPanel.Find("MainMenuLeftColumn");
            GameObject colGo;
            if (colTf == null)
            {
                colGo = new GameObject("MainMenuLeftColumn");
                colGo.transform.SetParent(menuPanel, false);
                colGo.AddComponent<RectTransform>();
            }
            else
            {
                colGo = colTf.gameObject;
            }
            RectTransform colRt = colGo.GetComponent<RectTransform>();
            colRt.anchorMin = new Vector2(0f, 0.5f);
            colRt.anchorMax = new Vector2(0f, 0.5f);
            colRt.pivot = new Vector2(0f, 0.5f);
            colRt.anchoredPosition = new Vector2(96f, 20f);
            colRt.sizeDelta = new Vector2(480f, 700f);

            // 2a. Geometric Börü Crest optically centered right above ISSIZ ORMAN
            PlaceMedallion(colGo.transform, "TurkicMedallionCrest", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -10f), 124f, false);

            // 2b. Chiseled Game Title (centered horizontally in 480px column)
            Transform mainTf = FindAny(sourceContainer, "TitleMain", "Title");
            if (mainTf == null) mainTf = FindAny(menuPanel, "TitleMain", "Title");
            if (mainTf != null)
            {
                mainTf.SetParent(colGo.transform, false);
                if (mainTf is RectTransform trt)
                {
                    trt.anchorMin = new Vector2(0.5f, 1f);
                    trt.anchorMax = new Vector2(0.5f, 1f);
                    trt.pivot = new Vector2(0.5f, 1f);
                    trt.anchoredPosition = new Vector2(0f, -150f);
                    trt.sizeDelta = new Vector2(480f, 88f);
                }
                var tmp = DarkFantasyUiHelpers.AttachTmpMirror(
                    _mirrors,
                    mainTf.GetComponent<Text>(),
                    displayFontSdf,
                    64f,
                    TextAlignmentOptions.Center,
                    Color.white,
                    spacing: 5f,
                    bold: true,
                    followLegacyColor: false,
                    wrap: false,
                    autoSize: true,
                    minFontSize: 44f,
                    overflow: TextOverflowModes.Overflow);
                if (tmp != null)
                {
                    tmp.enableVertexGradient = true;
                    tmp.colorGradient = DarkFantasyUiHelpers.TitleBronzeGradient;
                    DarkFantasyUiHelpers.MarkMirrorIdentity(_mirrors, tmp, isTitle: true);
                }
            }

            // 2c. Hairline Bronze Divider with Turquoise Tamga Diamond (centered under title)
            Transform divTf = FindAny(sourceContainer, "TitleDivider");
            if (divTf == null) divTf = FindAny(menuPanel, "TitleDivider");
            if (divTf == null && dividerFiligree != null)
            {
                GameObject dGo = new GameObject("TitleDivider");
                dGo.transform.SetParent(colGo.transform, false);
                dGo.AddComponent<RectTransform>();
                Image dImgNew = dGo.AddComponent<Image>();
                dImgNew.raycastTarget = false;
                divTf = dGo.transform;
            }
            if (divTf != null)
            {
                divTf.SetParent(colGo.transform, false);
                if (divTf is RectTransform drt)
                {
                    drt.anchorMin = new Vector2(0.5f, 1f);
                    drt.anchorMax = new Vector2(0.5f, 1f);
                    drt.pivot = new Vector2(0.5f, 1f);
                    drt.anchoredPosition = new Vector2(0f, -248f);
                    drt.sizeDelta = new Vector2(380f, 22f);
                }
                Image dImg = divTf.GetComponent<Image>();
                if (dImg != null && dividerFiligree != null)
                {
                    dImg.sprite = dividerFiligree;
                    dImg.type = Image.Type.Simple;
                    dImg.preserveAspect = true;
                    dImg.color = Color.white;
                }
            }

            // 2d. Dynamic VerticalLayoutGroup Menu Stack (automatically collapses gap when ContinueButton is inactive!)
            Transform stackTf = colGo.transform.Find("MenuItemsStack");
            GameObject stackGo;
            if (stackTf == null)
            {
                stackGo = new GameObject("MenuItemsStack");
                stackGo.transform.SetParent(colGo.transform, false);
                stackGo.AddComponent<RectTransform>();
            }
            else
            {
                stackGo = stackTf.gameObject;
            }
            RectTransform stackRt = stackGo.GetComponent<RectTransform>();
            stackRt.anchorMin = new Vector2(0.5f, 1f);
            stackRt.anchorMax = new Vector2(0.5f, 1f);
            stackRt.pivot = new Vector2(0.5f, 1f);
            stackRt.anchoredPosition = new Vector2(0f, -296f);
            stackRt.sizeDelta = new Vector2(440f, 380f);

            VerticalLayoutGroup vlg = stackGo.GetComponent<VerticalLayoutGroup>();
            if (vlg == null) vlg = stackGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 14f;
            vlg.padding = new RectOffset(0, 0, 0, 0);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;

            // Collect and re-parent active menu buttons in EXACT logical order
            Transform continueTf = FindMenuButton(sourceContainer, menuPanel, "ContinueButton");
            Transform startTf    = FindMenuButton(sourceContainer, menuPanel, "StartButton");
            Transform settingsTf = FindMenuButton(sourceContainer, menuPanel, "MainMenuMuteButton", "MuteAudioButton");
            Transform quitTf     = FindMenuButton(sourceContainer, menuPanel, "QuitButton");

            StyleMainMenuRow(continueTf, stackGo.transform, isPrimary: true, isSettings: false);
            StyleMainMenuRow(startTf,    stackGo.transform, isPrimary: true, isSettings: false);
            StyleMainMenuRow(settingsTf, stackGo.transform, isPrimary: false, isSettings: true);
            StyleMainMenuRow(quitTf,     stackGo.transform, isPrimary: false, isSettings: false);

            // Disable legacy TitleCard shell now that its elements live cleanly in MainMenuLeftColumn
            if (legacyCard != null)
            {
                legacyCard.gameObject.SetActive(false);
            }

            // Route single Main Menu Settings button -> Unified AYARLAR / SETTINGS modal!
            if (settingsTf != null)
            {
                Button settingsBtn = settingsTf.GetComponent<Button>();
                if (settingsBtn != null)
                {
                    settingsBtn.onClick.RemoveAllListeners();
                    settingsBtn.onClick.AddListener(OpenSettingsModal);
                }
            }
        }

        private void StyleMainMenuRow(Transform btnTf, Transform stackParent, bool isPrimary, bool isSettings)
        {
            if (btnTf == null || stackParent == null) return;

            btnTf.SetParent(stackParent, false);
            btnTf.SetAsLastSibling();

            if (btnTf is RectTransform rt)
            {
                rt.anchorMin = new Vector2(0.5f, 1f);
                rt.anchorMax = new Vector2(0.5f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(420f, 58f);
            }

            // Completely frameless button: transparent hit target, zero rectangular box!
            Button btn = btnTf.GetComponent<Button>();
            if (btn != null)
            {
                btn.transition = Selectable.Transition.None;
            }
            Image rootImg = btnTf.GetComponent<Image>();
            if (rootImg != null)
            {
                rootImg.sprite = null;
                rootImg.color = new Color(1f, 1f, 1f, 0f);
                rootImg.raycastTarget = true;
            }

            // Subtle hairline hover wash behind centered row
            Transform washTf = btnTf.Find("HoverWash");
            Image washImg;
            if (washTf == null)
            {
                GameObject wGo = new GameObject("HoverWash");
                wGo.transform.SetParent(btnTf, false);
                wGo.transform.SetSiblingIndex(0);
                wGo.AddComponent<RectTransform>();
                washImg = wGo.AddComponent<Image>();
            }
            else
            {
                washImg = washTf.GetComponent<Image>();
                washTf.SetSiblingIndex(0);
            }
            RectTransform wrt = washImg.rectTransform;
            wrt.anchorMin = new Vector2(0.04f, 0.04f);
            wrt.anchorMax = new Vector2(0.96f, 0.96f);
            wrt.pivot = new Vector2(0.5f, 0.5f);
            wrt.offsetMin = Vector2.zero;
            wrt.offsetMax = Vector2.zero;
            washImg.sprite = hoverBrushWash != null ? hoverBrushWash : _runtimeWhiteSprite;
            washImg.type = Image.Type.Simple;
            washImg.preserveAspect = false;
            washImg.raycastTarget = false;

            // Crisp turquoise diamond pip revealed on active/hover row (matches ui_concept_mainmenu_v2!)
            Transform accentTf = btnTf.Find("AccentBar");
            Image pipImg;
            if (accentTf == null)
            {
                GameObject pGo = new GameObject("AccentBar");
                pGo.transform.SetParent(btnTf, false);
                pGo.transform.SetSiblingIndex(1);
                pGo.AddComponent<RectTransform>();
                pipImg = pGo.AddComponent<Image>();
            }
            else
            {
                pipImg = accentTf.GetComponent<Image>();
                accentTf.SetSiblingIndex(1);
            }
            RectTransform prt = pipImg.rectTransform;
            prt.anchorMin = new Vector2(0f, 0.5f);
            prt.anchorMax = new Vector2(0f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = new Vector2(24f, 0f);
            if (diamondMarkerSprite != null)
            {
                prt.sizeDelta = new Vector2(18f, 18f);
                prt.localRotation = Quaternion.identity;
                pipImg.sprite = diamondMarkerSprite;
                pipImg.preserveAspect = true;
            }
            else
            {
                prt.sizeDelta = new Vector2(12f, 12f);
                prt.localRotation = Quaternion.Euler(0f, 0f, 45f);
                pipImg.sprite = _runtimeWhiteSprite;
                pipImg.preserveAspect = false;
            }
            pipImg.raycastTarget = false;

            // Centered crisp Philosopher label
            Text lbl = btnTf.GetComponentInChildren<Text>(true);
            TextMeshProUGUI mtmp = null;
            Color idleColor = new Color(0.755f, 0.788f, 0.824f, 1f); // #C1C9D2 crisp readable silver-bone
            Color hoverColor = new Color(0.961f, 0.937f, 0.878f, 1f); // #F5EFE0 warm bone
            Color pressColor = new Color(0.86f, 0.74f, 0.52f, 1f);

            if (lbl != null)
            {
                RectTransform lrt = lbl.rectTransform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.pivot = new Vector2(0.5f, 0.5f);
                lrt.offsetMin = new Vector2(48f, 0f);
                lrt.offsetMax = new Vector2(-48f, 0f);
                lbl.color = idleColor;

                mtmp = DarkFantasyUiHelpers.AttachTmpMirror(
                    _mirrors,
                    lbl,
                    displayFontSdf != null ? displayFontSdf : bodyFontSdf,
                    28f,
                    TextAlignmentOptions.Center,
                    idleColor,
                    spacing: 3.5f,
                    bold: true,
                    followLegacyColor: true,
                    wrap: false,
                    autoSize: true,
                    minFontSize: 21f,
                    overflow: TextOverflowModes.Overflow);

                if (isSettings && mtmp != null)
                {
                    DarkFantasyUiHelpers.MarkMirrorIdentity(_mirrors, mtmp, isSettings: true);
                }
            }

            MainMenuItemEffect fx = btnTf.GetComponent<MainMenuItemEffect>();
            if (fx == null) fx = btnTf.gameObject.AddComponent<MainMenuItemEffect>();

            fx.labelRect = lbl != null ? lbl.rectTransform : null;
            fx.labelText = lbl;
            fx.tmpLabel = mtmp;
            fx.hoverWashImage = washImg;
            fx.accentBarImage = pipImg;
            fx.normalTextColor = idleColor;
            fx.hoverTextColor = hoverColor;
            fx.pressedTextColor = pressColor;
            fx.accentColor = diamondMarkerSprite != null ? Color.white : DarkFantasyUiHelpers.TurquoiseAccentColor;
            fx.washColor = hoverBrushWash != null
                ? new Color(1f, 1f, 1f, 0.90f)
                : new Color(0.84f, 0.74f, 0.52f, 0.14f);
            fx.accentIsDiamond = true;
            fx.preserveLabelLayout = true;
            fx.restLabelOffsetX = 0f;
            fx.hoverSlideX = 0f;
            fx.pressedSlideX = 0f;
            fx.restingAccentAlpha = 0f;
            fx.ApplyVisualsImmediate();
        }

        private void ApplySilkyLeftAtmosphericScrim(Transform menuPanel)
        {
            Image panelBg = menuPanel.GetComponent<Image>();
            if (panelBg != null) panelBg.enabled = false;

            // Hide ANY legacy scrim/vignette/backdrop child so ONLY our single full-bleed gradient renders!
            for (int i = 0; i < menuPanel.childCount; i++)
            {
                Transform child = menuPanel.GetChild(i);
                if (child == null) continue;
                string ln = child.name.ToLowerInvariant();
                if (ln.Contains("scrim") || ln.Contains("vignette") || ln.Contains("backdrop"))
                {
                    child.gameObject.SetActive(false);
                }
            }

            const int w = 256;
            _softScrimTex = new Texture2D(w, 2, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] px = new Color[w * 2];
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)(w - 1);
                float fade = Mathf.Clamp01(1f - u);
                // Smooth quadratic falloff: alpha 0.82 at x=0 -> 0.0 at x=1, ZERO vertical seam!
                float alpha = 0.82f * fade * fade;
                Color c = new Color(0.030f, 0.048f, 0.064f, alpha);
                px[x] = c;
                px[w + x] = c;
            }
            _softScrimTex.SetPixels(px);
            _softScrimTex.Apply(false, false);
            _softScrimSprite = Sprite.Create(_softScrimTex, new Rect(0f, 0f, w, 2f), new Vector2(0.5f, 0.5f), 100f);

            Transform oldSoft = menuPanel.Find("SoftAtmosphericScrim");
            if (oldSoft != null) Destroy(oldSoft.gameObject);

            GameObject go = new GameObject("SoftAtmosphericScrim");
            go.transform.SetParent(menuPanel, false);
            go.transform.SetSiblingIndex(0);
            RectTransform srt = go.AddComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 0f);
            srt.anchorMax = new Vector2(0.48f, 1f);
            srt.offsetMin = Vector2.zero;
            srt.offsetMax = Vector2.zero;
            Image scrimImg = go.AddComponent<Image>();
            scrimImg.sprite = _softScrimSprite;
            scrimImg.type = Image.Type.Simple;
            scrimImg.color = Color.white;
            scrimImg.raycastTarget = false;
        }

        private void ApplyGameplayHudSkin()
        {
            Transform hudPanel = transform.Find("HUDPanel");
            if (hudPanel == null) return;

            // 1. Top-Left (>= 32px safe edge padding): Compact Geometric Börü Crest + Angular HP & Dash Bars
            Transform vitalParent = hudPanel.Find("VitalPanel");
            if (vitalParent != null)
            {
                Image boxImg = vitalParent.GetComponent<Image>();
                if (boxImg != null) boxImg.enabled = false;
                if (vitalParent is RectTransform vrt)
                {
                    vrt.anchorMin = new Vector2(0f, 1f);
                    vrt.anchorMax = new Vector2(0f, 1f);
                    vrt.pivot = new Vector2(0f, 1f);
                    vrt.anchoredPosition = Vector2.zero;
                    vrt.sizeDelta = new Vector2(500f, 136f);
                }
            }
            else
            {
                vitalParent = hudPanel;
            }

            HideAny(vitalParent, "HealthCrestIcon", "DashWingIcon");

            Transform hpTf = FindAny(vitalParent, "HpSlider", "HPSlider");
            if (hpTf != null)
            {
                _hpSlider = hpTf.GetComponent<Slider>();
                _damageTrailImage = DarkFantasyUiHelpers.StyleIronHudBar(
                    hpTf,
                    new Vector2(136f, -34f),
                    new Vector2(340f, 32f),
                    hudBarFrameIron,
                    barFillOxblood,
                    barFillDamageTrail,
                    _runtimeWhiteSprite,
                    addDamageTrail: true);

                Transform nestedHpTxt = FindAny(hpTf, "HPText", "HpText");
                if (nestedHpTxt != null)
                {
                    if (nestedHpTxt is RectTransform nrt)
                    {
                        nrt.anchorMin = Vector2.zero;
                        nrt.anchorMax = Vector2.one;
                        nrt.pivot = new Vector2(0.5f, 0.5f);
                        nrt.offsetMin = new Vector2(10f, 0f);
                        nrt.offsetMax = new Vector2(-10f, 0f);
                    }
                    DarkFantasyUiHelpers.AttachTmpMirror(
                        _mirrors,
                        nestedHpTxt.GetComponent<Text>(),
                        displayFontSdf != null ? displayFontSdf : bodyFontSdf,
                        20f,
                        TextAlignmentOptions.Center,
                        DarkFantasyUiHelpers.BonePrimaryColor,
                        spacing: 1.2f,
                        bold: true,
                        followLegacyColor: false,
                        wrap: false,
                        autoSize: true,
                        minFontSize: 15f,
                        overflow: TextOverflowModes.Truncate);
                }
            }

            Transform dashTf = FindAny(vitalParent, "DashSlider");
            if (dashTf != null)
            {
                DarkFantasyUiHelpers.StyleIronHudBar(
                    dashTf,
                    new Vector2(136f, -76f),
                    new Vector2(280f, 16f),
                    hudBarFrameIron,
                    barFillStamina,
                    null,
                    _runtimeWhiteSprite,
                    addDamageTrail: false);
            }

            Transform hpTxtTf = FindAny(vitalParent, "HpText", "HPText");
            if (hpTxtTf != null)
            {
                if (hpTxtTf is RectTransform hrt)
                {
                    hrt.anchorMin = new Vector2(0f, 1f);
                    hrt.anchorMax = new Vector2(0f, 1f);
                    hrt.pivot = new Vector2(0.5f, 0.5f);
                    hrt.anchoredPosition = new Vector2(306f, -50f);
                    hrt.sizeDelta = new Vector2(300f, 30f);
                }
                DarkFantasyUiHelpers.AttachTmpMirror(
                    _mirrors,
                    hpTxtTf.GetComponent<Text>(),
                    displayFontSdf != null ? displayFontSdf : bodyFontSdf,
                    20f,
                    TextAlignmentOptions.Center,
                    DarkFantasyUiHelpers.BonePrimaryColor,
                    spacing: 1.2f,
                    bold: true,
                    followLegacyColor: false,
                    wrap: false,
                    autoSize: true,
                    minFontSize: 15f,
                    overflow: TextOverflowModes.Truncate);
            }

            PlaceMedallion(vitalParent, "HudTurkicMedallion", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(34f, -24f), 88f, true);

            // 2. Top-Center: Whisper-Thin Hairline Horizon Compass Bar
            if (hudPanel.Find("HorizonCompassRoot") == null)
            {
                GameObject compRoot = new GameObject("HorizonCompassRoot");
                compRoot.transform.SetParent(hudPanel, false);
                RectTransform crt = compRoot.AddComponent<RectTransform>();
                crt.anchorMin = new Vector2(0.5f, 1f);
                crt.anchorMax = new Vector2(0.5f, 1f);
                crt.pivot = new Vector2(0.5f, 1f);
                crt.anchoredPosition = new Vector2(0f, -22f);
                crt.sizeDelta = new Vector2(480f, 36f);

                Image bg = compRoot.AddComponent<Image>();
                bg.sprite = compassBackdrop != null ? compassBackdrop : _runtimeWhiteSprite;
                bg.type = Image.Type.Simple;
                bg.color = Color.white;
                bg.raycastTarget = false;

                GameObject track = new GameObject("CompassTrack");
                track.transform.SetParent(compRoot.transform, false);
                RectTransform trt = track.AddComponent<RectTransform>();
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = Vector2.zero;
                trt.offsetMax = Vector2.zero;

                HorizonCompassWidget compass = compRoot.AddComponent<HorizonCompassWidget>();
                compass.barWidth = 400f;
                compass.diamondSprite = diamondMarkerSprite;
                TMP_FontAsset compassFont = displayFontSdf != null ? displayFontSdf : bodyFontSdf;
                Sprite poiMarker = DarkFantasyUiHelpers.PickValidSprite(diamondMarkerSprite, iconRuneDiamond, iconRunestone);
                compass.Initialize(trt, compassFont, _runtimeWhiteSprite, poiMarker);

                // Upgrade cardinal bearings to crisp 17pt readable scale without double-bolding
                bool compassFontBold = compassFont != null && compassFont.name.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0;
                for (int i = 0; i < trt.childCount; i++)
                {
                    Transform child = trt.GetChild(i);
                    if (child == null || !child.name.StartsWith("Cardinal_", StringComparison.Ordinal)) continue;
                    TMP_Text cTmp = child.GetComponent<TMP_Text>();
                    if (cTmp == null) continue;
                    bool isPrimaryCardinal = (i % 2 == 0);
                    cTmp.fontSize = isPrimaryCardinal ? 17f : 14f;
                    cTmp.fontStyle = (isPrimaryCardinal && !compassFontBold) ? FontStyles.Bold : FontStyles.Normal;
                    if (child is RectTransform cRect)
                    {
                        cRect.sizeDelta = new Vector2(40f, 28f);
                    }
                }
            }

            // 3. Top-Right (>= 32px safe padding, wrapped/auto-sized so 4:3 NEVER clips!)
            Transform objParent = hudPanel.Find("ObjectivePanel");
            if (objParent != null)
            {
                Image boxImg = objParent.GetComponent<Image>();
                if (boxImg != null) boxImg.enabled = false;
                if (objParent is RectTransform ort)
                {
                    ort.anchorMin = new Vector2(1f, 1f);
                    ort.anchorMax = new Vector2(1f, 1f);
                    ort.pivot = new Vector2(1f, 1f);
                    ort.anchoredPosition = Vector2.zero;
                    ort.sizeDelta = new Vector2(620f, 130f);
                }
            }
            else
            {
                objParent = hudPanel;
            }

            Transform objTxtTf = objParent.Find("ObjectiveText");
            if (objTxtTf != null)
            {
                if (objTxtTf is RectTransform otrt)
                {
                    otrt.anchorMin = new Vector2(1f, 1f);
                    otrt.anchorMax = new Vector2(1f, 1f);
                    otrt.pivot = new Vector2(1f, 1f);
                    otrt.anchoredPosition = new Vector2(-34f, -26f);
                    otrt.sizeDelta = new Vector2(580f, 58f);
                }
                DarkFantasyUiHelpers.AttachTmpMirror(
                    _mirrors,
                    objTxtTf.GetComponent<Text>(),
                    bodyFontSdf,
                    24f,
                    TextAlignmentOptions.TopRight,
                    DarkFantasyUiHelpers.BonePrimaryColor,
                    spacing: 0.4f,
                    bold: false,
                    followLegacyColor: false,
                    wrap: true,
                    autoSize: true,
                    minFontSize: 19f,
                    overflow: TextOverflowModes.Ellipsis);
            }

            Transform loreProgTf = objParent.Find("LoreProgressText");
            if (loreProgTf != null)
            {
                if (loreProgTf is RectTransform lprt)
                {
                    lprt.anchorMin = new Vector2(1f, 1f);
                    lprt.anchorMax = new Vector2(1f, 1f);
                    lprt.pivot = new Vector2(1f, 1f);
                    lprt.anchoredPosition = new Vector2(-34f, -86f);
                    lprt.sizeDelta = new Vector2(220f, 32f);
                }
                DarkFantasyUiHelpers.AttachTmpMirror(
                    _mirrors,
                    loreProgTf.GetComponent<Text>(),
                    displayFontSdf,
                    22f,
                    TextAlignmentOptions.MidlineRight,
                    new Color(0.88f, 0.93f, 0.93f, 0.98f),
                    spacing: 1.2f,
                    bold: true,
                    followLegacyColor: false,
                    wrap: false,
                    autoSize: true,
                    minFontSize: 17f,
                    overflow: TextOverflowModes.Truncate);
            }

            Transform runeIconTf = objParent.Find("HudRunestoneIcon");
            Sprite hudDiamond = DarkFantasyUiHelpers.PickValidSprite(diamondMarkerSprite, iconRuneDiamond, iconRunestone);
            if (runeIconTf == null && hudDiamond != null && loreProgTf != null)
            {
                GameObject icGo = new GameObject("HudRunestoneIcon");
                icGo.transform.SetParent(objParent, false);
                icGo.AddComponent<RectTransform>();
                Image icNew = icGo.AddComponent<Image>();
                icNew.raycastTarget = false;
                runeIconTf = icGo.transform;
            }
            if (runeIconTf is RectTransform rirt)
            {
                rirt.anchorMin = new Vector2(1f, 1f);
                rirt.anchorMax = new Vector2(1f, 1f);
                rirt.pivot = new Vector2(1f, 0.5f);
                rirt.anchoredPosition = new Vector2(-114f, -102f);
                rirt.sizeDelta = new Vector2(24f, 24f);
                Image rImg = runeIconTf.GetComponent<Image>();
                if (rImg != null && hudDiamond != null)
                {
                    rImg.sprite = hudDiamond;
                    rImg.color = Color.white;
                    rImg.preserveAspect = true;
                }
            }

            // Upper-Center Toast safety (positioned cleanly below horizon compass)
            Transform toastTf = hudPanel.Find("ToastText");
            if (toastTf != null)
            {
                if (toastTf is RectTransform trt)
                {
                    trt.anchorMin = new Vector2(0.5f, 1f);
                    trt.anchorMax = new Vector2(0.5f, 1f);
                    trt.pivot = new Vector2(0.5f, 1f);
                    trt.anchoredPosition = new Vector2(0f, -76f);
                    trt.sizeDelta = new Vector2(840f, 52f);
                }
                DarkFantasyUiHelpers.AttachTmpMirror(
                    _mirrors,
                    toastTf.GetComponent<Text>(),
                    bodyFontSdf,
                    24f,
                    TextAlignmentOptions.Center,
                    DarkFantasyUiHelpers.AntiqueBronzeColor,
                    spacing: 0.6f,
                    bold: true,
                    followLegacyColor: true,
                    wrap: true,
                    autoSize: true,
                    minFontSize: 18f,
                    overflow: TextOverflowModes.Ellipsis);
            }

            // 4. Bottom-Left (>= 34px safe edge padding): Comfortable, Glanceable 82x82 Obsidian Quick-Slot Belt!
            Transform beltParent = hudPanel.Find("BeltSlots");
            if (beltParent != null)
            {
                if (beltParent is RectTransform brt)
                {
                    brt.anchorMin = Vector2.zero;
                    brt.anchorMax = Vector2.zero;
                    brt.pivot = Vector2.zero;
                    brt.anchoredPosition = Vector2.zero;
                    brt.sizeDelta = new Vector2(480f, 144f);
                }
            }
            else
            {
                beltParent = hudPanel;
            }

            Sprite beltSlotSpr = DarkFantasyUiHelpers.PickValidSprite(slotForgedIron, cardSubtleSprite);
            Sprite relicIconSpr = DarkFantasyUiHelpers.PickValidSprite(iconRuneDiamond, iconRunestone);
            Sprite skillIconSpr = DarkFantasyUiHelpers.PickValidSprite(iconBlessingKut, iconRuneDiamond, iconRunestone);

            DarkFantasyUiHelpers.UpgradeBeltSlot(_mirrors, FindAny(beltParent, "PotionSlot", "PotionBeltSlot"),
                "PotionIcon", beltSlotSpr, iconFlask, displayFontSdf, "Q", new Vector2(36f, 34f), 82f);
            DarkFantasyUiHelpers.UpgradeBeltSlot(_mirrors, FindAny(beltParent, "FangSlot", "FangBeltSlot"),
                "FangIcon", beltSlotSpr, iconWolfFang, displayFontSdf, null, new Vector2(134f, 34f), 82f);
            DarkFantasyUiHelpers.UpgradeBeltSlot(_mirrors, FindAny(beltParent, "RelicSlot", "RelicBeltSlot"),
                "RelicIcon", beltSlotSpr, relicIconSpr, displayFontSdf, null, new Vector2(232f, 34f), 82f);

            Transform skillSlot = FindAny(beltParent, "KutSkillBeltSlot");
            if (skillSlot == null) skillSlot = hudPanel.Find("KutSkillBeltSlot");
            if (skillSlot != null)
            {
                DarkFantasyUiHelpers.UpgradeBeltSlot(_mirrors, skillSlot,
                    "SkillIcon", beltSlotSpr, skillIconSpr, displayFontSdf, "F", new Vector2(330f, 34f), 82f);
            }

            // 5. Bottom-Center: Sleek Obsidian Interaction Prompt Pill
            Transform promptRoot = hudPanel.Find("InteractPromptRoot");
            if (promptRoot != null)
            {
                Image pImg = promptRoot.GetComponent<Image>();
                if (pImg != null && promptPillLeather != null)
                {
                    DarkFantasyUiHelpers.ApplySpriteClean(pImg, promptPillLeather, allowSlice: true);
                }
                if (promptRoot is RectTransform prt)
                {
                    prt.anchorMin = new Vector2(0.5f, 0f);
                    prt.anchorMax = new Vector2(0.5f, 0f);
                    prt.pivot = new Vector2(0.5f, 0f);
                    prt.anchoredPosition = new Vector2(0f, 48f);
                    prt.sizeDelta = new Vector2(580f, 58f);
                }

                Transform pt = promptRoot.Find("InteractPromptText");
                if (pt != null)
                {
                    if (pt is RectTransform ptrt)
                    {
                        ptrt.anchorMin = Vector2.zero;
                        ptrt.anchorMax = Vector2.one;
                        ptrt.pivot = new Vector2(0.5f, 0.5f);
                        ptrt.offsetMin = new Vector2(28f, 4f);
                        ptrt.offsetMax = new Vector2(-28f, -4f);
                    }
                    DarkFantasyUiHelpers.AttachTmpMirror(
                        _mirrors,
                        pt.GetComponent<Text>(),
                        displayFontSdf,
                        22f,
                        TextAlignmentOptions.Center,
                        DarkFantasyUiHelpers.BonePrimaryColor,
                        spacing: 1.5f,
                        bold: true,
                        followLegacyColor: false,
                        wrap: true,
                        autoSize: true,
                        minFontSize: 17f,
                        overflow: TextOverflowModes.Ellipsis);
                }
            }
        }

        private void ApplyModalPanelsSkin()
        {
            DarkFantasyUiHelpers.StylizedModalTheme theme = new DarkFantasyUiHelpers.StylizedModalTheme
            {
                PanelSprite = panelSmokedLeather,
                CardSubtleSprite = DarkFantasyUiHelpers.PickValidSprite(cardSubtleSprite, slotForgedIron, panelSmokedLeather),
                CardActiveSprite = DarkFantasyUiHelpers.PickValidSprite(cardActiveSprite, cardSubtleSprite),
                ButtonSprite = DarkFantasyUiHelpers.PickValidSprite(buttonHairlineSprite, slotForgedIron, panelSmokedLeather),
                DividerSprite = dividerFiligree,
                DiamondMarkerSprite = diamondMarkerSprite,
                IconRuneDiamond = DarkFantasyUiHelpers.PickValidSprite(iconRuneDiamond, iconRunestone),
                IconFlask = iconFlask,
                IconWolfFang = iconWolfFang,
                IconRunestone = iconRunestone,
                IconBlessingWolf = iconBlessingWolf,
                IconBlessingWind = iconBlessingWind,
                IconBlessingKut = iconBlessingKut,
                DisplayFont = displayFontSdf,
                BodyFont = bodyFontSdf
            };

            // 1. Pause Menu -> Obsidian hairline + unified AYARLAR/SETTINGS + evenly spaced buttons
            Transform pausePanel = transform.Find("PausePanel");
            Transform pauseCard = pausePanel != null ? FindAny(pausePanel, "PauseCard", "PauseFrame") : null;
            DarkFantasyUiHelpers.ApplyPauseLayout(_mirrors, pauseCard, theme, OpenSettingsModal);
            DarkFantasyUiHelpers.UpgradeRichDarkFantasyModal(_mirrors, pauseCard, theme);

            // 2. Tab Satchel / Inventory -> Obsidian hairline + subtle cards + wrapped labels
            Transform invPanel = transform.Find("InventoryPanel");
            Transform invCard = invPanel != null ? FindAny(invPanel, "InvCard", "InventoryFrame") : null;
            DarkFantasyUiHelpers.ApplyInventoryLayout(_mirrors, invCard, theme);
            DarkFantasyUiHelpers.UpgradeRichDarkFantasyModal(_mirrors, invCard, theme);

            // 3. Kut Shrine Modal -> Spacious 1340x820 obsidian hairline + blessing & exchange cards with ZERO overflow!
            Transform kutFrame = transform.Find("KutShrineModalPanel/KutShrineStoneFrame");
            DarkFantasyUiHelpers.ApplyKutShrineLayout(_mirrors, kutFrame, theme);
            DarkFantasyUiHelpers.UpgradeRichDarkFantasyModal(_mirrors, kutFrame, theme);

            // 4. Legacy LoreModalPanel (if ever opened)
            Transform loreFrame = transform.Find("LoreModalPanel/LoreTablet");
            DarkFantasyUiHelpers.UpgradeRichDarkFantasyModal(_mirrors, loreFrame, theme);

            // 5. End Screen -> Spacious 880x620 obsidian hairline + generous wrapped title/subtitle/stats!
            Transform endPanel = transform.Find("EndScreenPanel");
            Transform endCard = endPanel != null ? FindAny(endPanel, "EndCard", "EndFrame") : null;
            DarkFantasyUiHelpers.ApplyEndScreenLayout(_mirrors, endCard, theme);
            DarkFantasyUiHelpers.UpgradeRichDarkFantasyModal(_mirrors, endCard, theme);
        }

        private void OpenSettingsModal()
        {
            if (_settingsModal == null)
            {
                Sprite modalBtnSprite = DarkFantasyUiHelpers.PickValidSprite(buttonHairlineSprite, slotForgedIron, panelSmokedLeather);
                _settingsModal = DarkFantasyAudioModal.Create(
                    transform, displayFontSdf, bodyFontSdf,
                    panelSmokedLeather, modalBtnSprite, dividerFiligree,
                    barFillStamina, _runtimeWhiteSprite);
            }

            _settingsModal.Open();
        }

        private void UpdateDamageTrail()
        {
            if (_hpSlider == null || _damageTrailImage == null)
                return;

            float target = _hpSlider.normalizedValue;
            if (target >= _displayedTrailValue)
            {
                _displayedTrailValue = target;
                _trailHoldTimer = 0f;
            }
            else
            {
                if (_trailHoldTimer <= 0f && _displayedTrailValue - target > 0.01f)
                    _trailHoldTimer = 0.28f;

                if (_trailHoldTimer > 0f)
                    _trailHoldTimer -= Time.unscaledDeltaTime;
                else
                    _displayedTrailValue = Mathf.MoveTowards(_displayedTrailValue, target, Time.unscaledDeltaTime * 0.55f);
            }

            _damageTrailImage.fillAmount = Mathf.Clamp01(_displayedTrailValue);
        }

        private static Transform FindMenuButton(Transform primary, Transform fallback, params string[] names)
        {
            Transform found = FindAny(primary, names);
            if (found != null) return found;
            return FindAny(fallback, names);
        }

        private static Transform FindAny(Transform parent, params string[] names)
        {
            if (parent == null) return null;
            for (int i = 0; i < names.Length; i++)
            {
                Transform c = parent.Find(names[i]);
                if (c != null) return c;
            }
            return null;
        }

        private static void HideAny(Transform parent, params string[] names)
        {
            if (parent == null) return;
            for (int i = 0; i < names.Length; i++)
            {
                Transform c = parent.Find(names[i]);
                if (c != null) c.gameObject.SetActive(false);
            }
        }
    }
}
