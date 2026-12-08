using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > Temple > Fix Stairs + Missing Colliders (open scene)
///  - Every TempleStairs: collider mode Smooth Ramp. The exact-step collider (the whole visual mesh, 100k+ vertices)
///    made the player catch on every step edge, and the 0.42 m steps of the steep flight could not be climbed at all.
///  - Every TempleSpiralStairs: Smooth Ramp as well.
///  - Any mesh under a root named "Temple..." with no collider on itself or a parent (the dungeon gate arches)
///    gets a non-convex MeshCollider, so the arch blocks but its opening stays walkable.
/// Trap roots are left alone (their chains / balls are meant to be passable or handled by the trap scripts).
/// Log: Temp/TempleColliderFixes.txt
/// </summary>
public static class TempleColliderFixes
{
    [MenuItem("Tools/Temple/Fix Stairs + Missing Colliders (open scene)")]
    public static void Run()
    {
        if (Application.isPlaying) { Debug.LogWarning("Exit Play mode first."); return; }
        var scene = SceneManager.GetActiveScene();
        var log = new StringBuilder();

        foreach (var s in Object.FindObjectsByType<TempleStairs>(FindObjectsInactive.Include))
        {
            if (s.gameObject.scene != scene) continue;
            Undo.RecordObject(s, "Temple stairs smooth ramp");
            log.AppendLine($"stairs {s.name}: {s.colliderMode} -> SmoothRamp (height {s.totalHeight}, run {s.TotalDepth:0.0}, " +
                           $"slope {Mathf.Atan2(s.totalHeight, s.TotalDepth) * Mathf.Rad2Deg:0}°)");
            s.colliderMode = TempleStairs.ColliderMode.SmoothRamp;
            s.Rebuild();
            EditorUtility.SetDirty(s);
        }
        foreach (var s in Object.FindObjectsByType<TempleSpiralStairs>(FindObjectsInactive.Include))
        {
            if (s.gameObject.scene != scene) continue;
            log.AppendLine($"spiral stairs {s.name}: {s.colliderMode} (kept; already a ramp unless ExactSteps)");
            if (s.colliderMode == TempleStairs.ColliderMode.ExactSteps)
            {
                Undo.RecordObject(s, "Temple spiral stairs smooth ramp");
                s.colliderMode = TempleStairs.ColliderMode.SmoothRamp;
                s.Rebuild();
                EditorUtility.SetDirty(s);
            }
        }

        int added = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (!root.name.StartsWith("Temple") || root.name.ToLower().Contains("trap")) continue;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.GetComponentInParent<Collider>(true) != null) continue;
                if (mf.GetComponent<MeshRenderer>() == null) continue;
                var mc = Undo.AddComponent<MeshCollider>(mf.gameObject);
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
                added++;
                log.AppendLine($"collider added: {Path(mf.transform)}");
            }
        }
        log.AppendLine($"mesh colliders added: {added}");
        EditorSceneManager.MarkSceneDirty(scene);
        File.WriteAllText("Temp/TempleColliderFixes.txt", log.ToString());
        Debug.Log("[Temple] " + log);
    }

    static string Path(Transform t) { string p = t.name; while (t.parent != null) { t = t.parent; p = t.name + "/" + p; } return p; }
}
