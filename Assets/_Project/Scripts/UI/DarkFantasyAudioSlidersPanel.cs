using TMPro;
using UnityEngine;
using UnityEngine.UI;
using IssizOrman.Audio;
using IssizOrman.Data;

namespace IssizOrman.UI
{
    /// <summary>
    /// Reusable dark-fantasy Music & SFX volume slider widget (Main Menu & Pause Menu).
    /// Syncs live with AudioManager (PlayerPrefs persisted) and instant TR/EN localization.
    /// </summary>
    public class DarkFantasyAudioSlidersPanel : MonoBehaviour
    {
        private Slider _musicSlider;
        private Slider _sfxSlider;
        private TMP_Text _musicLabel;
        private TMP_Text _sfxLabel;
        private TMP_Text _musicValueText;
        private TMP_Text _sfxValueText;
        private bool _suppressCallbacks;

        public static DarkFantasyAudioSlidersPanel Create(
            Transform parent,
            string name,
            TMP_FontAsset font,
            Sprite trackBg,
            Sprite fillSprite,
            Sprite knobSprite,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            float width,
            bool compact)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            RectTransform rt = root.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(width, compact ? 64f : 76f);

            DarkFantasyAudioSlidersPanel panel = root.AddComponent<DarkFantasyAudioSlidersPanel>();
            panel.BuildRows(font, trackBg, fillSprite, knobSprite, width, compact);
            panel.SyncFromAudioManager();
            return panel;
        }

        private void OnEnable()
        {
            LocalizationService.OnLanguageChanged += HandleLanguageChanged;
            if (AudioManager.Instance != null)
                AudioManager.Instance.OnUserVolumesChanged += HandleAudioVolumesChanged;

            RefreshLocalizedLabels();
            SyncFromAudioManager();
        }

        private void OnDisable()
        {
            LocalizationService.OnLanguageChanged -= HandleLanguageChanged;
            if (AudioManager.Instance != null)
                AudioManager.Instance.OnUserVolumesChanged -= HandleAudioVolumesChanged;
        }

        private void HandleLanguageChanged(GameLanguage _)
        {
            RefreshLocalizedLabels();
        }

        private void HandleAudioVolumesChanged(float musicVol, float sfxVol)
        {
            ApplySliderValues(musicVol, sfxVol);
        }

        public void SyncFromAudioManager()
        {
            AudioManager am = AudioManager.Instance;
            float mus = am != null ? am.MusicUserVolume : PlayerPrefs.GetFloat("IssizOrman_MusicUserVolume", 1f);
            float sfx = am != null ? am.SfxUserVolume : PlayerPrefs.GetFloat("IssizOrman_SfxUserVolume", 1f);
            ApplySliderValues(mus, sfx);
        }

        private void ApplySliderValues(float musicVol, float sfxVol)
        {
            _suppressCallbacks = true;
            if (_musicSlider != null) _musicSlider.SetValueWithoutNotify(musicVol);
            if (_sfxSlider != null) _sfxSlider.SetValueWithoutNotify(sfxVol);
            if (_musicValueText != null) _musicValueText.text = $"{Mathf.RoundToInt(musicVol * 100f)}%";
            if (_sfxValueText != null) _sfxValueText.text = $"{Mathf.RoundToInt(sfxVol * 100f)}%";
            _suppressCallbacks = false;
        }

        private void RefreshLocalizedLabels()
        {
            bool en = LocalizationService.IsEnglish;
            if (_musicLabel != null) _musicLabel.text = en ? "MUSIC" : "MÜZİK";
            if (_sfxLabel != null) _sfxLabel.text = en ? "SFX" : "SESLER";
        }

