#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using IssizOrman.Data;

namespace IssizOrman.Editor
{
    /// <summary>
    /// Builds Dynamic SDF TextMeshPro FontAssets for Noto Sans Old Turkic (U+10C00..U+10C48),
    /// Cinzel-Bold (TR+EN), and Alegreya-Regular (TR+EN) with Old Turkic registered in fallback tables,
    /// and syncs all 7 STORY_BIBLE.md narrative entries into Assets/_Project/Data/Story/.
    /// Non-destructive (no InitializeOnLoad).
    /// </summary>
    public static class StoryAndFontAssetBuilder
    {
        public const string ResourcesFontsDir = "Assets/_Project/Resources/Fonts";
        public const string StoryDataDir = "Assets/_Project/Data/Story";

        private const string OldTurkicTtfPath = "Assets/_Project/Art/UI/Fonts/NotoSansOldTurkic-Regular.ttf";
        private const string CinzelBoldTtfPath = "Assets/_Project/Art/UI/Fonts/Cinzel-Bold.ttf";
        private const string AlegreyaRegTtfPath = "Assets/_Project/Art/UI/Fonts/Alegreya-Regular.ttf";

        private const string OldTurkicSdfPath = ResourcesFontsDir + "/NotoSansOldTurkic_SDF.asset";
        private const string CinzelSdfPath = ResourcesFontsDir + "/Cinzel_Bold_SDF.asset";
        private const string AlegreyaSdfPath = ResourcesFontsDir + "/Alegreya_Regular_SDF.asset";

