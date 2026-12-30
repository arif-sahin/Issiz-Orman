using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using IssizOrman.Data;

namespace IssizOrman.UI
{
    /// <summary>
    /// Focused helper utilities for DarkFantasyHudSkin: TMP-SDF legacy text mirroring with
    /// strict wrap/auto-size overflow safety, stylized V3 angular obsidian HUD bars,
    /// belt slots, and hairline obsidian modal layout upgrades (End Screen, Kut Shrine,
    /// Inventory, Pause). Strictly uses explicit != null checks on UnityEngine.Object (Guardrail #12).
    /// </summary>
    internal static class DarkFantasyUiHelpers
    {
        public struct TextMirror
        {
            public Text LegacySource;
            public TextMeshProUGUI TmpTarget;
            public string LastText;
            public Color LastLegacyColor;
            public bool FollowLegacyColor;
            public bool OverrideWithIdentityTitle;
            public bool OverrideWithIdentitySub;
            public bool OverrideWithIdentityVersion;
            public bool OverrideAsSettingsLabel;
        }

        public struct StylizedModalTheme
        {
            public Sprite PanelSprite;
            public Sprite CardSubtleSprite;
            public Sprite CardActiveSprite;
            public Sprite ButtonSprite;
            public Sprite DividerSprite;
            public Sprite DiamondMarkerSprite;
            public Sprite IconRuneDiamond;
            public Sprite IconFlask;
            public Sprite IconWolfFang;
            public Sprite IconRunestone;
            public Sprite IconBlessingWolf;
            public Sprite IconBlessingWind;
            public Sprite IconBlessingKut;
            public TMP_FontAsset DisplayFont;
            public TMP_FontAsset BodyFont;
        }

        public static readonly VertexGradient TitleBronzeGradient = new VertexGradient(
            new Color(0.98f, 0.96f, 0.90f, 1f),
            new Color(0.98f, 0.96f, 0.90f, 1f),
            new Color(0.82f, 0.68f, 0.44f, 1f),
            new Color(0.82f, 0.68f, 0.44f, 1f));

        public static readonly Color BonePrimaryColor = new Color(0.953f, 0.925f, 0.855f, 1f);
        public static readonly Color AshSecondaryColor = new Color(0.845f, 0.865f, 0.885f, 0.98f);
        public static readonly Color ReadableLightColor = new Color(0.894f, 0.910f, 0.925f, 1f); // #E4E8EC
        public static readonly Color ExchangeSummaryColor = new Color(0.875f, 0.898f, 0.922f, 1f); // #DFE5EB
        public static readonly Color AntiqueBronzeColor = new Color(0.865f, 0.725f, 0.455f, 1f);
        public static readonly Color TurquoiseAccentColor = new Color(0.425f, 0.815f, 0.785f, 1f);

        public static Sprite PickValidSprite(params Sprite[] candidates)
        {
            if (candidates == null) return null;
            for (int i = 0; i < candidates.Length; i++)
            {
                if (candidates[i] != null) return candidates[i];
            }
            return null;
        }

        public static void ApplySpriteClean(Image img, Sprite sprite, bool allowSlice = true)
        {
            if (img == null || sprite == null) return;
            img.sprite = sprite;
            img.type = allowSlice && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.color = Color.white;
        }

        public static void ConfigureStylizedButton(Button btn, Sprite btnSprite, Sprite hoverSwapSprite = null)
        {
            if (btn == null) return;

            Image img = btn.image != null ? btn.image : btn.GetComponent<Image>();
            if (img != null && btnSprite != null)
            {
                ApplySpriteClean(img, btnSprite, allowSlice: true);
            }

            if (hoverSwapSprite != null)
            {
                btn.transition = Selectable.Transition.SpriteSwap;
                SpriteState ss = btn.spriteState;
                ss.highlightedSprite = hoverSwapSprite;
                ss.selectedSprite = hoverSwapSprite;
                ss.pressedSprite = hoverSwapSprite;
                ss.disabledSprite = btnSprite;
                btn.spriteState = ss;
            }
            else
            {
                btn.transition = Selectable.Transition.ColorTint;
                ColorBlock cb = btn.colors;
                cb.normalColor = new Color(0.95f, 0.95f, 0.97f, 1f);
                cb.highlightedColor = Color.white;
                cb.selectedColor = Color.white;
                cb.pressedColor = new Color(0.84f, 0.80f, 0.74f, 1f);
                cb.disabledColor = new Color(0.62f, 0.64f, 0.68f, 0.65f);
                cb.colorMultiplier = 1f;
                cb.fadeDuration = 0.08f;
                btn.colors = cb;
            }
        }

        public static TextMeshProUGUI AttachTmpMirror(
            List<TextMirror> mirrors,
            Text legacy,
            TMP_FontAsset font,
            float fontSize,
            TextAlignmentOptions align,
            Color color,
            float spacing,
            bool bold,
            bool followLegacyColor = false,
            bool wrap = true,
            bool autoSize = true,
            float minFontSize = 11f,
            TextOverflowModes overflow = TextOverflowModes.Ellipsis)
        {
            if (legacy == null)
                return null;

            legacy.enabled = false;

            Shadow legacyShadow = legacy.GetComponent<Shadow>();
            if (legacyShadow != null)
                legacyShadow.enabled = false;

            Outline legacyOutline = legacy.GetComponent<Outline>();
            if (legacyOutline != null)
                legacyOutline.enabled = false;

            string tmpName = legacy.name + "_TMP";
            Transform existing = legacy.transform.Find(tmpName);
            TextMeshProUGUI tmp;
            RectTransform rt;
            if (existing != null)
            {
                tmp = existing.GetComponent<TextMeshProUGUI>();
                if (tmp == null) tmp = existing.gameObject.AddComponent<TextMeshProUGUI>();
                rt = existing as RectTransform;
            }
            else
            {
                GameObject go = new GameObject(tmpName);
                go.transform.SetParent(legacy.transform, false);
                rt = go.AddComponent<RectTransform>();
                tmp = go.AddComponent<TextMeshProUGUI>();
            }

            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }

            if (font != null) tmp.font = font;
            tmp.fontSize = fontSize;
            tmp.enableAutoSizing = autoSize;
            if (autoSize)
            {
                tmp.fontSizeMin = Mathf.Clamp(minFontSize, 8f, fontSize);
                tmp.fontSizeMax = fontSize;
            }
            tmp.alignment = align;
            tmp.color = color;
            tmp.characterSpacing = spacing;
            // Never apply synthetic TMP Bold dilation on top of an already-Bold font asset (causes fuzzy eye-straining strokes!)
            bool fontAlreadyBold = font != null && font.name.IndexOf("Bold", System.StringComparison.OrdinalIgnoreCase) >= 0;
            tmp.fontStyle = (bold && !fontAlreadyBold) ? FontStyles.Bold : FontStyles.Normal;
            tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            tmp.overflowMode = overflow;
            tmp.raycastTarget = false;
            tmp.text = legacy.text;

            // Update existing mirror entry if present so we never duplicate mirrors
            for (int i = 0; i < mirrors.Count; i++)
            {
                if (mirrors[i].TmpTarget == tmp)
                {
                    TextMirror existingMirror = mirrors[i];
                    existingMirror.LegacySource = legacy;
                    existingMirror.LastText = legacy.text;
                    existingMirror.LastLegacyColor = legacy.color;
                    existingMirror.FollowLegacyColor = followLegacyColor;
                    mirrors[i] = existingMirror;
                    return tmp;
                }
            }

            mirrors.Add(new TextMirror
            {
                LegacySource = legacy,
                TmpTarget = tmp,
                LastText = legacy.text,
                LastLegacyColor = legacy.color,
                FollowLegacyColor = followLegacyColor
            });

            return tmp;
        }

        public static void MarkMirrorIdentity(
            List<TextMirror> mirrors,
            TextMeshProUGUI tmp,
            bool isTitle = false,
            bool isSub = false,
            bool isVersion = false,
            bool isSettings = false)
        {
            for (int i = mirrors.Count - 1; i >= 0; i--)
            {
                if (mirrors[i].TmpTarget == tmp)
                {
                    TextMirror m = mirrors[i];
                    m.OverrideWithIdentityTitle = isTitle;
                    m.OverrideWithIdentitySub = isSub;
                    m.OverrideWithIdentityVersion = isVersion;
                    m.OverrideAsSettingsLabel = isSettings;
                    mirrors[i] = m;
                    break;
                }
            }
        }

