using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Temple > Make Gates Open When Player Is Close
/// Adds a Temple Gate Opener to both gate prefabs, so every placed gate gets it:
///  - Ruins_DoubleDoor_Gate (front door): opens when the player comes close, closes when they walk away.
///  - Ruins_Gate_Unity (back door): opens when the player comes close and stays open.
/// The door leaves are also taken off "Batching Static" (static-batched objects can't move in the game),
/// in the prefabs and in the open scenes. Run it again any time; it keeps settings you changed.
/// </summary>
public static class TempleGateOpenerSetup
{
    const string FrontPath = "Assets/Temple_Assets/Ruins_DoubleDoor_Gate.prefab";
    const string BackPath = "Assets/Temple_Assets/Ruins_Gate_Unity.prefab";

    [MenuItem("Tools/Temple/Make Gates Open When Player Is Close")]
    static void Run()
    {
        string front = Setup(FrontPath, stayOpen: false);
        string back = Setup(BackPath, stayOpen: true);

        // placed gates: leaves must be able to move
        int scenes = 0;
        foreach (var o in Object.FindObjectsByType<TempleGateOpener>(FindObjectsInactive.Include))
        {
            if (UnmarkLeaves(o)) { EditorSceneManager.MarkSceneDirty(o.gameObject.scene); scenes++; }
        }
        Debug.Log($"[Temple] Front gate: {front}. Back gate: {back}." + (scenes > 0 ? $" Made the leaves movable on {scenes} placed gate(s)." : "") +
                  " Select a gate to see the green (opens) / orange (closes) circles; change Open Distance / Close Distance on its Temple Gate Opener.");
    }

    const string CleanFramePath = "Assets/Temple_Assets/Doors/Ruins_DoubleDoor_Gate_Frame.asset";

    // The front gate's frame model has thin stray faces stretched across the doorway (the black slivers you see there);
    // its collider is made from the same model, so they block the way even with the doors open. This makes a copy of
    // the frame without any face in the doorway (the space the closed leaves fill), for its collider and its look.
    // Returns the clean mesh and the original it replaces (null if nothing to do).
    static Mesh CleanFrame(string path, out Mesh original, out int removed)
    {
        original = null; removed = 0;
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) return null;
        Transform l = Find(asset.transform, "Door_L", "Door_Left"), r = Find(asset.transform, "Door_R", "Door_Right");
        if (l == null || r == null) return null;
        MeshFilter frame = null;
        foreach (var mf in asset.GetComponentsInChildren<MeshFilter>(true))
            if (!mf.transform.IsChildOf(l) && !mf.transform.IsChildOf(r) && mf.sharedMesh != null) { frame = mf; break; }
        if (frame == null) return null;
        original = frame.sharedMesh;

