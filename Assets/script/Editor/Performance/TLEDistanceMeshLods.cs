using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > The Last Expedition > Performance > Add Distance LODs To Heavy Prefabs.
/// Many scanned plants keep a very dense last LOD (e.g. the harvestable palm: one LOD of ~616k triangles drawn out to
/// 1.5% screen height; RoseBush LOD1 still 56k), and that geometry does not shrink on the Low preset.
/// For every prefab the open scene uses whose LODGroup's last level is heavy, this:
///   1. turns on "Generate Mesh LODs" on that level's models (Unity 6 Mesh LOD, kept in the same mesh), and
///   2. appends LOD levels made of plain copies of those renderers (MeshFilter + MeshRenderer only, named *_DistLOD*)
///      with Renderer.forceMeshLod set to a coarser level. Forced levels avoid mixing automatic Mesh LOD selection
///      with the LODGroup (Unity advises against that).
/// Colliders and scripts are untouched; scripts that hide "all child renderers" (TreeObject, BushObject) also hide the copies.
/// Safe to rerun: groups that already have *_DistLOD* copies are skipped. Revert = git checkout the prefabs / .meta files.
/// </summary>
static class TLEDistanceMeshLods
{
    const int MinTris = 10000;          // last LOD lighter than this is left alone
    const string Tag = "_DistLOD";