        [MenuItem("Issiz Orman/3. Build Old Turkic Fonts & Story Bible Assets")]
        public static void BuildFontsAndStoryAssets()
        {
            EnsureFolder(ResourcesFontsDir);
            EnsureFolder(StoryDataDir);

            // 1. Build Dynamic SDF Font Assets
            TMP_FontAsset oldTurkicSdf = BuildOrUpdateSdfFont(
                OldTurkicTtfPath,
                OldTurkicSdfPath,
                samplingSize: 64,
                atlasSize: 1024,
                prepopulateChars: BuildOldTurkicUnicodeRangeString());

            string latinAndTurkishChars =
                " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
                "ÇçĞğİıÖöŞşÜüÂâÎîÛû·—–…‘’“”";

            TMP_FontAsset cinzelSdf = BuildOrUpdateSdfFont(
                CinzelBoldTtfPath,
                CinzelSdfPath,
                samplingSize: 64,
                atlasSize: 1024,
                prepopulateChars: latinAndTurkishChars);

            TMP_FontAsset alegreyaSdf = BuildOrUpdateSdfFont(
                AlegreyaRegTtfPath,
                AlegreyaSdfPath,
                samplingSize: 64,
                atlasSize: 1024,
                prepopulateChars: latinAndTurkishChars);

            // Register NotoSansOldTurkic_SDF as fallback on Cinzel & Alegreya so mixed Göktürk + TR/EN renders cleanly!
            WireFallback(cinzelSdf, oldTurkicSdf);
            WireFallback(alegreyaSdf, oldTurkicSdf);

            // 2. Sync all 7 STORY_BIBLE.md Section 4 entries into Data/Story/
            UpsertStoryEntry("Story_MEM_SWORD_01.asset", "MEM_SWORD_01", LoreSignType.MemoryAwakening, true,
                "Kas Hafızası", "Muscle Memory",
                "Adımı bilmiyorum... ama soğuk demirin ağırlığını avucum tanıdı.",
                "I do not know my name... yet my palm remembers the weight of cold iron.",
                new Color(0.28f, 0.62f, 0.64f, 1f));

            UpsertStoryEntry("Story_YAZIT_01.asset", "YAZIT_01", LoreSignType.Runestone, false,
                "I. Uyanış Yazıtı", "I. Inscription of Awakening",
                "Burada rüzgâr bile esmez. Ormanın sesini mühre gömdük; sakın arkana bakma.",
                "Even the wind dares not breathe here. We buried the forest's voice beneath the seal; do not look back.",
                new Color(0.24f, 0.60f, 0.64f, 1f));

            UpsertStoryEntry("Story_YAZIT_02.asset", "YAZIT_02", LoreSignType.Runestone, false,
                "II. Sessiz Patika Yazıtı", "II. Inscription of the Silent Path",
                "Sürüler başsız gezmez. İndeki uluyuş susturulmadan yol açılmaz.",
                "The packs do not roam masterless. Until the howl in the den is silenced, the path yields to none.",
                new Color(0.62f, 0.46f, 0.22f, 1f));

            UpsertStoryEntry("Story_YAZIT_03.asset", "YAZIT_03", LoreSignType.RuinTablet, false,
                "III. Demir ve Sabır Yazıtı", "III. Tablet of Iron and Patience",
                "Kalkanını bırakanlar geçide varamadı. Demir darbe bekler, et ise sabır.",
                "Those who dropped their shields never reached the threshold. Iron demands deflection; flesh demands patience.",
                new Color(0.26f, 0.58f, 0.48f, 1f));

            UpsertStoryEntry("Story_MEM_SUBBOSS_01.asset", "MEM_SUBBOSS_01", LoreSignType.MemoryAwakening, true,
                "Sis Aralandı", "The Mist Parted",
                "Canavar devrildiğinde sis bir anlığına aralandı. Bu silahlar... yalnız benim için bırakılmamış.",
                "As the beast fell, the mist parted for a breath. These arms... were not left behind by chance.",
                new Color(0.62f, 0.48f, 0.24f, 1f));

            UpsertStoryEntry("Story_YAZIT_04.asset", "YAZIT_04", LoreSignType.AncientAltar, false,
                "IV. Geçiş Eşiği Yazıtı", "IV. Threshold of the Watcher",
                "Eşiği bekleyen ne ölüdür ne diri. Geçmek isteyen önce unuttuğu borcu öder.",
                "The watcher at the gate is neither dead nor living. Who seeks passage must first face the debt forgotten.",
                new Color(0.64f, 0.50f, 0.24f, 1f));

            UpsertStoryEntry("Story_MEM_GATE_FINAL.asset", "MEM_GATE_FINAL", LoreSignType.MemoryAwakening, true,
                "Kırılan Mühür", "The Shattered Seal",
                "Mühür kırıldı. Uzakta yanan bir ocağın kokusu ve bana seslenen bir ses zihnime hücum etti...",
                "The seal shattered. The scent of a distant hearth and a voice calling my name rushed back into my mind...",
                new Color(0.64f, 0.46f, 0.22f, 1f));

            // 3. Also enrich legacy Data/Lore/Lore_01..04 assets with EN translations without overwriting TR text
            EnrichLegacyLoreEnglish("Assets/_Project/Data/Lore/Lore_01_Uyanis.asset",
                "I. Inscription of Awakening",
                "You awaken in the Desolate Forest with no memory of who you are. Follow the pale trail, wield your blade, and listen to the stones.");
            EnrichLegacyLoreEnglish("Assets/_Project/Data/Lore/Lore_02_CakalIzi.asset",
                "II. Trail of the Pack",
                "The forest predators hunt in coordinated circles. Watch their eyes before they pounce, and dodge through the lunge.");
            EnrichLegacyLoreEnglish("Assets/_Project/Data/Lore/Lore_03_HarabeYaziti.asset",
                "III. Roadside Ruins",
                "Rotten barricades hide old supplies and rusting traps. Shatter the timbers and mind your footing.");
            EnrichLegacyLoreEnglish("Assets/_Project/Data/Lore/Lore_04_KadimSunak.asset",
                "IV. The Ancient Altar and Black Alpha",
                "Beyond the standing stones awaits the Alpha of the pack. Silence its command howl to awaken the altar.");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[StoryAndFontAssetBuilder] Built Old Turkic/Cinzel/Alegreya TMP SDF fonts and synced 7 STORY_BIBLE.md assets.");
        }

        private static string BuildOldTurkicUnicodeRangeString()
        {
            var sb = new System.Text.StringBuilder();
            for (int cp = 0x10C00; cp <= 0x10C48; cp++)
            {
                sb.Append(char.ConvertFromUtf32(cp));
            }
            sb.Append(" :.-");
            return sb.ToString();
        }

        private static TMP_FontAsset BuildOrUpdateSdfFont(
            string ttfAssetPath,
            string sdfAssetPath,
            int samplingSize,
            int atlasSize,
            string prepopulateChars)
        {
            Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(ttfAssetPath);
            if (sourceFont == null)
            {
                Debug.LogWarning($"[StoryAndFontAssetBuilder] Source TTF missing: {ttfAssetPath}");
                return null;
            }

            // Recreate cleanly so atlas & sub-assets stay valid and serialized cleanly inside the asset
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(sdfAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(sdfAssetPath);
            }

            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
                sourceFont,
                samplingSize,
                6,
                GlyphRenderMode.SDFAA,
                atlasSize,
                atlasSize,
                AtlasPopulationMode.Dynamic);

