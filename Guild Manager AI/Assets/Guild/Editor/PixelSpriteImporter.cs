using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GuildManager.Editor
{
    // Project rule for both new sprites and reimports of existing sprites.
    sealed class PixelSpriteImporter : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/") || assetImporter is not TextureImporter importer ||
                importer.textureType != TextureImporterType.Sprite) return;

            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.crunchedCompression = false;

            var defaults = importer.GetDefaultPlatformTextureSettings();
            SetUncompressed(importer, defaults);
            // Read the existing overrides so new build targets follow the same rule.
            var targets = new List<string>();
            using (var serialized = new SerializedObject(importer))
            {
                var platforms = serialized.FindProperty("m_PlatformSettings");
                if (platforms != null)
                    for (int i = 0; i < platforms.arraySize; i++)
                    {
                        var entry = platforms.GetArrayElementAtIndex(i);
                        var target = entry.FindPropertyRelative("buildTarget") ?? entry.FindPropertyRelative("m_BuildTarget");
                        if (target != null && target.stringValue != defaults.name) targets.Add(target.stringValue);
                    }
            }
            foreach (string target in targets)
            {
                var settings = importer.GetPlatformTextureSettings(target);
                if (settings.overridden) SetUncompressed(importer, settings);
            }
        }

        static void SetUncompressed(TextureImporter importer, TextureImporterPlatformSettings settings)
        {
            settings.format = TextureImporterFormat.Automatic;
            settings.textureCompression = TextureImporterCompression.Uncompressed;
            settings.crunchedCompression = false;
            importer.SetPlatformTextureSettings(settings);
        }
    }
}
