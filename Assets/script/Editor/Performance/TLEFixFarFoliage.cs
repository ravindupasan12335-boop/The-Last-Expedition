using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Performance > Fix Far Palms + Leaf Fade.
/// Far palms looked faded / see-through and brown. Three causes, fixed for the open scene and the NatureScans prefabs:
///   1. Leaf textures of cut-out (alpha clip) materials without "Mip Maps Preserve Coverage": smaller mips average the
///      alpha down, so far leaves fall under the cutoff and vanish. Turned on, with the reference = the material cutoff.
///   2. "*_DistLOD{n}" copies (Add Distance LODs To Heavy Prefabs) forced Mesh LOD 2n: for leaf-card meshes that removed
///      most fronds (palm: 512 of 15,851 tris). Leafy copies now use Mesh LOD n (palm: 8.4k / 4.2k / 2.2k tris).
///   3. Lower LOD levels whose material list repeats one material where LOD0 has a leaf material in that slot
///      (Rhapis palms: leaves drawn with the trunk material). They get LOD0's materials.
/// Safe to rerun. Revert = git checkout the scene, prefabs and texture .meta files.
/// </summary>
static class TLEFixFarFoliage
{
    [MenuItem("Tools/The Last Expedition/Performance/Fix Far Palms + Leaf Fade")]
    static void Run()
    {
        var sb = new StringBuilder();
        int tex = 0, lodCopies = 0, mats = 0, prefabs = 0;
        var clipMats = new HashSet<Material>();

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Environment/NatureScans/Prefabs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = PrefabUtility.LoadPrefabContents(path);
            int c = FixGroups(root.GetComponentsInChildren<LODGroup>(true), clipMats, ref lodCopies, ref mats);
            if (c > 0) { PrefabUtility.SaveAsPrefabAsset(root, path); prefabs++; }
            PrefabUtility.UnloadPrefabContents(root);
        }
        // scene copies (some are unpacked or carry overrides)
        var groups = Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int sceneChanged = FixGroups(groups, clipMats, ref lodCopies, ref mats, recordOverrides: true);

        foreach (var m in clipMats)
        {
            var t = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
            if (t == null || !(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) is TextureImporter imp)) continue;
            float cut = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0.5f;
            if (imp.mipMapsPreserveCoverage && Mathf.Abs(imp.alphaTestReferenceValue - cut) < 0.01f) continue;
            imp.mipMapsPreserveCoverage = true;
            imp.alphaTestReferenceValue = cut;
            imp.SaveAndReimport();
            tex++;
            sb.AppendLine($"  preserve coverage: {t.name} (cutoff {cut:0.###})");
        }
        if (sceneChanged > 0) { EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene()); EditorSceneManager.SaveOpenScenes(); }
        sb.Insert(0, $"Leaf textures fixed: {tex}. Leafy distance copies made denser: {lodCopies}. LOD levels given LOD0's materials: {mats}. Prefabs saved: {prefabs}. Scene groups changed: {sceneChanged}.\n");
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/far-foliage.txt", sb.ToString());
        Debug.Log("Fix Far Palms + Leaf Fade: " + sb);
    }

    static bool IsClip(Material m) => m != null && m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f;

    static int FixGroups(IEnumerable<LODGroup> groups, HashSet<Material> clipMats, ref int lodCopies, ref int mats, bool recordOverrides = false)
    {
        int changedGroups = 0;
        foreach (var g in groups)
        {
            if (g == null || g.GetComponentInParent<Camera>() != null) continue;
            var lods = g.GetLODs();
            if (lods.Length == 0) continue;
            bool changed = false;
            foreach (var l in lods) foreach (var r in l.renderers) if (r) foreach (var m in r.sharedMaterials) if (IsClip(m)) clipMats.Add(m);

            // 3. LOD0 renderers by mesh-file, to compare material slots
            var lod0 = lods[0].renderers.Where(r => r).ToArray();
            for (int i = 1; i < lods.Length; i++)
                foreach (var r in lods[i].renderers)
                {
                    if (!r) continue;
                    var ms = r.sharedMaterials;
                    if (ms.Length < 2 || ms.Distinct().Count() > 1) continue;          // only lists that repeat one material
                    var src = lod0.FirstOrDefault(x => x.sharedMaterials.Length == ms.Length && x.sharedMaterials.Distinct().Count() == ms.Length
                                                      && x.sharedMaterials.Contains(ms[0]) && x.sharedMaterials.Any(IsClip));
                    if (src == null) continue;
                    r.sharedMaterials = src.sharedMaterials;
                    if (recordOverrides) PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                    mats++; changed = true;
                }

            // 2. gentler forced Mesh LOD for leafy distance copies
            foreach (var l in lods)
                foreach (var r in l.renderers)
                {
                    if (!r) continue;
                    int at = r.name.LastIndexOf("_DistLOD");
                    if (at < 0 || !int.TryParse(r.name.Substring(at + 8), out int n)) continue;
                    if (!r.sharedMaterials.Any(IsClip)) continue;
                    if (r.forceMeshLod == n) continue;
                    r.forceMeshLod = (short)n;
                    if (recordOverrides) PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                    lodCopies++; changed = true;
                }
            if (changed) { changedGroups++; EditorUtility.SetDirty(g); }
        }
        return changedGroups;
    }
}