        public static void SyncAllMirrors(List<TextMirror> mirrors, GameIdentitySO identity, bool force)
        {
            bool en = LocalizationService.IsEnglish;
            for (int i = 0; i < mirrors.Count; i++)
            {
                TextMirror m = mirrors[i];
                if (m.LegacySource == null || m.TmpTarget == null)
                    continue;

                bool mutated = false;
                string desired = m.LegacySource.text;
                if (m.OverrideAsSettingsLabel)
                {
                    desired = en ? "SETTINGS" : "AYARLAR";
                }
                else if (identity != null)
                {
                    if (m.OverrideWithIdentityTitle) desired = identity.GetTitle();
                    else if (m.OverrideWithIdentitySub) desired = identity.GetSubtitle();
                    else if (m.OverrideWithIdentityVersion) desired = identity.GetVersionStamp();
                }

                if (force || !string.Equals(m.LastText, desired, StringComparison.Ordinal))
                {
                    m.TmpTarget.text = desired;
                    m.LastText = desired;
                    mutated = true;
                }

                if (!m.LegacySource.enabled)
                {
                    Color legCol = m.LegacySource.color;
                    if (m.FollowLegacyColor)
                    {
                        m.TmpTarget.color = legCol;
                    }
                    else if (legCol != m.LastLegacyColor)
                    {
                        // Propagate dynamic runtime color changes (Victory/Defeat, unaffordable cost, toast fade)
                        m.TmpTarget.color = legCol;
                        m.LastLegacyColor = legCol;
                        mutated = true;
                    }
                }

                if (mutated)
                {
                    mirrors[i] = m;
                }
            }
        }

        public static Image StyleIronHudBar(
            Transform sliderTf,
            Vector2 pos,
            Vector2 size,
            Sprite frameSprite,
            Sprite fillSpr,
            Sprite trailSpr,
            Sprite fallbackWhite,
            bool addDamageTrail)
        {
            if (sliderTf == null) return null;

            if (sliderTf is RectTransform srt)
            {
                srt.anchorMin = new Vector2(0f, 1f);
                srt.anchorMax = new Vector2(0f, 1f);
                srt.pivot = new Vector2(0f, 1f);
                srt.anchoredPosition = pos;
                srt.sizeDelta = size;
            }

            Transform bgTf = sliderTf.Find("Background");
            if (bgTf != null)
            {
                if (bgTf is RectTransform bgrt)
                {
                    bgrt.anchorMin = Vector2.zero;
                    bgrt.anchorMax = Vector2.one;
                    bgrt.offsetMin = Vector2.zero;
                    bgrt.offsetMax = Vector2.zero;
                }
                Image bg = bgTf.GetComponent<Image>();
                if (bg != null)
                {
                    bg.sprite = fallbackWhite;
                    bg.type = Image.Type.Simple;
                    bg.color = new Color(0.055f, 0.074f, 0.094f, 0.90f);
                    bg.raycastTarget = false;
                }
            }

            // Crisp 1.5px antique-bronze hairline frame around the bar (razor-sharp at both 22px HP and 12px Stamina!)
            EnsureBarHairlineFrame(sliderTf, fallbackWhite, new Color(0.725f, 0.604f, 0.408f, 0.92f), 1.5f);

            Image createdTrail = null;
            Transform fillArea = sliderTf.Find("Fill Area");
            if (fillArea != null)
            {
                float insetY = size.y >= 18f ? 3f : 2f;
                float insetX = size.y >= 18f ? 4f : 3f;
                if (fillArea is RectTransform fart)
                {
                    fart.anchorMin = Vector2.zero;
                    fart.anchorMax = Vector2.one;
                    fart.offsetMin = new Vector2(insetX, insetY);
                    fart.offsetMax = new Vector2(-insetX, -insetY);
                }

                if (addDamageTrail)
                {
                    Transform existingTrail = fillArea.Find("DamageTrail");
                    if (existingTrail == null)
                    {
                        GameObject trail = new GameObject("DamageTrail");
                        trail.transform.SetParent(fillArea, false);
                        trail.transform.SetSiblingIndex(0);
                        RectTransform trt = trail.AddComponent<RectTransform>();
                        trt.anchorMin = Vector2.zero;
                        trt.anchorMax = Vector2.one;
                        trt.offsetMin = Vector2.zero;
                        trt.offsetMax = Vector2.zero;
                        createdTrail = trail.AddComponent<Image>();
                    }
                    else
                    {
                        createdTrail = existingTrail.GetComponent<Image>();
                    }

                    if (createdTrail != null)
                    {
                        createdTrail.sprite = trailSpr != null ? trailSpr : fallbackWhite;
                        createdTrail.type = Image.Type.Filled;
                        createdTrail.fillMethod = Image.FillMethod.Horizontal;
                        createdTrail.fillAmount = 1f;
                        createdTrail.color = trailSpr != null ? Color.white : new Color(0.95f, 0.72f, 0.34f, 0.92f);
                        createdTrail.raycastTarget = false;
                    }
                }

                Transform fillTf = fillArea.Find("Fill");
                if (fillTf != null)
                {
                    if (fillTf is RectTransform flrt)
                    {
                        flrt.offsetMin = Vector2.zero;
                        flrt.offsetMax = Vector2.zero;
                    }
                    Image fillImg = fillTf.GetComponent<Image>();
                    if (fillImg != null && fillSpr != null)
                    {
                        fillImg.sprite = fillSpr;
                        fillImg.type = Image.Type.Simple;
                        fillImg.color = Color.white;
                        fillImg.raycastTarget = false;
                    }
                }
            }

            return createdTrail;
        }

