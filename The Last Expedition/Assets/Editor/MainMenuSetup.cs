using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Makes the MainMenu scene, the menu theme and the menu background picture.</summary>
public static class MainMenuSetup
{
    const string ScenePath = "Assets/Scenes/MainMenu.unity";
    const string ThemePath = "Assets/Resources/MenuTheme.asset";
    const string BackgroundPath = "Assets/UI/MainMenu/MenuBackground.png";
    const string GameScenePath = "Assets/Scenes/MAP_Udula.unity";

    [MenuItem("Tools/The Last Expedition/Menus/Create Main Menu Scene", priority = 0)]
    public static void CreateScene()
    {
        var theme = EnsureTheme();
        if (File.Exists(ScenePath) &&
            !EditorUtility.DisplayDialog("Main Menu", "Assets/Scenes/MainMenu.unity already exists. Make it again?\n(Only the menu scene is replaced; the theme is kept.)", "Remake", "Keep it"))
        {
            UpdateBuildList();
            return;
        }

        Scene active = SceneManager.GetActiveScene();
        Scene sc = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);

        var camGo = new GameObject("Menu Camera");
        SceneManager.MoveGameObjectToScene(camGo, sc);
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        camGo.AddComponent<AudioListener>();
        camGo.AddComponent<UniversalAdditionalCameraData>();

        var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        SceneManager.MoveGameObjectToScene(es, sc);

        var menu = new GameObject("Main Menu");
        SceneManager.MoveGameObjectToScene(menu, sc);
        var mm = menu.AddComponent<MainMenu>();
        mm.gameScene = Path.GetFileNameWithoutExtension(GameScenePath);

        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        EditorSceneManager.SaveScene(sc, ScenePath);
        EditorSceneManager.CloseScene(sc, true);
        if (active.IsValid()) SceneManager.SetActiveScene(active);

        UpdateBuildList();
        Selection.activeObject = theme;
        Debug.Log("Main Menu: made " + ScenePath + " (first in the build list, then " + GameScenePath + "). " +
                  "Change its look in " + ThemePath + ". Open the MainMenu scene and press Play to try it.");
    }

    [MenuItem("Tools/The Last Expedition/Menus/Edit Menu Theme", priority = 1)]
    static void EditTheme() { Selection.activeObject = EnsureTheme(); EditorGUIUtility.PingObject(Selection.activeObject); }

    [MenuItem("Tools/The Last Expedition/Menus/Capture Menu Background From Scene View", priority = 2)]
    static void CaptureFromSceneView()
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) { EditorUtility.DisplayDialog("Menu Background", "Open a Scene view and frame the view you want first.", "OK"); return; }
        Capture(sv.camera.transform.position, sv.camera.transform.rotation, 55f);
        Debug.Log("Main Menu: background saved to " + BackgroundPath);
    }

    /// <summary>Renders the open scene from that point (with post effects) into the menu background picture.</summary>
    public static Texture2D Capture(Vector3 pos, Quaternion rot, float fov)
    {
        var go = new GameObject("Menu Background Camera") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        go.transform.SetPositionAndRotation(pos, rot);
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 2000f;
        var data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

        const int w = 1920, h = 1080;
        var rt = new RenderTexture(w, h, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(go);

        Directory.CreateDirectory(Path.GetDirectoryName(BackgroundPath));
        File.WriteAllBytes(BackgroundPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(BackgroundPath);
        var imp = (TextureImporter)AssetImporter.GetAtPath(BackgroundPath);
        imp.mipmapEnabled = false;
        imp.npotScale = TextureImporterNPOTScale.None;
        imp.textureCompression = TextureImporterCompression.CompressedHQ;
        imp.maxTextureSize = 2048;
        imp.SaveAndReimport();

        var bg = AssetDatabase.LoadAssetAtPath<Texture2D>(BackgroundPath);
        var theme = EnsureTheme();
        theme.background = bg;
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        return bg;
    }

    public static MenuTheme EnsureTheme()
    {
        var theme = AssetDatabase.LoadAssetAtPath<MenuTheme>(ThemePath);
        if (theme != null) return theme;
        Directory.CreateDirectory(Path.GetDirectoryName(ThemePath));
        theme = ScriptableObject.CreateInstance<MenuTheme>();
        theme.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Graphics/BAHNSCHRIFT 1 SDF.asset");
        theme.titleFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Crafting/Fonts/Generated/IMFellEnglishSC SDF.asset");
        theme.background = AssetDatabase.LoadAssetAtPath<Texture2D>(BackgroundPath);
        AssetDatabase.CreateAsset(theme, ThemePath);
        AssetDatabase.SaveAssets();
        return theme;
    }

    /// <summary>MainMenu first, then the game map; the other scenes stay as they were.</summary>
    static void UpdateBuildList()
    {
        var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        list.RemoveAll(s => s.path == ScenePath || s.path == GameScenePath);
        list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        list.Insert(1, new EditorBuildSettingsScene(GameScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
    }
}