        private void BuildRows(TMP_FontAsset font, Sprite trackBg, Sprite fillSprite, Sprite knobSprite, float width, bool compact)
        {
            float rowHeight = compact ? 28f : 34f;
            float rowGap = compact ? 6f : 8f;

            BuildSingleRow(
                "MusicRow",
                yOffset: (rowHeight + rowGap) * 0.5f,
                width: width,
                height: rowHeight,
                font: font,
                trackBg: trackBg,
                fillSprite: fillSprite,
                knobSprite: knobSprite,
                fillTint: new Color(0.76f, 0.62f, 0.36f, 1f),
                out _musicLabel,
                out _musicSlider,
                out _musicValueText);

            BuildSingleRow(
                "SfxRow",
                yOffset: -(rowHeight + rowGap) * 0.5f,
                width: width,
                height: rowHeight,
                font: font,
                trackBg: trackBg,
                fillSprite: fillSprite,
                knobSprite: knobSprite,
                fillTint: new Color(0.45f, 0.74f, 0.72f, 1f),
                out _sfxLabel,
                out _sfxSlider,
                out _sfxValueText);

            _musicSlider.onValueChanged.AddListener(v =>
            {
                if (_suppressCallbacks) return;
                if (_musicValueText != null) _musicValueText.text = $"{Mathf.RoundToInt(v * 100f)}%";
                if (AudioManager.Instance != null) AudioManager.Instance.SetMusicUserVolume(v);
            });

            _sfxSlider.onValueChanged.AddListener(v =>
            {
                if (_suppressCallbacks) return;
                if (_sfxValueText != null) _sfxValueText.text = $"{Mathf.RoundToInt(v * 100f)}%";
                if (AudioManager.Instance != null) AudioManager.Instance.SetSfxUserVolume(v);
            });

            RefreshLocalizedLabels();
        }

        private void BuildSingleRow(
            string rowName,
            float yOffset,
            float width,
            float height,
            TMP_FontAsset font,
            Sprite trackBg,
            Sprite fillSprite,
            Sprite knobSprite,
            Color fillTint,
            out TMP_Text labelTxt,
            out Slider slider,
            out TMP_Text valTxt)
        {
            GameObject row = new GameObject(rowName);
            row.transform.SetParent(transform, false);
            RectTransform rrt = row.AddComponent<RectTransform>();
            rrt.anchorMin = new Vector2(0f, 0.5f);
            rrt.anchorMax = new Vector2(1f, 0.5f);
            rrt.pivot = new Vector2(0.5f, 0.5f);
            rrt.anchoredPosition = new Vector2(0f, yOffset);
            rrt.sizeDelta = new Vector2(0f, height);

            // Left label ("MÜZİK" / "SESLER")
            GameObject lblObj = new GameObject("Label");
            lblObj.transform.SetParent(row.transform, false);
            RectTransform lrt = lblObj.AddComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(0f, 1f);
            lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = new Vector2(0f, 0f);
            lrt.sizeDelta = new Vector2(88f, 0f);
            labelTxt = lblObj.AddComponent<TextMeshProUGUI>();
            if (font != null) labelTxt.font = font;
            labelTxt.fontSize = 14f;
            labelTxt.characterSpacing = 3f;
            labelTxt.color = new Color(0.76f, 0.78f, 0.80f, 0.92f);
            labelTxt.alignment = TextAlignmentOptions.MidlineLeft;
            labelTxt.raycastTarget = false;

            // Right percentage value ("100%")
            GameObject valObj = new GameObject("Value");
            valObj.transform.SetParent(row.transform, false);
            RectTransform vrt = valObj.AddComponent<RectTransform>();
            vrt.anchorMin = new Vector2(1f, 0f);
            vrt.anchorMax = new Vector2(1f, 1f);
            vrt.pivot = new Vector2(1f, 0.5f);
            vrt.anchoredPosition = Vector2.zero;
            vrt.sizeDelta = new Vector2(46f, 0f);
            valTxt = valObj.AddComponent<TextMeshProUGUI>();
            if (font != null) valTxt.font = font;
            valTxt.fontSize = 13f;
            valTxt.color = new Color(0.84f, 0.80f, 0.72f, 0.90f);
            valTxt.alignment = TextAlignmentOptions.MidlineRight;
            valTxt.raycastTarget = false;

            // Center forged-iron slider
            GameObject slObj = new GameObject("Slider");
            slObj.transform.SetParent(row.transform, false);
            RectTransform srt = slObj.AddComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 0.5f);
            srt.anchorMax = new Vector2(1f, 0.5f);
            srt.offsetMin = new Vector2(92f, -10f);
            srt.offsetMax = new Vector2(-52f, 10f);