        private static void EnsureBarHairlineFrame(Transform barRoot, Sprite whiteSpr, Color color, float thickness)
        {
            if (barRoot == null) return;
            Transform existing = barRoot.Find("HairlineFrame");
            GameObject frameGo;
            if (existing == null)
            {
                frameGo = new GameObject("HairlineFrame");
                frameGo.transform.SetParent(barRoot, false);
                RectTransform frt = frameGo.AddComponent<RectTransform>();
                frt.anchorMin = Vector2.zero;
                frt.anchorMax = Vector2.one;
                frt.offsetMin = Vector2.zero;
                frt.offsetMax = Vector2.zero;
                AddBarEdge(frameGo.transform, "Top",    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero, whiteSpr, color);
                AddBarEdge(frameGo.transform, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness), whiteSpr, color);
                AddBarEdge(frameGo.transform, "Left",   new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f), whiteSpr, color);
                AddBarEdge(frameGo.transform, "Right",  new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-thickness, 0f), Vector2.zero, whiteSpr, color);
            }
            else
            {
                frameGo = existing.gameObject;
            }

            // Place right after Fill Area so hairline renders crisp above bar fill without covering HPText
            Transform fillArea = barRoot.Find("Fill Area");
            if (fillArea != null)
            {
                frameGo.transform.SetSiblingIndex(fillArea.GetSiblingIndex() + 1);
            }
        }

        private static void AddBarEdge(Transform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, Sprite whiteSpr, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = oMin;
            rt.offsetMax = oMax;
            Image img = go.AddComponent<Image>();
            img.sprite = whiteSpr;
            img.color = color;
            img.raycastTarget = false;
        }

        public static void UpgradeBeltSlot(
            List<TextMirror> mirrors,
            Transform slotTf,
            string iconChildName,
            Sprite slotFrame,
            Sprite paintedIcon,
            TMP_FontAsset badgeFont,
            string keyLabel = null,
            Vector2? anchoredPos = null,
            float slotSize = 52f)
        {
            if (slotTf == null) return;

            if (slotTf is RectTransform srt)
            {
                if (anchoredPos.HasValue)
                {
                    srt.anchorMin = new Vector2(0f, 0f);
                    srt.anchorMax = new Vector2(0f, 0f);
                    srt.pivot = new Vector2(0f, 0f);
                    srt.anchoredPosition = anchoredPos.Value;
                }
                srt.sizeDelta = new Vector2(slotSize, slotSize);
            }

            Image slotImg = slotTf.GetComponent<Image>();
            if (slotImg != null && slotFrame != null)
            {
                ApplySpriteClean(slotImg, slotFrame, allowSlice: true);
            }

            // Hide legacy yellow-outlined cartoon keycaps & bulky glow frames
            Transform oldKeyQ = slotTf.Find("KeycapQ");
            if (oldKeyQ != null) oldKeyQ.gameObject.SetActive(false);
            Transform oldKeyF = slotTf.Find("KeycapF");
            if (oldKeyF != null) oldKeyF.gameObject.SetActive(false);
            Transform oldSkillLbl = slotTf.Find("SkillKeyLabel");
            if (oldSkillLbl != null) oldSkillLbl.gameObject.SetActive(false);
            Transform oldGlow = slotTf.Find("ReadyGlowFrame");
            if (oldGlow != null) oldGlow.gameObject.SetActive(false);

            Transform cdOverlay = slotTf.Find("CooldownOverlay");
            if (cdOverlay is RectTransform cdRt)
            {
                float overlayDim = Mathf.Max(20f, slotSize - 4f);
                cdRt.sizeDelta = new Vector2(overlayDim, overlayDim);
            }

            // Crisp framed top-left keycap badge (28x28 obsidian + 1.25px bronze hairline, zero jagged overlap!)
            if (!string.IsNullOrEmpty(keyLabel))
            {
                Transform existingBadge = slotTf.Find("IronKeyBadge");
                GameObject kb;
                if (existingBadge == null)
                {
                    kb = new GameObject("IronKeyBadge");
                    kb.transform.SetParent(slotTf, false);
                    kb.AddComponent<RectTransform>();
                    kb.AddComponent<Image>();
                }
                else
                {
                    kb = existingBadge.gameObject;
                }

                kb.transform.SetAsLastSibling();
                RectTransform krt = kb.GetComponent<RectTransform>();
                krt.anchorMin = new Vector2(0f, 1f);
                krt.anchorMax = new Vector2(0f, 1f);
                krt.pivot = new Vector2(0f, 1f);
                krt.anchoredPosition = new Vector2(-4f, 4f);
                krt.sizeDelta = new Vector2(28f, 28f);

                Image kbg = kb.GetComponent<Image>();
                kbg.color = new Color(0.055f, 0.075f, 0.095f, 0.96f);
                kbg.raycastTarget = false;
                EnsureBarHairlineFrame(kb.transform, null, new Color(0.725f, 0.604f, 0.408f, 0.95f), 1.25f);

                Transform ktxtTf = kb.transform.Find("KeyChar");
                TextMeshProUGUI kt;
                if (ktxtTf == null)
                {
                    GameObject ktxtGo = new GameObject("KeyChar");
                    ktxtGo.transform.SetParent(kb.transform, false);
                    RectTransform ctrt = ktxtGo.AddComponent<RectTransform>();
                    ctrt.anchorMin = Vector2.zero;
                    ctrt.anchorMax = Vector2.one;
                    ctrt.offsetMin = Vector2.zero;
                    ctrt.offsetMax = Vector2.zero;
                    kt = ktxtGo.AddComponent<TextMeshProUGUI>();
                }
                else
                {
                    kt = ktxtTf.GetComponent<TextMeshProUGUI>();
                }

                if (kt != null)
                {
                    if (badgeFont != null) kt.font = badgeFont;
                    kt.text = keyLabel;
                    kt.fontSize = 17f;
                    bool fontAlreadyBold = badgeFont != null && badgeFont.name.IndexOf("Bold", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    kt.fontStyle = fontAlreadyBold ? FontStyles.Normal : FontStyles.Bold;
                    kt.alignment = TextAlignmentOptions.Center;
                    kt.textWrappingMode = TextWrappingModes.NoWrap;
                    kt.overflowMode = TextOverflowModes.Truncate;
                    kt.color = AntiqueBronzeColor;
                    kt.raycastTarget = false;
                    kt.transform.SetAsLastSibling();
                }
            }

            // Mirror slot numeric count cleanly in bottom-right corner with generous padding & crisp 21pt size
            Text[] slotTexts = slotTf.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < slotTexts.Length; i++)
            {
                Text leg = slotTexts[i];
                if (leg == null) continue;
                string ln = leg.name.ToLowerInvariant();
                if (ln.Contains("key")) continue;

                bool isCooldown = ln.Contains("cooldown");
                if (!isCooldown && leg.rectTransform != null)
                {
                    leg.rectTransform.anchorMin = new Vector2(0.12f, 0f);
                    leg.rectTransform.anchorMax = new Vector2(1f, 0.46f);
                    leg.rectTransform.pivot = new Vector2(1f, 0f);
                    leg.rectTransform.offsetMin = new Vector2(4f, 4f);
                    leg.rectTransform.offsetMax = new Vector2(-7f, 0f);
                }

                AttachTmpMirror(
                    mirrors,
                    leg,
                    badgeFont,
                    isCooldown ? 23f : 21f,
                    isCooldown ? TextAlignmentOptions.Center : TextAlignmentOptions.BottomRight,
                    BonePrimaryColor,
                    spacing: 0.4f,
                    bold: true,
                    followLegacyColor: false,
                    wrap: false,
                    autoSize: true,
                    minFontSize: 15f,
                    overflow: TextOverflowModes.Truncate);
            }

            Transform ic = slotTf.Find(iconChildName);
            if (ic != null)
            {
                Image icImg = ic.GetComponent<Image>();
                if (icImg != null)
                {
                    if (paintedIcon != null)
                    {
                        icImg.sprite = paintedIcon;
                        icImg.color = Color.white;
                    }
                    icImg.preserveAspect = true;
                }
                if (ic is RectTransform irt)
                {
                    irt.anchorMin = new Vector2(0.5f, 0.5f);
                    irt.anchorMax = new Vector2(0.5f, 0.5f);
                    irt.pivot = new Vector2(0.5f, 0.5f);
                    irt.anchoredPosition = new Vector2(0f, 3f);
                    float iconDim = Mathf.Round(slotSize * 0.62f);
                    irt.sizeDelta = new Vector2(iconDim, iconDim);
                }
            }
        }

        public static void UpgradeModalCard(
            List<TextMirror> mirrors,
            Transform cardTf,
            string titleChildName,
            Sprite panelSprite,
            Sprite btnSprite,
            TMP_FontAsset displayFont)
        {
            if (cardTf == null) return;

            Image img = cardTf.GetComponent<Image>();
            if (img != null && panelSprite != null)
            {
                ApplySpriteClean(img, panelSprite, allowSlice: true);
            }

            Transform titleTf = cardTf.Find(titleChildName);
            if (titleTf == null)
            {
                titleTf = cardTf.Find(titleChildName + "Text");
            }
            if (titleTf != null)
            {
                Text leg = titleTf.GetComponent<Text>();
                if (leg != null)
                {
                    var tmp = AttachTmpMirror(
                        mirrors,
                        leg,
                        displayFont,
                        30f,
                        TextAlignmentOptions.Center,
                        Color.white,
                        spacing: 4f,
                        bold: true,
                        followLegacyColor: false,
                        wrap: true,
                        autoSize: true,
                        minFontSize: 20f,
                        overflow: TextOverflowModes.Ellipsis);
                    if (tmp != null)
                    {
                        tmp.enableVertexGradient = true;
                        tmp.colorGradient = TitleBronzeGradient;
                    }
                }
            }

            Button[] buttons = cardTf.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button b = buttons[i];
                if (b == null) continue;
                if (b.name.StartsWith("Exchange_", StringComparison.OrdinalIgnoreCase)) continue;

                ConfigureStylizedButton(b, btnSprite);

                Text lbl = b.GetComponentInChildren<Text>(true);
                if (lbl != null)
                {
                    PadButtonLabelRect(lbl.rectTransform);
                    AttachTmpMirror(
                        mirrors,
                        lbl,
                        displayFont,
                        16f,
                        TextAlignmentOptions.Center,
                        BonePrimaryColor,
                        spacing: 2f,
                        bold: true,
                        followLegacyColor: false,
                        wrap: true,
                        autoSize: true,
                        minFontSize: 11f,
                        overflow: TextOverflowModes.Ellipsis);
                }
            }
        }

        /// <summary>
        /// Elevates modal sub-cards, dividers, buttons, icons, and legacy texts to clean V3
        /// matte obsidian + antique bronze hairline craft with guaranteed wrapping/auto-size safety.
        /// </summary>
        public static void UpgradeRichDarkFantasyModal(
            List<TextMirror> mirrors,
            Transform rootFrame,
            StylizedModalTheme theme)
        {
            if (rootFrame == null) return;

            Sprite cardSprite = PickValidSprite(theme.CardSubtleSprite, theme.ButtonSprite, theme.PanelSprite);
            Sprite btnSprite = PickValidSprite(theme.ButtonSprite, theme.CardSubtleSprite, theme.PanelSprite);
            Sprite runeSprite = PickValidSprite(theme.IconRuneDiamond, theme.IconRunestone);

            // 1. Main frame -> clean obsidian hairline panel
            Image rootImg = rootFrame.GetComponent<Image>();
            if (rootImg != null && theme.PanelSprite != null)
            {
                ApplySpriteClean(rootImg, theme.PanelSprite, allowSlice: true);
            }

            // 2. Style sub-cards, dividers, buttons, and icons cleanly with Color.white
            Image[] allImgs = rootFrame.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < allImgs.Length; i++)
            {
                Image img = allImgs[i];
                if (img == null || img.transform == rootFrame) continue;
                string ln = img.name.ToLowerInvariant();

                if ((ln.Contains("potion") || ln.Contains("flask")) && ln.Contains("icon") && theme.IconFlask != null)
                { img.sprite = theme.IconFlask; img.color = Color.white; img.preserveAspect = true; continue; }
                if ((ln.Contains("fang") || ln.Contains("dis")) && ln.Contains("icon") && theme.IconWolfFang != null)
                { img.sprite = theme.IconWolfFang; img.color = Color.white; img.preserveAspect = true; continue; }
                if ((ln.Contains("relic") || ln.Contains("rune") || ln.Contains("emblem")) && (ln.Contains("icon") || ln.Contains("emblem")) && runeSprite != null)
                { img.sprite = runeSprite; img.color = Color.white; img.preserveAspect = true; continue; }

                if (ln.Contains("icon") || ln.Contains("badge") || ln.Contains("emblem"))
                    continue;

                if (ln.Contains("divider") && theme.DividerSprite != null)
                {
                    img.sprite = theme.DividerSprite;
                    img.type = Image.Type.Simple;
                    img.preserveAspect = true;
                    img.color = Color.white;
                    continue;
                }

                if (ln == "topruneaccent")
                {
                    img.enabled = false;
                    continue;
                }

                Button btn = img.GetComponent<Button>();
                if (btn != null)
                {
                    bool isCardButton = ln.StartsWith("exchange_");
                    Sprite targetBg = isCardButton ? cardSprite : btnSprite;
                    Sprite swapBg = isCardButton ? theme.CardActiveSprite : null;
                    ConfigureStylizedButton(btn, targetBg, swapBg);
                    continue;
                }

                if (cardSprite != null &&
                    (ln.Contains("card") || ln.Contains("slot") || ln.Contains("box") || ln.Contains("tile") || ln.Contains("panel") || ln.Contains("exchange")))
                {
                    ApplySpriteClean(img, cardSprite, allowSlice: true);
                }
            }

            // 3. Mirror every remaining legacy UnityEngine.UI.Text with STRICT overflow & wrapping safety
            Text[] texts = rootFrame.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                Text leg = texts[i];
                if (leg == null) continue;
                if (leg.transform.Find(leg.name + "_TMP") != null) continue;

                string ln = leg.name.ToLowerInvariant();
                Button parentBtn = leg.GetComponentInParent<Button>();
                bool isContentText = IsCardContentLabel(ln, leg.rectTransform);
                bool isRealActionBtnLabel = parentBtn != null
                    && !isContentText
                    && !parentBtn.name.StartsWith("Exchange_", StringComparison.OrdinalIgnoreCase);
                bool isTitle = !isRealActionBtnLabel && (ln.Contains("title") || ln.Contains("header") || leg.fontSize >= 24);

                TMP_FontAsset font = (isTitle || isRealActionBtnLabel) && theme.DisplayFont != null
                    ? theme.DisplayFont
                    : (theme.BodyFont != null ? theme.BodyFont : theme.DisplayFont);

                float maxFont = isTitle
                    ? Mathf.Clamp(leg.fontSize, 26f, 38f)
                    : (isRealActionBtnLabel ? Mathf.Clamp(leg.fontSize, 18f, 22f) : Mathf.Clamp(leg.fontSize, 18f, 23f));
                float minFont = isTitle ? 20f : (isRealActionBtnLabel ? 15f : 15f);

                TextAlignmentOptions align = ConvertAlign(leg.alignment);
                Color col = isTitle
                    ? BonePrimaryColor
                    : (isRealActionBtnLabel ? BonePrimaryColor : (ln.Contains("cost") ? AntiqueBronzeColor : BonePrimaryColor));

                if (isRealActionBtnLabel)
                {
                    PadButtonLabelRect(leg.rectTransform);
                }

                var tmp = AttachTmpMirror(
                    mirrors,
                    leg,
                    font,
                    maxFont,
                    align,
                    col,
                    spacing: isTitle ? 2.5f : (isRealActionBtnLabel ? 1.8f : 0.4f),
                    bold: isTitle || isRealActionBtnLabel || leg.fontStyle == FontStyle.Bold,
                    followLegacyColor: false,
                    wrap: true,
                    autoSize: true,
                    minFontSize: minFont,
                    overflow: TextOverflowModes.Ellipsis);

                if (tmp != null && isTitle && leg.fontSize >= 26 && !ln.Contains("endtitle"))
                {
                    tmp.enableVertexGradient = true;
                    tmp.colorGradient = TitleBronzeGradient;
                }
            }
        }

        /// <summary>
        /// Dedicated spacious layout + zero-overflow styling for EndScreenPanel (EndFrame / EndCard).
        /// </summary>
        public static void ApplyEndScreenLayout(List<TextMirror> mirrors, Transform endCard, StylizedModalTheme theme)
        {
            if (endCard == null) return;

            if (endCard is RectTransform cardRt)
            {
                cardRt.anchorMin = new Vector2(0.5f, 0.5f);
                cardRt.anchorMax = new Vector2(0.5f, 0.5f);
                cardRt.pivot = new Vector2(0.5f, 0.5f);
                cardRt.anchoredPosition = Vector2.zero;
                cardRt.sizeDelta = new Vector2(880f, 620f);
            }

            Image cardImg = endCard.GetComponent<Image>();
            if (cardImg != null && theme.PanelSprite != null)
            {
                ApplySpriteClean(cardImg, theme.PanelSprite, allowSlice: true);
            }

            // Emblem
            Transform emblemTf = FindChildAny(endCard, "EndEmblemIcon", "EndEmblem");
            if (emblemTf is RectTransform ert)
            {
                ert.anchorMin = new Vector2(0.5f, 1f);
                ert.anchorMax = new Vector2(0.5f, 1f);
                ert.pivot = new Vector2(0.5f, 0.5f);
                ert.anchoredPosition = new Vector2(0f, -48f);
                ert.sizeDelta = new Vector2(56f, 56f);
                Image eImg = emblemTf.GetComponent<Image>();
                Sprite crownSpr = PickValidSprite(theme.IconRuneDiamond, theme.IconRunestone);
                if (eImg != null && crownSpr != null)
                {
                    eImg.sprite = crownSpr;
                    eImg.preserveAspect = true;
                }
            }

            // Title (matches BOTH EndTitle and EndTitleText!)
            Transform titleTf = FindChildAny(endCard, "EndTitleText", "EndTitle");
            if (titleTf != null)
            {
                if (titleTf is RectTransform trt)
                {
                    trt.anchorMin = new Vector2(0.5f, 1f);
                    trt.anchorMax = new Vector2(0.5f, 1f);
                    trt.pivot = new Vector2(0.5f, 0.5f);
                    trt.anchoredPosition = new Vector2(0f, -116f);
                    trt.sizeDelta = new Vector2(780f, 66f);
                }
                Text leg = titleTf.GetComponent<Text>();
                if (leg != null)
                {
                    AttachTmpMirror(
                        mirrors,
                        leg,
                        theme.DisplayFont,
                        44f,
                        TextAlignmentOptions.Center,
                        leg.color,
                        spacing: 3.5f,
                        bold: true,
                        followLegacyColor: true,
                        wrap: true,
                        autoSize: true,
                        minFontSize: 30f,
                        overflow: TextOverflowModes.Ellipsis);
                }
            }

            // Subtitle (generous 2-line height, >=14px gap above divider, ZERO overflow!)
            Transform subTf = FindChildAny(endCard, "EndSubtitleText", "EndSub");
            if (subTf != null)
            {
                if (subTf is RectTransform srt)
                {
                    srt.anchorMin = new Vector2(0.5f, 1f);
                    srt.anchorMax = new Vector2(0.5f, 1f);
                    srt.pivot = new Vector2(0.5f, 0.5f);
                    srt.anchoredPosition = new Vector2(0f, -186f);
                    srt.sizeDelta = new Vector2(760f, 68f);
                }
                Text leg = subTf.GetComponent<Text>();
                if (leg != null)
                {
                    AttachTmpMirror(
                        mirrors,
                        leg,
                        theme.BodyFont,
                        23f,
                        TextAlignmentOptions.Center,
                        ReadableLightColor,
                        spacing: 0.4f,
                        bold: false,
                        followLegacyColor: false,
                        wrap: true,
                        autoSize: true,
                        minFontSize: 18f,
                        overflow: TextOverflowModes.Ellipsis);
                }
            }

            // Hairline Divider
            Transform divTf = FindChildAny(endCard, "EndDivider");
            if (divTf == null && theme.DividerSprite != null)
            {
                GameObject divGo = new GameObject("EndDivider");
                divGo.transform.SetParent(endCard, false);
                divGo.AddComponent<RectTransform>();
                Image dImg = divGo.AddComponent<Image>();
                dImg.raycastTarget = false;
                divTf = divGo.transform;
            }
            if (divTf is RectTransform drt)
            {
                drt.anchorMin = new Vector2(0.5f, 1f);
                drt.anchorMax = new Vector2(0.5f, 1f);
                drt.pivot = new Vector2(0.5f, 0.5f);
                drt.anchoredPosition = new Vector2(0f, -234f);
                drt.sizeDelta = new Vector2(520f, 16f);
                Image dImg = divTf.GetComponent<Image>();
                if (dImg != null && theme.DividerSprite != null)
                {
                    dImg.sprite = theme.DividerSprite;
                    dImg.type = Image.Type.Simple;
                    dImg.preserveAspect = true;
                    dImg.color = Color.white;
                }
            }

            // Stats (generous 240px height, >=44px gap above buttons!)
            Transform statsTf = FindChildAny(endCard, "EndStatsText", "EndStats");
            if (statsTf != null)
            {
                if (statsTf is RectTransform strt)
                {
                    strt.anchorMin = new Vector2(0.5f, 1f);
                    strt.anchorMax = new Vector2(0.5f, 1f);
                    strt.pivot = new Vector2(0.5f, 1f);
                    strt.anchoredPosition = new Vector2(0f, -254f);
                    strt.sizeDelta = new Vector2(760f, 240f);
                }
                Text leg = statsTf.GetComponent<Text>();
                if (leg != null)
                {
                    var tmp = AttachTmpMirror(
                        mirrors,
                        leg,
                        theme.BodyFont,
                        23f,
                        TextAlignmentOptions.Top,
                        BonePrimaryColor,
                        spacing: 0.4f,
                        bold: false,
                        followLegacyColor: false,
                        wrap: true,
                        autoSize: true,
                        minFontSize: 18f,
                        overflow: TextOverflowModes.Ellipsis);
                    if (tmp != null) tmp.lineSpacing = 8f;
                }
            }

            // Side-by-side Try Again & Main Menu buttons
            Sprite btnSprite = PickValidSprite(theme.ButtonSprite, theme.CardSubtleSprite, theme.PanelSprite);
            StyleAnchoredModalButton(mirrors, FindChildAny(endCard, "EndRestartButton", "EndRestartBtn"),
                new Vector2(0.5f, 0f), new Vector2(-158f, 52f), new Vector2(280f, 54f), btnSprite, theme.DisplayFont, 20f, minFontSize: 16f);
            StyleAnchoredModalButton(mirrors, FindChildAny(endCard, "EndMenuButton", "EndMenuBtn"),
                new Vector2(0.5f, 0f), new Vector2(158f, 52f), new Vector2(280f, 54f), btnSprite, theme.DisplayFont, 20f, minFontSize: 16f);
        }

        /// <summary>
        /// Dedicated spacious layout + zero-overflow styling for KutShrineModalPanel (KutShrineStoneFrame),
        /// matching ui_concept_hud_modal in BOTH TR and EN.
        /// </summary>
        public static void ApplyKutShrineLayout(List<TextMirror> mirrors, Transform kutFrame, StylizedModalTheme theme)
        {
            if (kutFrame == null) return;

            Sprite cardSubtle = PickValidSprite(theme.CardSubtleSprite, theme.ButtonSprite, theme.PanelSprite);
            Sprite cardActive = PickValidSprite(theme.CardActiveSprite, cardSubtle);
            Sprite btnSprite = PickValidSprite(theme.ButtonSprite, cardSubtle);
            Sprite crownSprite = PickValidSprite(theme.IconRuneDiamond, theme.IconRunestone);

            if (kutFrame is RectTransform frt)
            {
                frt.anchorMin = new Vector2(0.5f, 0.5f);
                frt.anchorMax = new Vector2(0.5f, 0.5f);
                frt.pivot = new Vector2(0.5f, 0.5f);
                frt.anchoredPosition = Vector2.zero;
                frt.sizeDelta = new Vector2(1340f, 820f);
            }

            Image frameImg = kutFrame.GetComponent<Image>();
            if (frameImg != null && theme.PanelSprite != null)
            {
                ApplySpriteClean(frameImg, theme.PanelSprite, allowSlice: true);
            }

            // Crown turquoise rune diamond crest at top center border
            Transform emblemTf = kutFrame.Find("ShrineEmblem");
            if (emblemTf is RectTransform ert)
            {
                ert.anchorMin = new Vector2(0.5f, 1f);
                ert.anchorMax = new Vector2(0.5f, 1f);
                ert.pivot = new Vector2(0.5f, 0.5f);
                ert.anchoredPosition = new Vector2(0f, -2f);
                ert.sizeDelta = new Vector2(56f, 56f);
                ert.SetAsLastSibling();
                Image eImg = emblemTf.GetComponent<Image>();
                if (eImg != null && crownSprite != null)
                {
                    eImg.sprite = crownSprite;
                    eImg.color = Color.white;
                    eImg.preserveAspect = true;
                }
            }

            // Title & Subtitle & Header Divider
            Transform titleTf = kutFrame.Find("ShrineTitle");
            if (titleTf != null)
            {
                if (titleTf is RectTransform trt)
                {
                    trt.anchorMin = new Vector2(0.5f, 1f);
                    trt.anchorMax = new Vector2(0.5f, 1f);
                    trt.pivot = new Vector2(0.5f, 0.5f);
                    trt.anchoredPosition = new Vector2(0f, -58f);
                    trt.sizeDelta = new Vector2(920f, 56f);
                }
                var tmp = AttachTmpMirror(mirrors, titleTf.GetComponent<Text>(), theme.DisplayFont, 42f,
                    TextAlignmentOptions.Center, Color.white, spacing: 4.5f, bold: true,
                    followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 28f, overflow: TextOverflowModes.Ellipsis);
                if (tmp != null)
                {
                    tmp.enableVertexGradient = true;
                    tmp.colorGradient = TitleBronzeGradient;
                }
            }

            Transform subTf = kutFrame.Find("ShrineSubtitle");
            if (subTf != null)
            {
                if (subTf is RectTransform srt)
                {
                    srt.anchorMin = new Vector2(0.5f, 1f);
                    srt.anchorMax = new Vector2(0.5f, 1f);
                    srt.pivot = new Vector2(0.5f, 0.5f);
                    srt.anchoredPosition = new Vector2(0f, -104f);
                    srt.sizeDelta = new Vector2(1140f, 38f);
                }
                AttachTmpMirror(mirrors, subTf.GetComponent<Text>(), theme.BodyFont, 22f,
                    TextAlignmentOptions.Center, ReadableLightColor, spacing: 0.4f, bold: false,
                    followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 17f, overflow: TextOverflowModes.Ellipsis);
            }

            Transform hdrDiv = kutFrame.Find("HeaderDivider");
            if (hdrDiv is RectTransform hdrRt)
            {
                hdrRt.anchorMin = new Vector2(0.5f, 1f);
                hdrRt.anchorMax = new Vector2(0.5f, 1f);
                hdrRt.pivot = new Vector2(0.5f, 0.5f);
                hdrRt.anchoredPosition = new Vector2(0f, -132f);
                hdrRt.sizeDelta = new Vector2(560f, 16f);
                Image dImg = hdrDiv.GetComponent<Image>();
                if (dImg != null && theme.DividerSprite != null)
                {
                    dImg.sprite = theme.DividerSprite;
                    dImg.type = Image.Type.Simple;
                    dImg.preserveAspect = true;
                    dImg.color = Color.white;
                }
            }

            // Top Row: 3 Spacious Blessing Cards
            float[] colX = { -418f, 0f, 418f };
            string[] blessingNames = { "BlessingCard_BozkurtKeskinligi", "BlessingCard_YelAdimi", "BlessingCard_KutDarbesi" };
            Sprite[] blessingIcons = { theme.IconBlessingWolf, theme.IconBlessingWind, theme.IconBlessingKut };

            for (int i = 0; i < blessingNames.Length; i++)
            {
                Transform cardTf = kutFrame.Find(blessingNames[i]);
                if (cardTf == null) continue;

                if (cardTf is RectTransform crt)
                {
                    crt.anchorMin = new Vector2(0.5f, 1f);
                    crt.anchorMax = new Vector2(0.5f, 1f);
                    crt.pivot = new Vector2(0.5f, 0.5f);
                    crt.anchoredPosition = new Vector2(colX[i], -318f);
                    crt.sizeDelta = new Vector2(400f, 334f);
                }

                Image cImg = cardTf.GetComponent<Image>();
                if (cImg != null && cardSubtle != null)
                {
                    ApplySpriteClean(cImg, cardSubtle, allowSlice: true);
                    AttachHoverSpriteSwap(cardTf.gameObject, cImg, cardSubtle, cardActive);
                }

                Transform icTf = cardTf.Find("CardIcon");
                if (icTf is RectTransform icRt)
                {
                    icRt.anchorMin = new Vector2(0.5f, 1f);
                    icRt.anchorMax = new Vector2(0.5f, 1f);
                    icRt.pivot = new Vector2(0.5f, 0.5f);
                    icRt.anchoredPosition = new Vector2(0f, -48f);
                    icRt.sizeDelta = new Vector2(64f, 64f);
                    Image icImg = icTf.GetComponent<Image>();
                    if (icImg != null)
                    {
                        if (blessingIcons[i] != null)
                        {
                            icImg.sprite = blessingIcons[i];
                            icImg.color = Color.white;
                        }
                        icImg.preserveAspect = true;
                    }
                }

                Transform cTitle = cardTf.Find("CardTitle");
                if (cTitle != null)
                {
                    if (cTitle is RectTransform ctRt)
                    {
                        ctRt.anchorMin = new Vector2(0.5f, 1f);
                        ctRt.anchorMax = new Vector2(0.5f, 1f);
                        ctRt.pivot = new Vector2(0.5f, 0.5f);
                        ctRt.anchoredPosition = new Vector2(0f, -104f);
                        ctRt.sizeDelta = new Vector2(360f, 38f);
                    }
                    AttachTmpMirror(mirrors, cTitle.GetComponent<Text>(), theme.DisplayFont, 26f,
                        TextAlignmentOptions.Center, BonePrimaryColor, spacing: 1.5f, bold: true,
                        followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 20f, overflow: TextOverflowModes.Ellipsis);
                }

                Transform cTag = FindChildAny(cardTf, "CardTag", "CardType");
                if (cTag != null)
                {
                    if (cTag is RectTransform tgRt)
                    {
                        tgRt.anchorMin = new Vector2(0.5f, 1f);
                        tgRt.anchorMax = new Vector2(0.5f, 1f);
                        tgRt.pivot = new Vector2(0.5f, 0.5f);
                        tgRt.anchoredPosition = new Vector2(0f, -134f);
                        tgRt.sizeDelta = new Vector2(360f, 26f);
                    }
                    AttachTmpMirror(mirrors, cTag.GetComponent<Text>(), theme.BodyFont, 16f,
                        TextAlignmentOptions.Center, i == 2 ? TurquoiseAccentColor : AntiqueBronzeColor,
                        spacing: 1.2f, bold: false, followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 13f,
                        overflow: TextOverflowModes.Ellipsis);
                }

                Transform cDesc = cardTf.Find("CardDesc");
                if (cDesc != null)
                {
                    if (cDesc is RectTransform dRt)
                    {
                        dRt.anchorMin = new Vector2(0.5f, 1f);
                        dRt.anchorMax = new Vector2(0.5f, 1f);
                        dRt.pivot = new Vector2(0.5f, 1f);
                        dRt.anchoredPosition = new Vector2(0f, -156f);
                        dRt.sizeDelta = new Vector2(356f, 104f);
                    }
                    var descTmp = AttachTmpMirror(mirrors, cDesc.GetComponent<Text>(), theme.BodyFont, 21f,
                        TextAlignmentOptions.Top, ReadableLightColor, spacing: 0.2f, bold: false,
                        followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 17f, overflow: TextOverflowModes.Ellipsis);
                    if (descTmp != null) descTmp.lineSpacing = 6f;
                }

                Button claimBtn = cardTf.GetComponentInChildren<Button>(true);
                if (claimBtn != null)
                {
                    StyleAnchoredModalButton(mirrors, claimBtn.transform,
                        new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(310f, 48f),
                        btnSprite, theme.DisplayFont, 20f, minFontSize: 15f);
                }
            }

            // Mid Divider & Exchange Section Header
            Transform midDiv = kutFrame.Find("MidDivider");
            if (midDiv is RectTransform midRt)
            {
                midRt.anchorMin = new Vector2(0.5f, 1f);
                midRt.anchorMax = new Vector2(0.5f, 1f);
                midRt.pivot = new Vector2(0.5f, 0.5f);
                midRt.anchoredPosition = new Vector2(0f, -504f);
                midRt.sizeDelta = new Vector2(760f, 14f);
                Image dImg = midDiv.GetComponent<Image>();
                if (dImg != null && theme.DividerSprite != null)
                {
                    dImg.sprite = theme.DividerSprite;
                    dImg.type = Image.Type.Simple;
                    dImg.preserveAspect = true;
                    dImg.color = Color.white;
                }
            }

            Transform exIcon = kutFrame.Find("ExchangeFangIcon");
            if (exIcon is RectTransform exIcRt)
            {
                exIcRt.anchorMin = new Vector2(0.5f, 1f);
                exIcRt.anchorMax = new Vector2(0.5f, 1f);
                exIcRt.pivot = new Vector2(0.5f, 0.5f);
                exIcRt.anchoredPosition = new Vector2(-596f, -534f);
                exIcRt.sizeDelta = new Vector2(28f, 28f);
                Image ei = exIcon.GetComponent<Image>();
                if (ei != null && theme.IconWolfFang != null)
                {
                    ei.sprite = theme.IconWolfFang;
                    ei.color = Color.white;
                    ei.preserveAspect = true;
                }
            }

            Transform exHdr = kutFrame.Find("ExchangeHeader");
            if (exHdr != null)
            {
                if (exHdr is RectTransform ehRt)
                {
                    ehRt.anchorMin = new Vector2(0.5f, 1f);
                    ehRt.anchorMax = new Vector2(0.5f, 1f);
                    ehRt.pivot = new Vector2(0f, 0.5f);
                    ehRt.anchoredPosition = new Vector2(-572f, -534f);
                    ehRt.sizeDelta = new Vector2(560f, 34f);
                }
                AttachTmpMirror(mirrors, exHdr.GetComponent<Text>(), theme.DisplayFont, 22f,
                    TextAlignmentOptions.MidlineLeft, AntiqueBronzeColor, spacing: 2.2f, bold: true,
                    followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 17f, overflow: TextOverflowModes.Ellipsis);
            }

            Transform fangCnt = kutFrame.Find("ShrineFangCount");
            if (fangCnt != null)
            {
                if (fangCnt is RectTransform fcRt)
                {
                    fcRt.anchorMin = new Vector2(0.5f, 1f);
                    fcRt.anchorMax = new Vector2(0.5f, 1f);
                    fcRt.pivot = new Vector2(1f, 0.5f);
                    fcRt.anchoredPosition = new Vector2(610f, -534f);
                    fcRt.sizeDelta = new Vector2(380f, 34f);
                }
                AttachTmpMirror(mirrors, fangCnt.GetComponent<Text>(), theme.BodyFont, 22f,
                    TextAlignmentOptions.MidlineRight, BonePrimaryColor, spacing: 0.4f, bold: true,
                    followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 17f, overflow: TextOverflowModes.Ellipsis);
            }

            // Bottom Row: 3 Jackal Fang Exchange Cards (generous padding, ZERO overflow in TR & EN!)
            string[] exchangeNames = { "Exchange_HealingPotion", "Exchange_MaxHealthAndHeal", "Exchange_SwordDamageBoost" };
            Sprite[] exchangeIcons =
            {
                theme.IconFlask,
                PickValidSprite(theme.IconBlessingKut, theme.IconRuneDiamond, theme.IconRunestone),
                PickValidSprite(theme.IconBlessingWolf, theme.IconWolfFang)
            };

            for (int i = 0; i < exchangeNames.Length; i++)
            {
                Transform exTf = kutFrame.Find(exchangeNames[i]);
                if (exTf == null) continue;

                if (exTf is RectTransform exRt)
                {
                    exRt.anchorMin = new Vector2(0.5f, 1f);
                    exRt.anchorMax = new Vector2(0.5f, 1f);
                    exRt.pivot = new Vector2(0.5f, 0.5f);
                    exRt.anchoredPosition = new Vector2(colX[i], -636f);
                    exRt.sizeDelta = new Vector2(400f, 146f);
                }

                Button exBtn = exTf.GetComponent<Button>();
                ConfigureStylizedButton(exBtn, cardSubtle, cardActive);

                Transform iconTf = exTf.Find("ExchangeIcon");
                if (iconTf is RectTransform icRt)
                {
                    icRt.anchorMin = new Vector2(0f, 0.5f);
                    icRt.anchorMax = new Vector2(0f, 0.5f);
                    icRt.pivot = new Vector2(0f, 0.5f);
                    icRt.anchoredPosition = new Vector2(16f, 0f);
                    icRt.sizeDelta = new Vector2(52f, 52f);
                    Image iImg = iconTf.GetComponent<Image>();
                    if (iImg != null)
                    {
                        if (exchangeIcons[i] != null)
                        {
                            iImg.sprite = exchangeIcons[i];
                            iImg.color = Color.white;
                        }
                        iImg.preserveAspect = true;
                    }
                }

                Transform exTitle = exTf.Find("ExchangeTitle");
                if (exTitle != null)
                {
                    if (exTitle is RectTransform etRt)
                    {
                        etRt.anchorMin = new Vector2(0f, 1f);
                        etRt.anchorMax = new Vector2(0f, 1f);
                        etRt.pivot = new Vector2(0f, 1f);
                        etRt.anchoredPosition = new Vector2(80f, -14f);
                        etRt.sizeDelta = new Vector2(304f, 32f);
                    }
                    AttachTmpMirror(mirrors, exTitle.GetComponent<Text>(), theme.BodyFont, 21f,
                        TextAlignmentOptions.MidlineLeft, BonePrimaryColor, spacing: 0.3f, bold: true,
                        followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 17f, overflow: TextOverflowModes.Ellipsis);
                }

                Transform exCost = exTf.Find("ExchangeCost");
                if (exCost != null)
                {
                    if (exCost is RectTransform ecRt)
                    {
                        ecRt.anchorMin = new Vector2(0f, 1f);
                        ecRt.anchorMax = new Vector2(0f, 1f);
                        ecRt.pivot = new Vector2(0f, 1f);
                        ecRt.anchoredPosition = new Vector2(80f, -48f);
                        ecRt.sizeDelta = new Vector2(304f, 26f);
                    }
                    AttachTmpMirror(mirrors, exCost.GetComponent<Text>(), theme.BodyFont, 18f,
                        TextAlignmentOptions.MidlineLeft, AntiqueBronzeColor, spacing: 0.2f, bold: false,
                        followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 15f, overflow: TextOverflowModes.Ellipsis);
                }

                Transform exSummary = exTf.Find("ExchangeSummary");
                if (exSummary != null)
                {
                    if (exSummary is RectTransform esRt)
                    {
                        esRt.anchorMin = new Vector2(0f, 1f);
                        esRt.anchorMax = new Vector2(0f, 1f);
                        esRt.pivot = new Vector2(0f, 1f);
                        esRt.anchoredPosition = new Vector2(80f, -76f);
                        esRt.sizeDelta = new Vector2(304f, 58f);
                    }
                    var sumTmp = AttachTmpMirror(mirrors, exSummary.GetComponent<Text>(), theme.BodyFont, 18f,
                        TextAlignmentOptions.TopLeft, ExchangeSummaryColor, spacing: 0.15f, bold: false,
                        followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 14.5f, overflow: TextOverflowModes.Ellipsis);
                    if (sumTmp != null) sumTmp.lineSpacing = 4f;
                }
            }

            // Bottom Leave Button (>= 41px clear gap below exchange row!)
            StyleAnchoredModalButton(mirrors, kutFrame.Find("ShrineCloseButton"),
                new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(260f, 52f),
                btnSprite, theme.DisplayFont, 20f, minFontSize: 16f);
        }

        /// <summary>
        /// Cleans up PausePanel (PauseFrame / PauseCard), unifies Settings button, hides standalone
        /// language/pixel clutter, and re-spaces remaining buttons with identical vertical rhythm.
        /// </summary>
        public static void ApplyPauseLayout(
            List<TextMirror> mirrors,
            Transform pauseCard,
            StylizedModalTheme theme,
            UnityAction openSettingsCallback)
        {
            if (pauseCard == null) return;

            Sprite btnSprite = PickValidSprite(theme.ButtonSprite, theme.CardSubtleSprite, theme.PanelSprite);

            if (pauseCard is RectTransform prt)
            {
                prt.anchorMin = new Vector2(0.5f, 0.5f);
                prt.anchorMax = new Vector2(0.5f, 0.5f);
                prt.pivot = new Vector2(0.5f, 0.5f);
                prt.anchoredPosition = Vector2.zero;
                prt.sizeDelta = new Vector2(580f, 560f);
            }

            Image bg = pauseCard.GetComponent<Image>();
            if (bg != null && theme.PanelSprite != null)
            {
                ApplySpriteClean(bg, theme.PanelSprite, allowSlice: true);
            }

            // Title
            Transform titleTf = pauseCard.Find("PauseTitle");
            if (titleTf != null)
            {
                if (titleTf is RectTransform trt)
                {
                    trt.anchorMin = new Vector2(0.5f, 1f);
                    trt.anchorMax = new Vector2(0.5f, 1f);
                    trt.pivot = new Vector2(0.5f, 0.5f);
                    trt.anchoredPosition = new Vector2(0f, -54f);
                    trt.sizeDelta = new Vector2(480f, 54f);
                }
                var tmp = AttachTmpMirror(mirrors, titleTf.GetComponent<Text>(), theme.DisplayFont, 38f,
                    TextAlignmentOptions.Center, Color.white, spacing: 4.5f, bold: true,
                    followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 26f, overflow: TextOverflowModes.Ellipsis);
                if (tmp != null)
                {
                    tmp.enableVertexGradient = true;
                    tmp.colorGradient = TitleBronzeGradient;
                }
            }

            // Divider
            Transform divTf = pauseCard.Find("PauseDivider");
            if (divTf == null && theme.DividerSprite != null)
            {
                GameObject divGo = new GameObject("PauseDivider");
                divGo.transform.SetParent(pauseCard, false);
                divGo.AddComponent<RectTransform>();
                Image dImg = divGo.AddComponent<Image>();
                dImg.raycastTarget = false;
                divTf = divGo.transform;
            }
            if (divTf is RectTransform drt)
            {
                drt.anchorMin = new Vector2(0.5f, 1f);
                drt.anchorMax = new Vector2(0.5f, 1f);
                drt.pivot = new Vector2(0.5f, 0.5f);
                drt.anchoredPosition = new Vector2(0f, -98f);
                drt.sizeDelta = new Vector2(380f, 16f);
                Image dImg = divTf.GetComponent<Image>();
                if (dImg != null && theme.DividerSprite != null)
                {
                    dImg.sprite = theme.DividerSprite;
                    dImg.type = Image.Type.Simple;
                    dImg.preserveAspect = true;
                    dImg.color = Color.white;
                }
            }

            // Hide standalone language & pixel buttons
            HideChildIfPresent(pauseCard, "PauseLangButton");
            HideChildIfPresent(pauseCard, "PauseLangButtonRuntime");
            HideChildIfPresent(pauseCard, "TogglePixelButton");

            // Wire unified Settings button
            Transform settingsTf = FindChildAny(pauseCard, "PauseMuteAudioButton", "PauseMuteButton", "PauseMuteButtonRuntime");
            if (settingsTf != null)
            {
                Button sBtn = settingsTf.GetComponent<Button>();
                if (sBtn != null && openSettingsCallback != null)
                {
                    sBtn.onClick.RemoveAllListeners();
                    sBtn.onClick.AddListener(openSettingsCallback);
                }
            }

            // Collect ordered active buttons and distribute evenly
            Transform[] ordered =
            {
                pauseCard.Find("ResumeButton"),
                pauseCard.Find("PauseSaveButton"),
                settingsTf,
                pauseCard.Find("PauseRestartButton"),
                pauseCard.Find("PauseMenuButton")
            };

            List<Transform> activeBtns = new List<Transform>(5);
            for (int i = 0; i < ordered.Length; i++)
            {
                if (ordered[i] != null && ordered[i].gameObject.activeSelf && !activeBtns.Contains(ordered[i]))
                {
                    activeBtns.Add(ordered[i]);
                }
            }

            int count = activeBtns.Count;
            if (count > 0)
            {
                float topY = -158f;
                float bottomY = -486f;
                float step = count > 1 ? (bottomY - topY) / (count - 1) : 0f;

                for (int i = 0; i < count; i++)
                {
                    Transform bTf = activeBtns[i];
                    float posY = count > 1 ? topY + step * i : -310f;
                    var lblTmp = StyleAnchoredModalButton(
                        mirrors,
                        bTf,
                        new Vector2(0.5f, 1f),
                        new Vector2(0f, posY),
                        new Vector2(360f, 56f),
                        btnSprite,
                        theme.DisplayFont,
                        22f,
                        minFontSize: 17f);

                    if (bTf == settingsTf && lblTmp != null)
                    {
                        MarkMirrorIdentity(mirrors, lblTmp, isSettings: true);
                    }
                }
            }
        }

        /// <summary>
        /// Elevates InventoryPanel (InventoryFrame / InvCard) to obsidian hairline + subtle cards
        /// with guaranteed wrapped/auto-sized text safety.
        /// </summary>
        public static void ApplyInventoryLayout(List<TextMirror> mirrors, Transform invCard, StylizedModalTheme theme)
        {
            if (invCard == null) return;

            bool isRichGrid = invCard.name == "InventoryFrame";
            Sprite cardSubtle = PickValidSprite(theme.CardSubtleSprite, theme.ButtonSprite, theme.PanelSprite);
            Sprite btnSprite = PickValidSprite(theme.ButtonSprite, cardSubtle);
            Sprite relicSprite = PickValidSprite(theme.IconRuneDiamond, theme.IconRunestone);

            if (invCard is RectTransform irt)
            {
                irt.anchorMin = new Vector2(0.5f, 0.5f);
                irt.anchorMax = new Vector2(0.5f, 0.5f);
                irt.pivot = new Vector2(0.5f, 0.5f);
                irt.anchoredPosition = Vector2.zero;
                irt.sizeDelta = isRichGrid ? new Vector2(860f, 590f) : new Vector2(760f, 520f);
            }

            Image bg = invCard.GetComponent<Image>();
            if (bg != null && theme.PanelSprite != null)
            {
                ApplySpriteClean(bg, theme.PanelSprite, allowSlice: true);
            }

            Transform titleTf = FindChildAny(invCard, "InventoryTitle", "InvTitle");
            if (titleTf != null)
            {
                if (titleTf is RectTransform trt)
                {
                    trt.anchorMin = new Vector2(0.5f, 1f);
                    trt.anchorMax = new Vector2(0.5f, 1f);
                    trt.pivot = new Vector2(0.5f, 0.5f);
                    trt.anchoredPosition = new Vector2(0f, -52f);
                    trt.sizeDelta = new Vector2(700f, 52f);
                }
                var tmp = AttachTmpMirror(mirrors, titleTf.GetComponent<Text>(), theme.DisplayFont, 40f,
                    TextAlignmentOptions.Center, Color.white, spacing: 4.5f, bold: true,
                    followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 28f, overflow: TextOverflowModes.Ellipsis);
                if (tmp != null)
                {
                    tmp.enableVertexGradient = true;
                    tmp.colorGradient = TitleBronzeGradient;
                }
            }

            Transform divTf = invCard.Find("InventoryDivider");
            if (divTf is RectTransform drt)
            {
                drt.anchorMin = new Vector2(0.5f, 1f);
                drt.anchorMax = new Vector2(0.5f, 1f);
                drt.pivot = new Vector2(0.5f, 0.5f);
                drt.anchoredPosition = new Vector2(0f, -96f);
                drt.sizeDelta = new Vector2(520f, 16f);
                Image dImg = divTf.GetComponent<Image>();
                if (dImg != null && theme.DividerSprite != null)
                {
                    dImg.sprite = theme.DividerSprite;
                    dImg.type = Image.Type.Simple;
                    dImg.preserveAspect = true;
                    dImg.color = Color.white;
                }
            }

            if (isRichGrid)
            {
                StyleInventorySlotCard(mirrors, invCard.Find("InvPotionSlot"), cardSubtle, theme.IconFlask, theme, new Vector2(-260f, -220f));
                StyleInventorySlotCard(mirrors, invCard.Find("InvFangSlot"), cardSubtle, theme.IconWolfFang, theme, new Vector2(0f, -220f));
                StyleInventorySlotCard(mirrors, invCard.Find("InvRelicSlot"), cardSubtle, relicSprite, theme, new Vector2(260f, -220f));

                Transform sumTf = invCard.Find("InventorySummaryText");
                if (sumTf != null)
                {
                    if (sumTf is RectTransform srt)
                    {
                        srt.anchorMin = new Vector2(0.5f, 1f);
                        srt.anchorMax = new Vector2(0.5f, 1f);
                        srt.pivot = new Vector2(0.5f, 1f);
                        srt.anchoredPosition = new Vector2(0f, -336f);
                        srt.sizeDelta = new Vector2(760f, 156f);
                    }
                    var tmp = AttachTmpMirror(mirrors, sumTf.GetComponent<Text>(), theme.BodyFont, 21f,
                        TextAlignmentOptions.Top, ReadableLightColor, spacing: 0.3f, bold: false,
                        followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 16.5f, overflow: TextOverflowModes.Ellipsis);
                    if (tmp != null) tmp.lineSpacing = 6f;
                }
            }
            else
            {
                Transform listTf = invCard.Find("InvList");
                if (listTf != null)
                {
                    if (listTf is RectTransform lrt)
                    {
                        lrt.anchorMin = new Vector2(0.06f, 0.20f);
                        lrt.anchorMax = new Vector2(0.94f, 0.78f);
                        lrt.offsetMin = Vector2.zero;
                        lrt.offsetMax = Vector2.zero;
                    }
                    var tmp = AttachTmpMirror(mirrors, listTf.GetComponent<Text>(), theme.BodyFont, 21f,
                        TextAlignmentOptions.Top, ReadableLightColor, spacing: 0.3f, bold: false,
                        followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 16.5f, overflow: TextOverflowModes.Ellipsis);
                    if (tmp != null) tmp.lineSpacing = 6f;
                }
            }

            StyleAnchoredModalButton(mirrors, FindChildAny(invCard, "UsePotionButton", "UsePotionBtn"),
                new Vector2(0.5f, 0f), new Vector2(-160f, 46f), new Vector2(280f, 54f), btnSprite, theme.DisplayFont, 20f, minFontSize: 16f);
            StyleAnchoredModalButton(mirrors, FindChildAny(invCard, "InventoryCloseButton", "InvCloseBtn"),
                new Vector2(0.5f, 0f), new Vector2(160f, 46f), new Vector2(280f, 54f), btnSprite, theme.DisplayFont, 20f, minFontSize: 16f);
        }

        private static void StyleInventorySlotCard(
            List<TextMirror> mirrors,
            Transform slotTf,
            Sprite cardSprite,
            Sprite iconSprite,
            StylizedModalTheme theme,
            Vector2 topAnchoredPos)
        {
            if (slotTf == null) return;

            if (slotTf is RectTransform srt)
            {
                srt.anchorMin = new Vector2(0.5f, 1f);
                srt.anchorMax = new Vector2(0.5f, 1f);
                srt.pivot = new Vector2(0.5f, 0.5f);
                srt.anchoredPosition = topAnchoredPos;
                srt.sizeDelta = new Vector2(236f, 192f);
            }

            Image bg = slotTf.GetComponent<Image>();
            if (bg != null && cardSprite != null)
            {
                ApplySpriteClean(bg, cardSprite, allowSlice: true);
            }

            Transform ic = slotTf.Find("Icon");
            if (ic is RectTransform icRt)
            {
                icRt.anchorMin = new Vector2(0.5f, 1f);
                icRt.anchorMax = new Vector2(0.5f, 1f);
                icRt.pivot = new Vector2(0.5f, 0.5f);
                icRt.anchoredPosition = new Vector2(0f, -58f);
                icRt.sizeDelta = new Vector2(74f, 74f);
                Image iImg = ic.GetComponent<Image>();
                if (iImg != null && iconSprite != null)
                {
                    iImg.sprite = iconSprite;
                    iImg.color = Color.white;
                    iImg.preserveAspect = true;
                }
            }

            Transform nameTf = slotTf.Find("Name");
            if (nameTf != null)
            {
                if (nameTf is RectTransform nrt)
                {
                    nrt.anchorMin = new Vector2(0.5f, 0f);
                    nrt.anchorMax = new Vector2(0.5f, 0f);
                    nrt.pivot = new Vector2(0.5f, 0.5f);
                    nrt.anchoredPosition = new Vector2(0f, 66f);
                    nrt.sizeDelta = new Vector2(212f, 34f);
                }
                AttachTmpMirror(mirrors, nameTf.GetComponent<Text>(), theme.BodyFont, 22f,
                    TextAlignmentOptions.Center, BonePrimaryColor, spacing: 0.4f, bold: true,
                    followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 17f, overflow: TextOverflowModes.Ellipsis);
            }

            Transform valTf = FindChildAny(slotTf, "Count", "Status");
            if (valTf != null)
            {
                if (valTf is RectTransform vrt)
                {
                    vrt.anchorMin = new Vector2(0.5f, 0f);
                    vrt.anchorMax = new Vector2(0.5f, 0f);
                    vrt.pivot = new Vector2(0.5f, 0.5f);
                    vrt.anchoredPosition = new Vector2(0f, 28f);
                    vrt.sizeDelta = new Vector2(212f, 34f);
                }
                AttachTmpMirror(mirrors, valTf.GetComponent<Text>(), theme.DisplayFont, 24f,
                    TextAlignmentOptions.Center, AntiqueBronzeColor, spacing: 1.0f, bold: true,
                    followLegacyColor: false, wrap: true, autoSize: true, minFontSize: 18f, overflow: TextOverflowModes.Ellipsis);
            }
        }

        private static TextMeshProUGUI StyleAnchoredModalButton(
            List<TextMirror> mirrors,
            Transform btnTf,
            Vector2 anchor,
            Vector2 pos,
            Vector2 size,
            Sprite btnSprite,
            TMP_FontAsset font,
            float fontSize,
            float minFontSize = 11f)
        {
            if (btnTf == null) return null;

            if (btnTf is RectTransform rt)
            {
                rt.anchorMin = anchor;
                rt.anchorMax = anchor;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = pos;
                rt.sizeDelta = size;
            }

            Button btn = btnTf.GetComponent<Button>();
            ConfigureStylizedButton(btn, btnSprite);

            Text lbl = btnTf.GetComponentInChildren<Text>(true);
            if (lbl == null) return null;

            PadButtonLabelRect(lbl.rectTransform);
            return AttachTmpMirror(
                mirrors,
                lbl,
                font,
                fontSize,
                TextAlignmentOptions.Center,
                BonePrimaryColor,
                spacing: 2.0f,
                bold: true,
                followLegacyColor: false,
                wrap: true,
                autoSize: true,
                minFontSize: minFontSize,
                overflow: TextOverflowModes.Ellipsis);
        }

        private static void AttachHoverSpriteSwap(GameObject target, Image targetImage, Sprite idleSprite, Sprite activeSprite)
        {
            if (target == null || targetImage == null || idleSprite == null || activeSprite == null || idleSprite == activeSprite)
                return;

            EventTrigger trigger = target.GetComponent<EventTrigger>();
            if (trigger == null)
                trigger = target.AddComponent<EventTrigger>();

            if (trigger.triggers == null)
                trigger.triggers = new List<EventTrigger.Entry>(2);

            EventTrigger.Entry enterEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enterEntry.callback.AddListener(_ =>
            {
                Button childBtn = target != null ? target.GetComponentInChildren<Button>(true) : null;
                if (childBtn != null && !childBtn.interactable) return;
                if (targetImage != null && activeSprite != null)
                {
                    targetImage.sprite = activeSprite;
                }
            });
            trigger.triggers.Add(enterEntry);

            EventTrigger.Entry exitEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exitEntry.callback.AddListener(_ =>
            {
                Button childBtn = target != null ? target.GetComponentInChildren<Button>(true) : null;
                if (childBtn != null && !childBtn.interactable) return;
                if (targetImage != null && idleSprite != null)
                {
                    targetImage.sprite = idleSprite;
                }
            });
            trigger.triggers.Add(exitEntry);
        }

        private static void PadButtonLabelRect(RectTransform rt)
        {
            if (rt == null) return;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(10f, 3f);
            rt.offsetMax = new Vector2(-10f, -3f);
        }

        private static bool IsCardContentLabel(string lowerName, RectTransform rt)
        {
            if (lowerName.Contains("summary") || lowerName.Contains("desc") || lowerName.Contains("cost") ||
                lowerName.Contains("subtitle") || lowerName.Contains("stats") || lowerName.Contains("body") ||
                lowerName.Contains("tag") || lowerName.Contains("type") || lowerName.Contains("status") ||
                lowerName.Contains("count") || lowerName.Contains("list") || lowerName.Contains("exchangetitle") ||
                lowerName.Contains("cardtitle") || lowerName == "endsub")
            {
                return true;
            }

            if (rt != null && rt.rect.height > 44f)
            {
                return true;
            }

            return false;
        }

        private static Transform FindChildAny(Transform parent, params string[] names)
        {
            if (parent == null || names == null) return null;
            for (int i = 0; i < names.Length; i++)
            {
                Transform c = parent.Find(names[i]);
                if (c != null) return c;
            }
            return null;
        }

        private static void HideChildIfPresent(Transform parent, string childName)
        {
            if (parent == null) return;
            Transform c = parent.Find(childName);
            if (c != null) c.gameObject.SetActive(false);
        }

        private static TextAlignmentOptions ConvertAlign(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.MidlineLeft;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.MidlineRight;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.Center;
            }
        }
    }
}
