using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Keeps the generated temple pieces working in Play mode.
///  1. Their meshes are built by script, so "Batching Static" must be off for them: Unity's static batching
///     would take over the mesh when Play starts and the piece can vanish. Switched off automatically
///     (on load and every time you press Play).
///  2. Tools > Temple > Sink Terrain Under Round Floors: pushes the terrain down under every Temple Round Floor,
///     so the ground can't poke through the slabs. Offered once automatically when it finds that happening.
/// </summary>
[InitializeOnLoad]
public static class TempleSceneFixes
{
    const string TerrainOfferKey = "TheLastExpedition.TempleRoundFloor.TerrainSinkOffered";

    static TempleSceneFixes()
    {
        EditorApplication.delayCall += () => { ClearBatchingStatic(); OfferTerrainSinkOnce(); };
        EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.ExitingEditMode) ClearBatchingStatic(); };
    }

    // ---------------------------------------------------------------- 1. no static batching for generated meshes
    static void ClearBatchingStatic()
    {
        if (Application.isPlaying) return;
        var gos = new List<GameObject>();
        foreach (var c in Object.FindObjectsByType<TempleStairs>()) gos.Add(c.gameObject);
        foreach (var c in Object.FindObjectsByType<TempleStairsRoof>()) gos.Add(c.gameObject);
        foreach (var c in Object.FindObjectsByType<TempleSpiralStairs>()) gos.Add(c.gameObject);
        foreach (var c in Object.FindObjectsByType<TempleCircularWall>()) gos.Add(c.gameObject);
        foreach (var c in Object.FindObjectsByType<TempleRoundFloor>()) gos.Add(c.gameObject);
        foreach (var c in Object.FindObjectsByType<TempleRoundRoof>()) gos.Add(c.gameObject);
        foreach (var c in Object.FindObjectsByType<TempleRingDoor>()) gos.Add(c.gameObject);
        int fixedCount = 0;
        foreach (var go in gos)
        {
            var flags = GameObjectUtility.GetStaticEditorFlags(go);
            if ((flags & StaticEditorFlags.BatchingStatic) == 0) continue;
            GameObjectUtility.SetStaticEditorFlags(go, flags & ~StaticEditorFlags.BatchingStatic);
            EditorSceneManager.MarkSceneDirty(go.scene);
            fixedCount++;
        }
        if (fixedCount > 0) Debug.Log($"[Temple] Switched off Batching Static on {fixedCount} generated temple piece(s) so they show in Play mode.");
    }

    // ---------------------------------------------------------------- 2. terrain under the round floor
    const float Below = 0.25f; // terrain ends up this far under the floor's top

    static void OfferTerrainSinkOnce()
    {
        if (EditorPrefs.GetBool(TerrainOfferKey, false) || Application.isPlaying) return;
        var floors = Object.FindObjectsByType<TempleRoundFloor>();
        if (floors.Length == 0) return;
        int poking = 0;
        foreach (var f in floors) poking += Sink(f, apply: false);
        EditorPrefs.SetBool(TerrainOfferKey, true);
        if (poking == 0) return;
        if (EditorUtility.DisplayDialog("Temple floor",
                "The terrain comes up through the Temple Round Floor (that's why the floor disappears near you in Play mode).\n\n" +
                $"Push the terrain down {Below} m under the floor? Only the ground under the floor changes, and Ctrl+Z undoes it.",
                "Push terrain down", "Not now"))
            SinkAll();
    }

    [MenuItem("Tools/Temple/Sink Terrain Under Round Floors")]
    static void SinkAll()
    {
        var floors = Object.FindObjectsByType<TempleRoundFloor>();
        if (floors.Length == 0) { EditorUtility.DisplayDialog("Temple floor", "No Temple Round Floor in the open scene.", "OK"); return; }
        int changed = 0;
        foreach (var f in floors) changed += Sink(f, apply: true);
        Debug.Log(changed > 0
            ? $"[Temple] Pushed {changed} terrain points down under the round floor(s). Ctrl+Z undoes it."
            : "[Temple] The terrain was already under the round floor(s).");
    }

    // Lowers terrain heights under the floor to 'Below' under its top. Returns how many points were (or would be) changed.
    static int Sink(TempleRoundFloor floor, bool apply)
    {
        Vector3 c = floor.transform.position;
        float R = floor.radius + 0.3f;
        float top = c.y;
        int total = 0;
        foreach (Terrain t in Terrain.activeTerrains)
        {
            TerrainData td = t.terrainData;
            if (td == null) continue;
            Vector3 tp = t.transform.position, size = td.size;
            int res = td.heightmapResolution;
            float step = size.x / (res - 1), stepZ = size.z / (res - 1);
            int x0 = Mathf.Clamp(Mathf.FloorToInt((c.x - R - tp.x) / step), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((c.x + R - tp.x) / step), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((c.z - R - tp.z) / stepZ), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((c.z + R - tp.z) / stepZ), 0, res - 1);
            if (x1 <= x0 || z1 <= z0) continue;

            float[,] h = td.GetHeights(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
            float limit = (top - Below - tp.y) / size.y;
            float poke = (top - 0.02f - tp.y) / size.y;
            int count = 0;
            for (int j = 0; j <= z1 - z0; j++)
                for (int i = 0; i <= x1 - x0; i++)
                {
                    float wx = tp.x + (x0 + i) * step, wz = tp.z + (z0 + j) * stepZ;
                    if ((wx - c.x) * (wx - c.x) + (wz - c.z) * (wz - c.z) > R * R) continue;
                    if (apply ? h[j, i] > limit : h[j, i] > poke)
                    {
                        count++;
                        if (apply) h[j, i] = Mathf.Max(0f, limit);
                    }
                }
            if (apply && count > 0)
            {
                Undo.RegisterCompleteObjectUndo(td, "Sink Terrain Under Temple Floor");
                td.SetHeights(x0, z0, h);
                EditorUtility.SetDirty(td);
            }
            total += count;
        }
        return total;
    }
}
