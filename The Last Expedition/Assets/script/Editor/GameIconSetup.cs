using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// The game's icon (the .exe, the window and the taskbar): Assets/UI/GameIcon/GameIcon.png, a round gold emblem with
/// the game's name. Set as Player Settings > Default Icon by itself when the project opens (unless someone has picked
/// another icon there), so whoever exports the game gets it. Tools > The Last Expedition > Build > Set Game Icon
/// puts it back.
/// </summary>
[InitializeOnLoad]
static class GameIconSetup
{
    const string IconPath = "Assets/UI/GameIcon/GameIcon.png";

    static GameIconSetup() => EditorApplication.delayCall += () => Apply(false);

    [MenuItem("Tools/The Last Expedition/Build/Set Game Icon")]
    static void Menu()
    {
        Apply(true);
        Debug.Log("Game icon set: " + IconPath);
    }

    static void Apply(bool force)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var importer = AssetImporter.GetAtPath(IconPath) as TextureImporter;
        if (importer == null) return;
        if (importer.textureCompression != TextureImporterCompression.Uncompressed || importer.mipmapEnabled || !importer.alphaIsTransparency)
        {
            importer.textureType = TextureImporterType.Default;
            importer.textureCompression = TextureImporterCompression.Uncompressed;   // sharp at every icon size
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 1024;
            importer.SaveAndReimport();
        }

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
        if (tex == null) return;
        Texture2D[] icons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
        bool hasOther = icons != null && icons.Length > 0 && icons[0] != null && icons[0] != tex;
        bool hasOurs = icons != null && icons.Length > 0 && icons[0] == tex;
        if (hasOurs || (hasOther && !force)) return;
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { tex }, IconKind.Any);
        AssetDatabase.SaveAssets();
    }
}
