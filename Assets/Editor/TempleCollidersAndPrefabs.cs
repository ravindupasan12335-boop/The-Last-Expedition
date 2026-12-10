using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Temple scene helper (Tools > Temple > Add Colliders + Build Prefabs).
///  1. Opens Assets/Scenes/temple.unity (if it isn't open yet).
///  2. For every model (FBX) used in the scene, builds a prefab in Assets/Temple_Assets
///     (a prefab variant of the FBX, so it stays linked to the model) with fitting colliders:
///       - walls / blocks / floor tiles / panels  -> BoxCollider per mesh (cheap, flat shapes)
///       - props / artifact                       -> convex MeshCollider (can get a Rigidbody / be picked up later)
///       - everything else (stairs, gates, doors, statues, round floor, table, traps)
///                                                -> MeshCollider (exact shape, keeps doorways/steps walkable)
///  3. Swaps the scene objects over to the new prefabs, keeping their position, rotation, scale and other changes.
///  4. Any other mesh in the scene without a collider gets one using the same rules.
/// Safe to run again: existing prefabs are reused and objects that already have colliders are skipped.
/// </summary>
public static class TempleCollidersAndPrefabs
{
    const string ScenePath = "Assets/Scenes/temple.unity";
    const string OutFolder = "Assets/Temple_Assets";

    enum Kind { Box, ConvexMesh, Mesh }

    static readonly string[] BoxWords = { "wall", "block", "floor_tile", "panel" };
    static readonly string[] ConvexWords = { "prop", "artifact" };

    [MenuItem("Tools/Temple/Add Colliders + Build Prefabs")]
    public static void Run()
    {
        if (Application.isPlaying) { EditorUtility.DisplayDialog("Temple", "Exit Play mode first.", "OK"); return; }

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        if (!AssetDatabase.IsValidFolder(OutFolder))
            AssetDatabase.CreateFolder("Assets", "Temple_Assets");

        var log = new StringBuilder("[Temple] Colliders + prefabs report\n");

        // ---- 1. Model instances in the scene, grouped by source FBX ----
        var instances = new List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                GameObject go = t.gameObject;
                if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go)) continue;
                string src = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
                if (src.StartsWith(OutFolder + "/")) continue; // already converted on an earlier run
                if (PrefabUtility.GetPrefabAssetType(go) == PrefabAssetType.Model) instances.Add(go);
            }

        var prefabFor = new Dictionary<string, GameObject>();
        foreach (string modelPath in instances.Select(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot).Distinct())
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            string prefabPath = $"{OutFolder}/{model.name}.prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            if (prefab == null)
            {
                var temp = (GameObject)PrefabUtility.InstantiatePrefab(model);
                string added = AddColliders(temp, model.name);
                prefab = PrefabUtility.SaveAsPrefabAsset(temp, prefabPath);
                Object.DestroyImmediate(temp);
                log.AppendLine($"  Prefab  {prefabPath}  <- {modelPath}  [{added}]");
            }
            else
            {
                log.AppendLine($"  Prefab  {prefabPath}  (already existed, reused)");
            }
            prefabFor[modelPath] = prefab;
        }

        // ---- 2. Point the scene objects at the new prefabs, keeping their overrides ----
        var settings = new PrefabReplacingSettings
        {
            logInfo = false,
            objectMatchMode = ObjectMatchMode.ByHierarchy,
            prefabOverridesOptions = PrefabOverridesOptions.KeepAllPossibleOverrides,
        };
        foreach (GameObject inst in instances)
        {
            string modelPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(inst);
            try
            {
                PrefabUtility.ReplacePrefabAssetOfPrefabInstance(inst, prefabFor[modelPath], settings, InteractionMode.AutomatedAction);
                log.AppendLine($"  Scene   {inst.name} -> {Path.GetFileName(AssetDatabase.GetAssetPath(prefabFor[modelPath]))}");
            }
            catch (System.Exception e)
            {
                // Fallback: keep the FBX link and just add colliders on the scene object.
                string added = AddColliders(inst, Path.GetFileNameWithoutExtension(modelPath));
                log.AppendLine($"  Scene   {inst.name}: could not swap prefab ({e.Message}); added colliders in scene [{added}]");
            }
        }

        // ---- 3. Anything else in the scene with a mesh but no collider ----
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (r.GetComponent<Collider>() != null) continue;
                if (r.GetComponentInParent<Collider>() != null || r.transform.root.GetComponentInChildren<Collider>() != null) continue;
                if (PrefabUtility.IsPartOfPrefabInstance(r.gameObject)
                    && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(r.gameObject).StartsWith(OutFolder + "/")) continue;
                string added = AddCollider(r.gameObject, KindFor(r.transform.root.name));
                log.AppendLine($"  Extra   {GetPath(r.transform)} [{added}]");
            }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        log.AppendLine($"  Done: {prefabFor.Count} prefabs in {OutFolder}, {instances.Count} scene objects updated, scene saved.");
        Debug.Log(log.ToString());
    }

    // Adds colliders to every mesh under 'root'. Returns a short summary.
    static string AddColliders(GameObject root, string modelName)
    {
        if (root.GetComponentInChildren<Collider>(true) != null) return "already had colliders";
        Kind kind = KindFor(modelName);
        var parts = new List<string>();
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            if (r is MeshRenderer || r is SkinnedMeshRenderer)
                parts.Add(AddCollider(r.gameObject, kind));
        return parts.Count == 0 ? "no meshes" : string.Join(", ", parts.GroupBy(p => p).Select(g => $"{g.Count()}x {g.Key}"));
    }

    static string AddCollider(GameObject go, Kind kind)
    {
        Mesh mesh = null;
        var smr = go.GetComponent<SkinnedMeshRenderer>();
        if (smr != null) mesh = smr.sharedMesh;
        else if (go.TryGetComponent(out MeshFilter mf)) mesh = mf.sharedMesh;
        if (mesh == null) return "skipped (no mesh)";

        // Skinned (animated) meshes deform, so a mesh collider wouldn't follow them: use a box around the mesh.
        if (kind == Kind.Box || smr != null)
        {
            var box = go.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = mesh.bounds.size;
            return "BoxCollider";
        }

        var mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;
        mc.convex = kind == Kind.ConvexMesh;
        return mc.convex ? "MeshCollider (convex)" : "MeshCollider";
    }

    static Kind KindFor(string name)
    {
        string n = name.ToLowerInvariant();
        if (ConvexWords.Any(n.Contains)) return Kind.ConvexMesh;
        if (BoxWords.Any(n.Contains)) return Kind.Box;
        return Kind.Mesh;
    }

    static string GetPath(Transform t) => t.parent == null ? t.name : GetPath(t.parent) + "/" + t.name;
}