            if (fontAsset == null)
            {
                Debug.LogError($"[StoryAndFontAssetBuilder] Failed to create TMP_FontAsset from {ttfAssetPath}");
                return null;
            }

            fontAsset.name = Path.GetFileNameWithoutExtension(sdfAssetPath);
            fontAsset.isMultiAtlasTexturesEnabled = true;

            // Pre-populate glyph table via uint[] carrying UTF-16 code units:
            // In Unity 6.3 com.unity.ugui 2.0.0, TryAddCharacters(string) does NOT combine surrogates,
            // while TryAddCharacters(uint[]) calls TMP_FontAssetUtilities.GetCodePoint(uint[]) which
            // combines consecutive (highSurrogate, lowSurrogate) uint elements into UTF-32 U+10C00..U+10C48!
            if (!string.IsNullOrEmpty(prepopulateChars))
            {
                uint[] utf16Units = new uint[prepopulateChars.Length];
                for (int i = 0; i < prepopulateChars.Length; i++)
                {
                    utf16Units[i] = prepopulateChars[i];
                }

                fontAsset.TryAddCharacters(utf16Units, out uint[] missingCps);
                if (missingCps != null && missingCps.Length > 0)
                {
                    Debug.Log($"[StoryAndFontAssetBuilder] {fontAsset.name} missing optional codepoints={missingCps.Length}");
                }
            }

            AssetDatabase.CreateAsset(fontAsset, sdfAssetPath);

            if (fontAsset.material != null)
            {
                fontAsset.material.name = fontAsset.name + " Material";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }

            if (fontAsset.atlasTextures != null)
            {
                for (int i = 0; i < fontAsset.atlasTextures.Length; i++)
                {
                    Texture2D tex = fontAsset.atlasTextures[i];
                    if (tex != null)
                    {
                        tex.name = $"{fontAsset.name} Atlas {i}";
                        AssetDatabase.AddObjectToAsset(tex, fontAsset);
                    }
                }
            }

            EditorUtility.SetDirty(fontAsset);
            return fontAsset;
        }

        private static void WireFallback(TMP_FontAsset primary, TMP_FontAsset fallback)
        {
            if (primary == null || fallback == null)
                return;

            if (primary.fallbackFontAssetTable == null)
                primary.fallbackFontAssetTable = new List<TMP_FontAsset>();

            if (!primary.fallbackFontAssetTable.Contains(fallback))
                primary.fallbackFontAssetTable.Add(fallback);

            EditorUtility.SetDirty(primary);
        }

        private static void UpsertStoryEntry(
            string fileName,
            string id,
            LoreSignType type,
            bool isMemory,
            string titleTr,
            string titleEn,
            string bodyTr,
            string bodyEn,
            Color runeColor)
        {
            string path = $"{StoryDataDir}/{fileName}";
            LoreSignDataSO asset = AssetDatabase.LoadAssetAtPath<LoreSignDataSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<LoreSignDataSO>();
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.signId = id;
            asset.signType = type;
            asset.isMemoryAwakening = isMemory;
            asset.title = titleTr;
            asset.titleEn = titleEn;
            asset.bodyText = bodyTr;
            asset.bodyTextEn = bodyEn;
            asset.runeColor = new Color(
                Mathf.Clamp(runeColor.r, 0f, 0.65f),
                Mathf.Clamp(runeColor.g, 0f, 0.65f),
                Mathf.Clamp(runeColor.b, 0f, 0.65f),
                1f);
            EditorUtility.SetDirty(asset);
        }

        private static void EnrichLegacyLoreEnglish(string assetPath, string titleEn, string bodyEn)
        {
            LoreSignDataSO asset = AssetDatabase.LoadAssetAtPath<LoreSignDataSO>(assetPath);
            if (asset == null)
                return;

            if (string.IsNullOrWhiteSpace(asset.titleEn))
                asset.titleEn = titleEn;
            if (string.IsNullOrWhiteSpace(asset.bodyTextEn))
                asset.bodyTextEn = bodyEn;
            EditorUtility.SetDirty(asset);
        }

        private static void EnsureFolder(string unityFolderPath)
        {
            string normalized = unityFolderPath.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(normalized))
                return;

            string[] parts = normalized.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
#endif
