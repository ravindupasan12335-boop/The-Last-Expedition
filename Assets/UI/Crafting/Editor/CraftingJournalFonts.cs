using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace LastExpedition.UI.Crafting.EditorTools
{
    /// <summary>
    /// Builds TextMeshPro font assets from the bundled OFL antique fonts.
    /// </summary>
    internal static class CraftingJournalFonts
    {
        internal const string FontFolder = "Assets/UI/Crafting/Fonts";
        internal const string AssetFolder = "Assets/UI/Crafting/Fonts/Generated";

        internal static TMP_FontAsset Display { get; private set; }
        internal static TMP_FontAsset Body { get; private set; }
        internal static TMP_FontAsset BodyItalic { get; private set; }

        internal static void EnsureFonts()
        {
            EnsureFolder(AssetFolder);
            Display = EnsureFont("IMFellEnglishSC-Regular.ttf", "IMFellEnglishSC SDF", "IM Fell English SC");
            Body = EnsureFont("IMFellEnglish-Regular.ttf", "IMFellEnglish SDF", "IM Fell English");
            BodyItalic = EnsureFont("IMFellEnglish-Italic.ttf", "IMFellEnglish Italic SDF", "IM Fell English Italic");

            if (Display == null) Display = Body;
            if (BodyItalic == null) BodyItalic = Body;
        }

        private static TMP_FontAsset EnsureFont(string fileName, string assetName, string displayName)
        {
            string ttfPath = $"{FontFolder}/{fileName}";
            string assetPath = $"{AssetFolder}/{assetName}.asset";

            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null) return existing;

            var sourceFont = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            if (sourceFont == null)
            {
                Debug.LogWarning($"[CraftingJournal] Missing font file at {ttfPath}. Falling back to TMP default.");
                return TMP_Settings.defaultFontAsset;
            }

            var fontAsset = TMP_FontAsset.CreateFontAsset(
                sourceFont,
                90,
                9,
                GlyphRenderMode.SDFAA,
                1024,
                1024,
                AtlasPopulationMode.Dynamic,
                true);

            if (fontAsset == null)
            {
                Debug.LogWarning($"[CraftingJournal] Could not create TMP font asset for {displayName}. Using default.");
                return TMP_Settings.defaultFontAsset;
            }

            fontAsset.name = assetName;
            fontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;

            AssetDatabase.CreateAsset(fontAsset, assetPath);

            if (fontAsset.atlasTextures != null)
            {
                for (int i = 0; i < fontAsset.atlasTextures.Length; i++)
                {
                    var atlas = fontAsset.atlasTextures[i];
                    if (atlas == null) continue;
                    atlas.name = $"{assetName} Atlas {i}";
                    AssetDatabase.AddObjectToAsset(atlas, fontAsset);
                }
            }

            if (fontAsset.material != null)
            {
                fontAsset.material.name = $"{assetName} Material";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }

            fontAsset.TryAddCharacters(
                "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,:;!?'\"()-/&+<>[]",
                out string _);

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(assetPath);
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            var leaf = Path.GetFileName(folder);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