    [MenuItem("Tools/The Last Expedition/Performance/Add Distance LODs To Heavy Prefabs")]
    static void Run()
    {
        var sb = new StringBuilder();
        var scene = SceneManager.GetActiveScene();
        var prefabPaths = AssetDatabase.GetDependencies(scene.path, true).Where(p => p.EndsWith(".prefab")).ToList();

        // Pass 1: find the work and turn on Mesh LOD generation on the models (reimport before editing prefabs).
        var jobs = new List<string>();
        var importers = new HashSet<ModelImporter>();
        foreach (var path in prefabPaths)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root == null) continue;
            bool any = false;
            foreach (var lg in root.GetComponentsInChildren<LODGroup>(true))
            {
                if (!OwnedHere(lg) || AlreadyDone(lg)) continue;
                var lods = lg.GetLODs();
                if (lods.Length == 0 || Tris(lods[lods.Length - 1]) < MinTris) continue;
                foreach (var r in lods[lods.Length - 1].renderers)
                {
                    var m = MeshOf(r);
                    if (m && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(m)) is ModelImporter imp) importers.Add(imp);
                }
                any = true;
            }
            if (any) jobs.Add(path);
        }
        int reimported = 0;
        foreach (var imp in importers)
        {
            var so = new SerializedObject(imp);
            var p = so.FindProperty("generateMeshLods");
            if (p == null) { sb.AppendLine("  (no generateMeshLods on " + imp.assetPath + ")"); continue; }
            bool on = p.propertyType == SerializedPropertyType.Boolean ? p.boolValue : p.intValue != 0;
            if (on) continue;
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = true; else p.intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            imp.SaveAndReimport();
            reimported++;
        }

        // Pass 2: add the forced Mesh LOD levels.
        int groups = 0;
        foreach (var path in jobs)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            bool changed = false;
            try
            {
                foreach (var lg in root.GetComponentsInChildren<LODGroup>(true))
                {
                    if (!OwnedHere(lg) || AlreadyDone(lg)) continue;
                    var lods = lg.GetLODs();
                    if (lods.Length == 0) continue;
                    var last = lods[lods.Length - 1];
                    long tris = Tris(last);
                    if (tris < MinTris) continue;
                    int maxLevel = last.renderers.Where(r => r).Select(r => MeshOf(r)).Where(m => m).Select(m => m.lodCount - 1).DefaultIfEmpty(0).Min();
                    if (maxLevel < 2) { sb.AppendLine("  skip (mesh has no Mesh LODs) " + path); continue; }

                    float lastH = last.screenRelativeTransitionHeight;
                    float prevH = lods.Length > 1 ? lods[lods.Length - 2].screenRelativeTransitionHeight : 1f;
                    float[] heights; int[] levels;
                    if (lods.Length == 1)
                    {
                        // Single dense LOD (palm): full detail only up close.
                        heights = new[] { 0.3f, 0.12f, 0.045f, lastH };
                        levels = new[] { 2, 4, 6 };
                    }
                    else
                    {
                        float span = prevH - lastH;
                        heights = new[] { lastH + span * 0.4f, lastH + span * 0.15f, lastH };
                        levels = new[] { 2, 4 };
                    }
                    if (heights.Zip(heights.Skip(1), (a, b) => a > b).Any(ok => !ok)) { sb.AppendLine("  skip (heights) " + path); continue; }

                    var list = lods.Take(lods.Length - 1).ToList();
                    list.Add(new LOD(heights[0], last.renderers) { fadeTransitionWidth = last.fadeTransitionWidth });
                    for (int i = 0; i < levels.Length; i++)
                    {
                        short lvl = (short)Mathf.Min(levels[i], maxLevel);
                        bool farthest = i == levels.Length - 1;
                        var copies = last.renderers.Where(r => r is MeshRenderer).Select(r => Copy((MeshRenderer)r, lvl, farthest, i + 1)).ToArray();
                        list.Add(new LOD(heights[i + 1], copies) { fadeTransitionWidth = last.fadeTransitionWidth });
                    }
                    lg.SetLODs(list.ToArray());
                    lg.RecalculateBounds();
                    sb.AppendLine(string.Format("  {0}  last LOD {1} tris -> +{2} levels (Mesh LOD {3})", path, tris, levels.Length,
                                                string.Join("/", levels.Select(l => Mathf.Min(l, maxLevel)))));
                    groups++;
                    changed = true;
                }
                if (changed) PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        sb.Insert(0, "Distance LODs: " + groups + " LOD group(s) in " + jobs.Count + " prefab(s); Mesh LOD turned on for " + reimported + " model(s)\n");
        Debug.Log(sb.ToString());
        System.IO.Directory.CreateDirectory("Temp/Perf");
        System.IO.File.WriteAllText("Temp/Perf/distance-lods.txt", sb.ToString());
    }

    static MeshRenderer Copy(MeshRenderer src, short level, bool noShadows, int n)
    {
        var go = new GameObject(src.name + Tag + n);
        go.layer = src.gameObject.layer;
        go.tag = src.gameObject.tag;
        GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(src.gameObject));
        go.transform.SetParent(src.transform.parent, false);
        go.transform.localPosition = src.transform.localPosition;
        go.transform.localRotation = src.transform.localRotation;
        go.transform.localScale = src.transform.localScale;
        go.AddComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = src.sharedMaterials;
        r.shadowCastingMode = noShadows ? ShadowCastingMode.Off : src.shadowCastingMode;
        r.receiveShadows = src.receiveShadows;
        r.lightProbeUsage = src.lightProbeUsage;
        r.reflectionProbeUsage = src.reflectionProbeUsage;
        r.motionVectorGenerationMode = src.motionVectorGenerationMode;
        r.renderingLayerMask = src.renderingLayerMask;
        r.allowOcclusionWhenDynamic = src.allowOcclusionWhenDynamic;
        r.enabled = src.enabled;
        r.forceMeshLod = level;
        return r;
    }

    /// <summary>The LODGroup is defined in this prefab (not inherited from a base / nested prefab).</summary>
    static bool OwnedHere(LODGroup lg) => PrefabUtility.GetCorrespondingObjectFromSource(lg) == null || PrefabUtility.IsAddedComponentOverride(lg);

    static bool AlreadyDone(LODGroup lg) => lg.GetLODs().SelectMany(l => l.renderers).Any(r => r && r.name.Contains(Tag));

    static Mesh MeshOf(Renderer r)
    {
        if (r == null) return null;
        var mf = r.GetComponent<MeshFilter>();
        return mf ? mf.sharedMesh : null;
    }

    static long Tris(LOD lod)
    {
        long t = 0;
        foreach (var r in lod.renderers)
        {
            var m = MeshOf(r);
            if (m == null) continue;
            for (int s = 0; s < m.subMeshCount; s++) t += (long)m.GetIndexCount(s) / 3;
        }
        return t;
    }
}