            // Background track
            GameObject bgObj = new GameObject("TrackBg");
            bgObj.transform.SetParent(slObj.transform, false);
            RectTransform bgrt = bgObj.AddComponent<RectTransform>();
            bgrt.anchorMin = new Vector2(0f, 0.32f);
            bgrt.anchorMax = new Vector2(1f, 0.68f);
            bgrt.offsetMin = Vector2.zero;
            bgrt.offsetMax = Vector2.zero;
            Image bgImg = bgObj.AddComponent<Image>();
            bgImg.sprite = trackBg;
            bgImg.color = new Color(0.14f, 0.17f, 0.20f, 0.92f);

            // Thin antique-bronze border line under track
            GameObject rimObj = new GameObject("TrackRim");
            rimObj.transform.SetParent(bgObj.transform, false);
            RectTransform rimRt = rimObj.AddComponent<RectTransform>();
            rimRt.anchorMin = new Vector2(0f, 0f);
            rimRt.anchorMax = new Vector2(1f, 0f);
            rimRt.offsetMin = new Vector2(0f, -1f);
            rimRt.offsetMax = new Vector2(0f, 0f);
            Image rimImg = rimObj.AddComponent<Image>();
            rimImg.color = new Color(0.58f, 0.48f, 0.30f, 0.55f);
            rimImg.raycastTarget = false;

            // Fill area
            GameObject fillArea = new GameObject("FillArea");
            fillArea.transform.SetParent(slObj.transform, false);
            RectTransform fart = fillArea.AddComponent<RectTransform>();
            fart.anchorMin = new Vector2(0f, 0.34f);
            fart.anchorMax = new Vector2(1f, 0.66f);
            fart.offsetMin = Vector2.zero;
            fart.offsetMax = Vector2.zero;

            GameObject fillObj = new GameObject("Fill");
            fillObj.transform.SetParent(fillArea.transform, false);
            RectTransform frt = fillObj.AddComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            Image fillImg = fillObj.AddComponent<Image>();
            fillImg.sprite = fillSprite;
            fillImg.color = fillTint;

            // Handle slide area (strict 12px height so rotated 12x12 handle is a crisp square bronze diamond!)
            GameObject handleArea = new GameObject("HandleSlideArea");
            handleArea.transform.SetParent(slObj.transform, false);
            RectTransform hart = handleArea.AddComponent<RectTransform>();
            hart.anchorMin = new Vector2(0f, 0.5f);
            hart.anchorMax = new Vector2(1f, 0.5f);
            hart.offsetMin = new Vector2(6f, -6f);
            hart.offsetMax = new Vector2(-6f, 6f);

            GameObject handleObj = new GameObject("Handle");
            handleObj.transform.SetParent(handleArea.transform, false);
            RectTransform hrt = handleObj.AddComponent<RectTransform>();
            hrt.anchorMin = new Vector2(0.5f, 0.5f);
            hrt.anchorMax = new Vector2(0.5f, 0.5f);
            hrt.pivot = new Vector2(0.5f, 0.5f);
            hrt.sizeDelta = new Vector2(12f, 0f);
            hrt.localRotation = Quaternion.Euler(0f, 0f, 45f); // crisp 12x12 forged antique-bronze diamond!
            Image hImg = handleObj.AddComponent<Image>();
            hImg.sprite = knobSprite;
            hImg.color = new Color(0.92f, 0.76f, 0.44f, 1f);

            slider = slObj.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.fillRect = frt;
            slider.handleRect = hrt;
            slider.targetGraphic = hImg;
            slider.direction = Slider.Direction.LeftToRight;
        }
    }
}
