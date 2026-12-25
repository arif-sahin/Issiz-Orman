#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace IssizOrman.Editor
{
    /// <summary>
    /// Automatically configures textures imported into Assets/_Project/Art/Sprites/
    /// as crisp point-filtered BottomCenter sprites so dropped custom art is always visible.
    /// </summary>
    public class SpriteImportGuard : AssetPostprocessor
    {
        private const string SpritesFolderPrefix = "Assets/_Project/Art/Sprites/";

        private void OnPreprocessTexture()
        {
            string normalizedPath = assetPath.Replace('\\', '/');
            if (!normalizedPath.StartsWith(SpritesFolderPrefix))
            {
                return;
            }

            // Skip multi-frame animated sprite sheets managed by CharacterAnimationAssetBuilder.
            if (normalizedPath.IndexOf("SpriteSheet", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }

            var importer = assetImporter as TextureImporter;
            if (importer == null)
            {
                return;
            }

            importer.textureType = TextureImporterType.Sprite;

#pragma warning disable CS0618
            bool hasMultipleSlices = importer.spriteImportMode == SpriteImportMode.Multiple
                && importer.spritesheet != null
                && importer.spritesheet.Length > 0;
#pragma warning restore CS0618

            if (!hasMultipleSlices)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
            }

            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
            settings.spritePivot = new Vector2(0.5f, 0f);
            importer.SetTextureSettings(settings);
        }
    }
}
#endif
