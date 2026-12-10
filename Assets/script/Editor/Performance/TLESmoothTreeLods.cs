using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Performance > Smooth Tree Fade + Longer View.
/// Trees and bushes snapped out of view: 782 of the map's LODGroups had Fade Mode "None" (hard pop), and many
/// bushes / small trees stopped drawing 50-90 m away on Low/Medium (lodBias 1).
/// For every LODGroup in the open scene and in the NatureScans prefabs this:
///   1. sets Fade Mode = Cross Fade with "Animate Cross-fading" (URP dithers between levels over ~0.5 s; the
///      pipeline asset already has LOD cross-fade on), and
///   2. for groups taller than 1.2 m (trees, palms, bushes, big rocks) moves only the LAST transition so the object
///      is drawn to at least 120 m at lodBias 1 (High uses 1.5 = 180 m). Earlier LOD levels are untouched, so
///      close-up cost is the same; far copies are the low LOD meshes and draw through the GPU Resident Drawer.
/// Small pickups (stones, sticks) keep their short distance. Safe to rerun. Revert = git checkout scene + prefabs.
/// </summary>
static class TLESmoothTreeLods
{
    const float MinSize = 1.2f, MinDrawDistance = 120f, Fov = 60f;

    [MenuItem("Tools/The Last Expedition/Performance/Smooth Tree Fade + Longer View")]
    static void Run()
    {
        var sb = new StringBuilder();
        int scene = 0, sceneFar = 0, prefabs = 0, prefabFar = 0;
        foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (g.GetComponentInParent<Camera>() != null) continue;   // the held axe etc.
            bool far;
            if (Fix(g, out far)) { scene++; if (far) sceneFar++; PrefabUtility.RecordPrefabInstancePropertyModifications(g); EditorUtility.SetDirty(g); }
        }
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Environment/NatureScans/Prefabs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = PrefabUtility.LoadPrefabContents(path);
            bool changed = false;
            foreach (var g in root.GetComponentsInChildren<LODGroup>(true))
            {
                bool far;
                if (Fix(g, out far)) { changed = true; if (far) prefabFar++; }
            }
            if (changed) { PrefabUtility.SaveAsPrefabAsset(root, path); prefabs++; }
            PrefabUtility.UnloadPrefabContents(root);
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        sb.AppendLine($"Scene LODGroups changed: {scene} (drawn farther: {sceneFar}). Prefabs changed: {prefabs} (drawn farther: {prefabFar}). Scene saved.");
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/smooth-lods.txt", sb.ToString());
        Debug.Log("Smooth Tree Fade + Longer View: " + sb);
    }

    static bool Fix(LODGroup g, out bool farther)
    {
        farther = false;
        bool changed = false;
        LOD[] lods = g.GetLODs();
        if (lods.Length == 0) return false;
        if (g.fadeMode != LODFadeMode.CrossFade) { g.fadeMode = LODFadeMode.CrossFade; changed = true; }
        if (!g.animateCrossFading) { g.animateCrossFading = true; changed = true; }

        float size = g.size * MaxAbs(g.transform.lossyScale);
        if (size >= MinSize)
        {
            // screen height of an object of this size at MinDrawDistance (lodBias 1)
            float want = size / (2f * Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) * MinDrawDistance);
            int last = lods.Length - 1;
            float floor = last > 0 ? lods[last - 1].screenRelativeTransitionHeight * 0.9f : 1f;
            want = Mathf.Min(want, floor);
            if (want < lods[last].screenRelativeTransitionHeight - 0.0005f)
            {
                lods[last].screenRelativeTransitionHeight = Mathf.Max(0.002f, want);
                farther = changed = true;
            }
        }
        if (changed) g.SetLODs(lods);
        return changed;
    }

    static float MaxAbs(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.z)));
}
