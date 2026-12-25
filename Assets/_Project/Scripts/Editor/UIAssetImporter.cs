using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace IssizOrman.Editor
{
    /// <summary>
    /// Configures handcrafted Orhun / Yenisey UI sprites (9-slice borders, uncompressed crisp RGBA)
    /// and SIL OFL Turkish-glyph TrueType fonts (Dynamic rasterization) for Unity 6 uGUI.
    /// Manual / explicit builder entry point only (NO InitializeOnLoad).
    /// </summary>
    public static class UIAssetImporter
    {
        public const string SpritesFolder = "Assets/_Project/Art/UI/Sprites";
        public const string FontsFolder = "Assets/_Project/Art/UI/Fonts";

        // Exact Unity 9-slice borders: Vector4(left, bottom, right, top)
        private static readonly Dictionary<string, Vector4> SpriteBorders =
            new Dictionary<string, Vector4>(StringComparer.OrdinalIgnoreCase)
            {
                { "ui_frame_stone_panel", new Vector4(44f, 44f, 44f, 44f) },
                { "ui_frame_lore_tablet", new Vector4(48f, 48f, 48f, 48f) },
                { "ui_frame_hud_bar",     new Vector4(20f, 12f, 20f, 12f) },
                { "ui_bar_fill_hp",       new Vector4(8f, 6f, 8f, 6f) },
                { "ui_bar_fill_dash",     new Vector4(6f, 4f, 6f, 4f) },
                { "ui_btn_iron",          new Vector4(28f, 16f, 28f, 16f) },
                { "ui_btn_primary",       new Vector4(28f, 16f, 28f, 16f) },
                { "ui_slot_frame",        new Vector4(20f, 20f, 20f, 20f) },
                { "ui_keycap",            new Vector4(10f, 10f, 10f, 10f) },
                { "ui_prompt_pill",       new Vector4(28f, 16f, 28f, 16f) },
            };

        [MenuItem("Issiz Orman/Tools/Configure UI Assets")]
        public static void ConfigureAllUIAssets()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            int spritesConfigured = ConfigureSprites();
            int fontsConfigured = ConfigureFonts();

            if (spritesConfigured > 0 || fontsConfigured > 0)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            Debug.Log(
                $"[UIAssetImporter] UI assets verified (reimported {spritesConfigured} sprite(s), {fontsConfigured} font(s)).");
        }

        private static int ConfigureSprites()
        {
            string fullDir = ToFullPath(SpritesFolder);
            if (!Directory.Exists(fullDir))
            {
                Debug.LogWarning($"[UIAssetImporter] Sprites folder not found: {SpritesFolder}");
                return 0;
            }

            string[] files = Directory.GetFiles(fullDir, "*.png", SearchOption.TopDirectoryOnly);
            int changedCount = 0;

            for (int i = 0; i < files.Length; i++)
            {
                string fileName = Path.GetFileName(files[i]);
                string baseName = Path.GetFileNameWithoutExtension(files[i]);
                string assetPath = $"{SpritesFolder}/{fileName}";

                TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                {
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                    importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (importer == null)
                    {
                        Debug.LogWarning($"[UIAssetImporter] Could not get TextureImporter for {assetPath}");
                        continue;
                    }
                }

                Vector4 targetBorder = SpriteBorders.TryGetValue(baseName, out Vector4 border)
                    ? border
                    : Vector4.zero;

                bool dirty = false;

                if (importer.textureType != TextureImporterType.Sprite)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    dirty = true;
                }

                if (importer.spriteImportMode != SpriteImportMode.Single)
                {
                    importer.spriteImportMode = SpriteImportMode.Single;
                    dirty = true;
                }

                if (!Mathf.Approximately(importer.spritePixelsPerUnit, 100f))
                {
                    importer.spritePixelsPerUnit = 100f;
                    dirty = true;
                }

                if (importer.mipmapEnabled)
                {
                    importer.mipmapEnabled = false;
                    dirty = true;
                }

                if (importer.filterMode != FilterMode.Bilinear)
                {
                    importer.filterMode = FilterMode.Bilinear;
                    dirty = true;
                }

                if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                {
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    dirty = true;
                }

                if (!importer.alphaIsTransparency)
                {
                    importer.alphaIsTransparency = true;
                    dirty = true;
                }

                if (importer.wrapMode != TextureWrapMode.Clamp)
                {
                    importer.wrapMode = TextureWrapMode.Clamp;
                    dirty = true;
                }

                if (importer.npotScale != TextureImporterNPOTScale.None)
                {
                    importer.npotScale = TextureImporterNPOTScale.None;
                    dirty = true;
                }

                if (!importer.sRGBTexture)
                {
                    importer.sRGBTexture = true;
                    dirty = true;
                }

                if (importer.spriteBorder != targetBorder)
                {
                    importer.spriteBorder = targetBorder;
                    dirty = true;
                }

                // Read TextureImporterSettings AFTER mutating importer properties so SetTextureSettings
                // preserves TextureImporterType.Sprite, spriteBorder, mipmapEnabled, alphaIsTransparency, etc.
                TextureImporterSettings settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                if (settings.spriteMeshType != SpriteMeshType.FullRect)
                {
                    settings.spriteMeshType = SpriteMeshType.FullRect;
                    importer.SetTextureSettings(settings);
                    dirty = true;
                }

                if (dirty)
                {
                    importer.SaveAndReimport();
                    changedCount++;
                }
            }

            return changedCount;
        }

        private static int ConfigureFonts()
        {
            string fullDir = ToFullPath(FontsFolder);
            if (!Directory.Exists(fullDir))
            {
                Debug.LogWarning($"[UIAssetImporter] Fonts folder not found: {FontsFolder}");
                return 0;
            }

            string[] files = Directory.GetFiles(fullDir, "*.ttf", SearchOption.TopDirectoryOnly);
            int changedCount = 0;

            for (int i = 0; i < files.Length; i++)
            {
                string fileName = Path.GetFileName(files[i]);
                string assetPath = $"{FontsFolder}/{fileName}";

                TrueTypeFontImporter importer = AssetImporter.GetAtPath(assetPath) as TrueTypeFontImporter;
                if (importer == null)
                {
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                    importer = AssetImporter.GetAtPath(assetPath) as TrueTypeFontImporter;
                    if (importer == null)
                    {
                        Debug.LogWarning($"[UIAssetImporter] Could not get TrueTypeFontImporter for {assetPath}");
                        continue;
                    }
                }

                bool dirty = false;

                if (importer.fontTextureCase != FontTextureCase.Dynamic)
                {
                    importer.fontTextureCase = FontTextureCase.Dynamic;
                    dirty = true;
                }

                if (!importer.includeFontData)
                {
                    importer.includeFontData = true;
                    dirty = true;
                }

                if (dirty)
                {
                    importer.SaveAndReimport();
                    changedCount++;
                }
            }

            return changedCount;
        }

        /// <summary>
        /// Loads a UI sprite by name (with or without ".png") from Assets/_Project/Art/UI/Sprites/.
        /// </summary>
        public static Sprite LoadSprite(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string assetPath = name.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                ? name
                : $"{SpritesFolder}/{(name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? name : name + ".png")}";

            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (sprite == null)
            {
                Debug.LogWarning($"[UIAssetImporter] Sprite not found at '{assetPath}'. Did you run ConfigureAllUIAssets()?");
            }

            return sprite;
        }

        /// <summary>
        /// Loads a Turkish-glyph UI font by name (with or without ".ttf") from Assets/_Project/Art/UI/Fonts/.
        /// Falls back cleanly to LegacyRuntime.ttf if unavailable.
        /// </summary>
        public static Font LoadFont(string name)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                string assetPath = name.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                    ? name
                    : $"{FontsFolder}/{(name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) ? name : name + ".ttf")}";

                Font font = AssetDatabase.LoadAssetAtPath<Font>(assetPath);
                if (font != null)
                {
                    return font;
                }

                Debug.LogWarning($"[UIAssetImporter] Font not found at '{assetPath}', falling back to LegacyRuntime.ttf.");
            }

            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        /// <summary>
        /// Returns true if the given UI sprite is configured with a 9-slice border.
        /// </summary>
        public static bool HasSliceBorder(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            string baseName = Path.GetFileNameWithoutExtension(name);
            return SpriteBorders.TryGetValue(baseName, out Vector4 border) && border != Vector4.zero;
        }

        private static string ToFullPath(string assetsRelativePath)
        {
            string projectDir = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
            return Path.Combine(projectDir, assetsRelativePath.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
