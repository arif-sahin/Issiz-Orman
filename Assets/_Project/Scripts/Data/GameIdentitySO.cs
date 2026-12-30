using UnityEngine;

namespace IssizOrman.Data
{
    /// <summary>
    /// Data-driven title, subtitle, version stamp, and crest emblem configuration.
    /// Keeps all UI screens biome-agnostic and title-agnostic so renaming the game
    /// or expanding to new biomes requires only updating this asset (D20).
    /// </summary>
    [CreateAssetMenu(fileName = "GameIdentity", menuName = "Issiz Orman/UI/Game Identity")]
    public class GameIdentitySO : ScriptableObject
    {
        [Header("Localized Title & Subtitle")]
        public string titleTr = "ISSIZ ORMAN";
        public string titleEn = "ISSIZ ORMAN";
        public string subtitleTr = "GÖKTÜRK ANILARI";
        public string subtitleEn = "OLD TURKIC MEMORIES";
        public string oldTurkicSealText = "BÖRÜ";

        [Header("Studio & Version Stamp")]
        public string versionStampTr = "BÖRÜ STÜDYO  ·  DEMO";
        public string versionStampEn = "BÖRÜ STUDIO  ·  DEMO";

        [Header("Crest Emblem")]
        public Sprite medallionSprite;

        public string GetTitle() => LocalizationService.Pick(titleTr, titleEn);
        public string GetSubtitle() => LocalizationService.Pick(subtitleTr, subtitleEn);
        public string GetVersionStamp() => LocalizationService.Pick(versionStampTr, versionStampEn);
    }
}