        // the doorway in the frame's own space: the box the two closed leaves fill
        bool any = false;
        Bounds box = new Bounds();
        foreach (var leaf in new[] { l, r })
        {
            var lm = leaf.GetComponent<MeshFilter>();
            if (lm == null || lm.sharedMesh == null) continue;
            Bounds b = lm.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                Vector3 p = frame.transform.InverseTransformPoint(leaf.TransformPoint(c));
                if (!any) { box = new Bounds(p, Vector3.zero); any = true; } else box.Encapsulate(p);
            }
        }
        if (!any) return null;

        // axes: up, through the door (the thinnest), across
        Vector3 upL = frame.transform.InverseTransformDirection(Vector3.up);
        int up = 0;
        for (int k = 1; k < 3; k++) if (Mathf.Abs(upL[k]) > Mathf.Abs(upL[up])) up = k;
        int depth = -1;
        for (int k = 0; k < 3; k++) if (k != up && (depth < 0 || box.size[k] < box.size[depth])) depth = k;
        int across = 3 - up - depth;
        Vector3 min = box.min, max = box.max;
        float m = box.size[across] * 0.03f;                     // keep the inner faces of the side posts
        min[across] += m; max[across] -= m;
        float hgt = box.size[up];
        bool upPositive = upL[up] > 0f;
        // keep the sill / step at the bottom and the underside of the lintel at the top
        if (upPositive) { min[up] += hgt * 0.08f; max[up] -= hgt * 0.04f; } else { max[up] -= hgt * 0.08f; min[up] += hgt * 0.04f; }
        min[depth] = float.MinValue; max[depth] = float.MaxValue; // anything in the doorway, however far in front or behind

        Mesh clean = null;
        int cut = 0;
        bool ok = TempleGateDoorFix.WithReadable(original, src =>
        {
            clean = Object.Instantiate(src);
            clean.name = "Ruins_DoubleDoor_Gate_Frame (clean)";
            var v = src.vertices;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                var keep = new System.Collections.Generic.List<int>(tris.Length);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    Vector3 c = (v[tris[i]] + v[tris[i + 1]] + v[tris[i + 2]]) / 3f;
                    bool inDoorway = c.x > min.x && c.x < max.x && c.y > min.y && c.y < max.y && c.z > min.z && c.z < max.z;
                    if (inDoorway) { cut++; continue; }
                    keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                }
                clean.SetTriangles(keep, s);
            }
            clean.RecalculateBounds();
        });
        removed = cut;
        if (!ok || clean == null) return null;

        if (!AssetDatabase.IsValidFolder("Assets/Temple_Assets/Doors")) AssetDatabase.CreateFolder("Assets/Temple_Assets", "Doors");
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(CleanFramePath);
        if (existing != null && existing != original) { EditorUtility.CopySerialized(clean, existing); Object.DestroyImmediate(clean); clean = existing; }
        else if (existing == null) AssetDatabase.CreateAsset(clean, CleanFramePath);
        else { EditorUtility.CopySerialized(clean, existing); Object.DestroyImmediate(clean); clean = existing; }
        EditorUtility.SetDirty(clean);
        AssetDatabase.SaveAssets();
        return clean;
    }

    // same mesh asset (survives the model being reimported)
    static bool Same(Mesh a, Mesh b)
    {
        if (a == null || b == null) return false;
        if (a == b) return true;
        return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(a, out string ga, out long la) &&
               AssetDatabase.TryGetGUIDAndLocalFileIdentifier(b, out string gb, out long lb) && ga == gb && la == lb;
    }

    static string Setup(string path, bool stayOpen)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return "prefab not found (" + path + ")";
        // (before opening the prefab: reading the model reimports it)
        Mesh oldFrame = null, cleanFrame = null;
        int removed = 0;
        if (!stayOpen && AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<TempleDoubleDoor>(true) == null)
            cleanFrame = CleanFrame(path, out oldFrame, out removed);
        var root = PrefabUtility.LoadPrefabContents(path);
        string result;
        try
        {
            var opener = root.GetComponent<TempleGateOpener>();
            bool isNew = opener == null;
            if (isNew) opener = root.AddComponent<TempleGateOpener>();
            opener.door = root.GetComponentInChildren<TempleDoubleDoor>(true);
            if (opener.door == null)
            {
                if (opener.leftLeaf == null) opener.leftLeaf = Find(root.transform, "Door_L", "Door_Left");
                if (opener.rightLeaf == null) opener.rightLeaf = Find(root.transform, "Door_R", "Door_Right");
            }
            if (isNew) opener.stayOpen = stayOpen;
            UnmarkLeaves(opener);
            if (opener.door == null) { FixLeafCollider(root, opener.leftLeaf); FixLeafCollider(root, opener.rightLeaf); }
            string frameNote = "";
            if (cleanFrame != null && oldFrame != null)
            {
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                    if (Same(mf.sharedMesh, oldFrame) || mf.sharedMesh == cleanFrame) mf.sharedMesh = cleanFrame;
                foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true))
                    if (Same(mc.sharedMesh, oldFrame) || mc.sharedMesh == cleanFrame) { mc.sharedMesh = null; mc.sharedMesh = cleanFrame; }
                frameNote = removed > 0 ? $", removed {removed} stray faces from the doorway" : ", doorway already clear";
            }

            bool ok = opener.door != null || (opener.leftLeaf != null && opener.rightLeaf != null);
            result = !ok ? "couldn't find its door leaves (set Left Leaf / Right Leaf on its Temple Gate Opener)"
                   : (isNew ? "added" : "updated") + (opener.stayOpen ? ", stays open" : ", closes when you walk away") + frameNote;
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        return result;
    }

    static Transform Find(Transform root, params string[] names)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            foreach (var n in names)
                if (string.Equals(t.name, n, System.StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    // A leaf's collider must be on the leaf itself so it swings with it: a copy of the leaf's shape on another object
    // (like the gate's root) would stay behind as an invisible wall, so that one is switched off.
    static void FixLeafCollider(GameObject root, Transform leaf)
    {
        if (leaf == null) return;
        var mf = leaf.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;
        foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true))
            if (mc.sharedMesh == mf.sharedMesh && mc.transform != leaf) mc.enabled = false;
        var own = leaf.GetComponent<MeshCollider>();
        if (own == null) own = leaf.gameObject.AddComponent<MeshCollider>();
        own.sharedMesh = mf.sharedMesh;
        own.enabled = true;
    }

    // Takes the moving parts off Batching Static. Returns true if anything changed.
    static bool UnmarkLeaves(TempleGateOpener o)
    {
        bool changed = false;
        void Unmark(Transform t)
        {
            if (t == null) return;
            foreach (var c in t.GetComponentsInChildren<Transform>(true))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(c.gameObject);
                if ((flags & StaticEditorFlags.BatchingStatic) == 0) continue;
                GameObjectUtility.SetStaticEditorFlags(c.gameObject, flags & ~StaticEditorFlags.BatchingStatic);
                changed = true;
            }
        }
        if (o.door != null) { Unmark(o.door.leftDoor); Unmark(o.door.rightDoor); }
        Unmark(o.leftLeaf); Unmark(o.rightLeaf);
        return changed;
    }
}
