using UnityEngine;

namespace IssizOrman.Data
{
    public enum LoreSignType
    {
        Runestone,
        WoodenSign,
        RuinTablet,
        AncientAltar,
        MemoryAwakening
    }

    /// <summary>
    /// Data-driven inscription & memory awakening entry synced with docs/STORY_BIBLE.md (v2.0 D08 & D13).
    /// Supports automatic Old Turkic (Orhun) transliteration with optional author override and TR/EN bilingual text.
    /// </summary>
    [CreateAssetMenu(fileName = "LoreSignData", menuName = "Issiz Orman/Lore Sign Data")]
    public class LoreSignDataSO : ScriptableObject
    {
        [Header("Identity")]
        public string signId = "YAZIT_01";
        public LoreSignType signType = LoreSignType.Runestone;
        public bool isMemoryAwakening;

        [Header("Turkish Text (TR — Primary Author Fields)")]
        public string title = "Yazıt Kalıntısı";
        [TextArea(3, 10)]
        public string bodyText = "";

        [Header("English Text (EN — Bilingual Localization)")]
        public string titleEn = "Ancient Inscription";
        [TextArea(3, 10)]
        public string bodyTextEn = "";

        [Header("Göktürk / Orhun Script (Leave Empty For Auto-Transliteration)")]
        [TextArea(2, 5)]
        public string gokturkOverride = "";

        [Header("Visual Accent (Bloom-Safe RGB <= 0.65 Recommended)")]
        public Color runeColor = new Color(0.24f, 0.60f, 0.64f, 1f);

        public string GetLocalizedTitle()
        {
            return LocalizationService.Pick(title, titleEn);
        }

        public string GetLocalizedBody()
        {
            return LocalizationService.Pick(bodyText, bodyTextEn);
        }

        public string GetGokturkTitle()
        {
            return OldTurkicTransliterator.ToOldTurkicLogical(!string.IsNullOrWhiteSpace(title) ? title : titleEn);
        }

        public string GetGokturkBody()
        {
            if (!string.IsNullOrWhiteSpace(gokturkOverride))
                return gokturkOverride;
            string source = !string.IsNullOrWhiteSpace(bodyText) ? bodyText : bodyTextEn;
            return OldTurkicTransliterator.ToOldTurkicLogical(source);
        }

        public string GetGokturkTitleVisualRtl(int maxGlyphsPerLine = 0)
        {
            return OldTurkicTransliterator.FormatLogicalToVisualRtl(GetGokturkTitle(), maxGlyphsPerLine);
        }

        public string GetGokturkBodyVisualRtl(int maxGlyphsPerLine = 0)
        {
            return OldTurkicTransliterator.FormatLogicalToVisualRtl(GetGokturkBody(), maxGlyphsPerLine);
        }
    }
}
