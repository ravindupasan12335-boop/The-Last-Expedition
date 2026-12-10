using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Tools > The Last Expedition > Performance > Fix Build Fog + Pop-In.
/// - Fog: every scene is saved with Lighting fog OFF (the weather turns it on in Play), so the default "Automatic"
///   fog stripping removed every fog shader variant from builds: fog showed in the editor but never in the game.
///   This sets Graphics > Fog Modes to Custom and keeps Linear, Exponential and Exponential Squared.
/// - Pop-in: GPU occlusion culling (GPU Resident Drawer) hides objects using last frame's depth, so trees and rocks
///   appeared suddenly when walking / turning. Turned off on every URP asset (the GPU has room to spare: CPU-bound).
/// - Graphics Jobs on (render work spread over more CPU cores).
/// Safe to rerun.
/// </summary>
static class TLEBuildGraphicsFix
{
    [MenuItem("Tools/The Last Expedition/Performance/Fix Build Fog + Pop-In")]
    static void Run()
    {
        var sb = new StringBuilder();

        // Fog stripping (GraphicsSettings asset)
        var gs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
        if (gs.Length > 0)
        {
            var so = new SerializedObject(gs[0]);
            Set(so, "m_FogStripping", 1, sb);      // 0 Automatic, 1 Custom
            Set(so, "m_FogKeepLinear", 1, sb);
            Set(so, "m_FogKeepExp", 1, sb);
            Set(so, "m_FogKeepExp2", 1, sb);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // GPU occlusion culling off on every URP asset used by a quality level (and the default one)
        foreach (string guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
        {
            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (rp == null) continue;
            var so = new SerializedObject(rp);
            var p = so.FindProperty("m_GPUResidentDrawerEnableOcclusionCullingInCameras");
            if (p != null && p.boolValue)
            {
                p.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rp);
                sb.AppendLine("GPU occlusion culling off: " + rp.name);
            }
        }

        if (!PlayerSettings.graphicsJobs) { PlayerSettings.graphicsJobs = true; sb.AppendLine("Graphics Jobs on"); }
        else sb.AppendLine("Graphics Jobs already on");

        AssetDatabase.SaveAssets();
        string msg = "Fix Build Fog + Pop-In:\n" + sb;
        Debug.Log(msg);
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/build-fix.txt", msg);
    }

    /// <summary>
    /// Tools > The Last Expedition > Sky > Soften Contrast: the map's post-processing used ACES tonemapping (a strong,
    /// filmic contrast curve) plus Color Adjustments contrast +15, which crushed shadows and blew out highlights.
    /// Neutral tonemapping and contrast 0 instead; exposure and saturation unchanged. Safe to rerun.
    /// </summary>
    [MenuItem("Tools/The Last Expedition/Sky/Soften Contrast")]
    static void SoftenContrast()
    {
        const string path = "Assets/Settings/MAP_VolumeProfile.asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        var sb = new StringBuilder("Soften Contrast (" + path + "):");
        sb.AppendLine();
        if (profile == null) { sb.AppendLine("profile not found"); }
        else
        {
            if (profile.TryGet(out Tonemapping tm))
            {
                sb.AppendLine("tonemapping " + tm.mode.value + " -> Neutral");
                tm.mode.overrideState = true;
                tm.mode.value = TonemappingMode.Neutral;
            }
            if (profile.TryGet(out ColorAdjustments ca))
            {
                sb.AppendLine("contrast " + ca.contrast.value + " -> 0");
                ca.contrast.overrideState = true;
                ca.contrast.value = 0f;
            }
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }
        Debug.Log(sb.ToString());
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/contrast.txt", sb.ToString());
    }

    /// <summary>
    /// Tools > The Last Expedition > Sky > Balance Fog + Colour (MAP_Udula):
    /// - the weather's Fog Density Multiplier was 5 (the maximum; it had been turned up while build fog was stripped
    ///   and never showed): now 2.5 - clear days see ~100 m sharp and fade further out, rain / storms stay misty.
    /// - a little colour back after Soften Contrast: contrast +6, saturation 15.
    /// Safe to rerun. Save the scene to keep the fog change.
    /// </summary>
    [MenuItem("Tools/The Last Expedition/Sky/Balance Fog + Colour")]
    static void BalanceFogAndColour()
    {
        var sb = new StringBuilder("Balance Fog + Colour:");
        sb.AppendLine();
        foreach (var w in Object.FindObjectsByType<WeatherController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(w, "Balance fog");
            sb.AppendLine($"{w.name}: fog multiplier {w.fogDensityMultiplier} -> 2.5");
            w.fogDensityMultiplier = 2.5f;
            EditorUtility.SetDirty(w);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(w.gameObject.scene);
        }
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/MAP_VolumeProfile.asset");
        if (profile != null && profile.TryGet(out ColorAdjustments ca))
        {
            sb.AppendLine($"contrast {ca.contrast.value} -> 6, saturation {ca.saturation.value} -> 15");
            ca.contrast.overrideState = true; ca.contrast.value = 6f;
            ca.saturation.overrideState = true; ca.saturation.value = 15f;
            EditorUtility.SetDirty(profile);
        }
        // Full-resolution SSAO (it is only on for High / Ultra; the GPU has room)
        foreach (string guid in AssetDatabase.FindAssets("t:UniversalRendererData"))
        {
            var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
            if (rd == null) continue;
            foreach (var f in rd.rendererFeatures)
            {
                if (f == null || !f.GetType().Name.Contains("AmbientOcclusion")) continue;
                var so = new SerializedObject(f);
                var ds = so.FindProperty("m_Settings.Downsample");
                if (ds != null && ds.boolValue) { ds.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(f); sb.AppendLine("SSAO full resolution: " + rd.name); }
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log(sb.ToString());
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/balance.txt", sb.ToString());
    }

    static void Set(SerializedObject so, string name, int value, StringBuilder sb)
    {
        var p = so.FindProperty(name);
        if (p == null) { sb.AppendLine("missing " + name); return; }
        if (p.intValue == value) return;
        p.intValue = value;
        sb.AppendLine(name + " = " + value);
    }

    /// <summary>Sky > Warmer Dusk Shade: at dawn/dusk (the first and last ~22% of each day) shaded ground used a dim purple
    /// flat ambient (0.24, 0.22, 0.34), so beach sand in the hills' shadow turned maroon. Sets a brighter warm-neutral
    /// dusk ambient on the open scene's DayNightCycle and saves the scene. Safe to rerun.</summary>
    [MenuItem("Tools/The Last Expedition/Sky/Warmer Dusk Shade")]
    static void WarmerDuskShade()
    {
        var sb = new StringBuilder();
        foreach (var c in Object.FindObjectsByType<DayNightCycle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var so = new SerializedObject(c);
            var p = so.FindProperty("duskAmbientColor");
            if (p == null) continue;
            sb.AppendLine($"{c.name}: dusk ambient {p.colorValue} -> (0.46, 0.41, 0.42)");
            p.colorValue = new Color(0.46f, 0.41f, 0.42f, 1f);
            so.ApplyModifiedProperties();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
        }
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/dusk.txt", sb.Length > 0 ? sb.ToString() : "no DayNightCycle in the open scene");
    }

    /// <summary>Sky > Realistic Post-Processing: a filmic grade for MAP_VolumeProfile instead of the flat, over-exposed,
    /// over-saturated look (Neutral tonemapping + exposure +0.74 + saturation 15):
    ///   Neutral tonemapping, exposure 0.65, contrast 8, saturation 6 (was 15: orange cast),
    ///   slightly warm white balance, cooler shadows / warmer highlights, softer HQ bloom, light film grain, gentle vignette.
    /// All of it is full-screen colour maths (well under 0.5 ms on the GPU). Safe to rerun.</summary>
    [MenuItem("Tools/The Last Expedition/Sky/Realistic Post-Processing")]
    static void RealisticPost()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/MAP_VolumeProfile.asset");
        var sb = new StringBuilder();
        if (profile == null) { System.IO.File.WriteAllText("Temp/Perf/realistic.txt", "MAP_VolumeProfile not found"); return; }
        T Get<T>() where T : VolumeComponent
        {
            if (!profile.TryGet(out T c)) { c = profile.Add<T>(true); AssetDatabase.AddObjectToAsset(c, profile); }
            c.active = true;
            return c;
        }
        var tm = Get<Tonemapping>(); tm.mode.Override(TonemappingMode.Neutral);   // ACES needed +0.6 EV more and brought back the heavy contrast
        var ca = Get<ColorAdjustments>();
        sb.AppendLine($"was: exposure {ca.postExposure.value} contrast {ca.contrast.value} saturation {ca.saturation.value}");
        ca.postExposure.Override(0.65f); ca.contrast.Override(8f); ca.saturation.Override(6f);
        var wb = Get<WhiteBalance>(); wb.temperature.Override(5f); wb.tint.Override(0f);
        var smh = Get<ShadowsMidtonesHighlights>();
        smh.shadows.Override(new Vector4(0.96f, 0.99f, 1.05f, 0f));
        smh.midtones.Override(new Vector4(1f, 1f, 1f, 0f));
        smh.highlights.Override(new Vector4(1.04f, 1.0f, 0.96f, 0f));
        var bloom = Get<Bloom>(); bloom.threshold.Override(0.95f); bloom.intensity.Override(0.45f); bloom.scatter.Override(0.72f); bloom.highQualityFiltering.Override(true);
        var grain = Get<FilmGrain>(); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.12f); grain.response.Override(0.85f);
        var vig = Get<Vignette>(); vig.intensity.Override(0.25f); vig.smoothness.Override(0.45f);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        sb.AppendLine("now: Neutral, exposure 0.65, contrast 8, saturation 6, white balance +5, split-tone, HQ bloom 0.45, film grain 0.12, vignette 0.25");
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/realistic.txt", sb.ToString());
    }
}
