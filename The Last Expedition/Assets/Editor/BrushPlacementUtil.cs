using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shared placement helpers for the Placement Brush and the Animal Brush.</summary>
public static class BrushPlacementUtil
{
    /// <summary>Ground under a point (from above), skipping anything under the ignored roots. False if nothing.</summary>
    public static bool GroundAt(Vector3 p, LayerMask mask, System.Func<Transform, bool> ignore, out RaycastHit ground, float from = 60f)
    {
        RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * from, Vector3.down, from * 2f + 200f, mask, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit h in hits)
        {
            if (ignore != null && ignore(h.transform)) continue;
            ground = h;
            return true;
        }
        ground = default;
        return false;
    }

    /// <summary>The point is in / under a pond, swamp or the sea.</summary>
    public static bool InWater(Vector3 p)
    {
        if (WaterBody.FindAt(p + Vector3.up * 0.05f, 0.1f) != null) return true;
        OceanSurface ocean = OceanSurface.Instance != null ? OceanSurface.Instance : Object.FindAnyObjectByType<OceanSurface>();
        return ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p) && p.y < ocean.SeaLevel + 0.05f;
    }

    /// <summary>Something solid (a rock, a wall, a building...) other than the ground is within radius of the spot.</summary>
    public static bool Blocked(Vector3 groundPoint, float radius, Collider ground, System.Func<Transform, bool> ignore)
    {
        if (radius <= 0f) return false;
        Vector3 c = groundPoint + Vector3.up * (radius + 0.15f);
        foreach (Collider col in Physics.OverlapSphere(c, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (col == ground || col is TerrainCollider) continue;
            if (ignore != null && ignore(col.transform)) continue;
            return true;
        }
        return false;
    }

    /// <summary>Simple spatial grid so "minimum distance between copies" stays fast with thousands of objects.</summary>
    public class SpacingGrid
    {
        readonly float cell;
        readonly Dictionary<Vector2Int, List<Vector3>> cells = new Dictionary<Vector2Int, List<Vector3>>();
        public SpacingGrid(float cellSize) { cell = Mathf.Max(0.25f, cellSize); }
        Vector2Int Key(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.z / cell));
        public void Add(Vector3 p)
        {
            var k = Key(p);
            if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<Vector3>();
            l.Add(p);
        }
        public bool AnyWithin(Vector3 p, float d)
        {
            if (d <= 0f) return false;
            var k = Key(p);
            int r = Mathf.CeilToInt(d / cell);
            float d2 = d * d;
            for (int x = -r; x <= r; x++)
                for (int z = -r; z <= r; z++)
                    if (cells.TryGetValue(new Vector2Int(k.x + x, k.y + z), out var l))
                        foreach (Vector3 q in l)
                        {
                            float dx = q.x - p.x, dz = q.z - p.z;
                            if (dx * dx + dz * dz < d2) return true;
                        }
            return false;
        }
    }

    // ------------------------------------------------------------------ optimisation

    /// <summary>
    /// Adds a one-level LOD Group that stops drawing the object when it is smaller than cullPercent of the screen
    /// (far away). Skipped when the object already has LODs.
    /// </summary>
    public static bool AddCulling(GameObject go, float cullPercent)
    {
        if (go.GetComponentInChildren<LODGroup>(true) != null) return false;
        var renderers = go.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return false;
        var lod = go.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(Mathf.Clamp(cullPercent, 0.1f, 50f) / 100f, renderers) });
        lod.RecalculateBounds();
        return true;
    }

    /// <summary>Small objects (under minSize metres) don't cast shadows: big saving with grass / rocks / bushes.</summary>
    public static void SmallNoShadows(GameObject go, float minSize)
    {
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            if (r.bounds.size.magnitude < minSize) r.shadowCastingMode = ShadowCastingMode.Off;
    }

    /// <summary>Only plain decoration (no scripts, no Rigidbody) can be static: chopped trees or pushed rocks must move.</summary>
    public static bool CanBeStatic(GameObject go)
    {
        if (go.GetComponentInChildren<Rigidbody>(true) != null) return false;
        foreach (MonoBehaviour m in go.GetComponentsInChildren<MonoBehaviour>(true)) if (m != null) return false;
        if (go.GetComponentInChildren<Animator>(true) != null) return false;
        return true;
    }

    public static void MakeStatic(GameObject go)
    {
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
    }

    /// <summary>Turns on GPU instancing on every material these prefabs use (many copies of one tree = far fewer draw calls).</summary>
    public static int EnableInstancing(IEnumerable<GameObject> prefabs)
    {
        int n = 0;
        var done = new HashSet<Material>();
        foreach (GameObject p in prefabs)
        {
            if (p == null) continue;
            foreach (Renderer r in p.GetComponentsInChildren<Renderer>(true))
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || !done.Add(m) || m.enableInstancing) continue;
                    if (!AssetDatabase.Contains(m) || AssetDatabase.GetAssetPath(m).EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) continue;   // embedded model materials can't be saved
                    Undo.RecordObject(m, "Enable GPU Instancing");
                    m.enableInstancing = true;
                    EditorUtility.SetDirty(m);
                    n++;
                }
        }
        return n;
    }

    /// <summary>The chunk parent ("Chunk 3_-1") for a position, created under the container if needed.</summary>
    public static Transform Chunk(Transform container, Vector3 p, float size)
    {
        int x = Mathf.FloorToInt(p.x / size), z = Mathf.FloorToInt(p.z / size);
        string name = $"Chunk {x}_{z}";
        Transform t = container.Find(name);
        if (t == null)
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Chunk");
            t = go.transform;
            t.SetParent(container, false);
            t.position = new Vector3((x + 0.5f) * size, 0f, (z + 0.5f) * size);
        }
        return t;
    }

    public static bool IsChunk(Transform t) => t != null && t.name.StartsWith("Chunk ") && t.GetComponents<Component>().Length == 1;

    /// <summary>Every placed object under the container (direct children and the children of chunk groups).</summary>
    public static List<Transform> Placed(Transform container)
    {
        var list = new List<Transform>();
        if (container == null) return list;
        foreach (Transform c in container)
        {
            if (IsChunk(c)) foreach (Transform cc in c) list.Add(cc);
            else list.Add(c);
        }
        return list;
    }

    /// <summary>The prefab asset a placed copy came from (or null).</summary>
    public static GameObject SourceOf(GameObject go)
    {
        GameObject src = PrefabUtility.GetCorrespondingObjectFromSource(go);
        if (src != null) return src;
        string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }
}
