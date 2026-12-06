using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Panel = TempleDoorMeshes.Panel;

/// <summary>
/// Tools > Temple > Fix Ruins Gate Door
/// The gate's model_door is one flat, one-sided carved panel. This turns it into a real double door inside the
/// Ruins_Gate_Unity prefab (so every gate in every scene gets it):
///   - split along the groove down the middle of the carving into Door_Left and Door_Right, each hinged on its outer edge
///   - each leaf is solid: the carved front, a carved back and closed edges (thickness, no seeing through)
///   - a box collider on each leaf; the old flat panel's renderer and collider are switched off (not deleted)
/// The meshes are saved in Assets/Temple_Assets/Doors, together with Temple_CarvedDoorPanel (the carving on its own,
/// used by the round-wall double door). The TempleDoubleDoor component on model_door has the settings and a Rebuild button.
/// </summary>
public static class TempleGateDoorFix
{
    const string GatePrefab = "Assets/Temple_Assets/Ruins_Gate_Unity.prefab";
    const string DoorDir = "Assets/Temple_Assets/Doors";
    public const string PanelPath = DoorDir + "/Temple_CarvedDoorPanel.asset";
    public const string DoorMaterialGuid = "05ced7e602ee4f17a7ab3b559853b086";   // Ruins_Gate_Unity__Material_low

    [MenuItem("Tools/Temple/Fix Ruins Gate Door")]
    public static void FixGateDoor()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(GatePrefab) == null)
        {
            EditorUtility.DisplayDialog("Fix gate door", "Can't find " + GatePrefab, "OK");
            return;
        }
        var root = PrefabUtility.LoadPrefabContents(GatePrefab);
        try
        {
            Transform panel = FindPanel(root);
            if (panel == null) { EditorUtility.DisplayDialog("Fix gate door", "No model_door inside the gate prefab.", "OK"); return; }

            var door = panel.GetComponent<TempleDoubleDoor>();
            if (door == null) door = panel.gameObject.AddComponent<TempleDoubleDoor>();
            if (door.sourceMesh == null)
            {
                var mf = panel.GetComponent<MeshFilter>();
                door.sourceMesh = mf != null ? mf.sharedMesh : null;
            }
            if (door.sourceMesh == null) { EditorUtility.DisplayDialog("Fix gate door", "model_door has no mesh.", "OK"); return; }

            if (!Rebuild(door)) return;
            PrefabUtility.SaveAsPrefabAsset(root, GatePrefab);
            Debug.Log("TempleGateDoorFix: the gate door is now a solid double door (Door_Left / Door_Right) in every Ruins_Gate_Unity. " +
                      $"Split at {door.splitAt:0.00} (the cyan line). Settings: model_door > Temple Double Door.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static Transform FindPanel(GameObject root) =>
        root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.ToLowerInvariant() == "model_door");

    /// <summary>The carving on its own, flat and readable (for the round-wall double door). Made from the gate if missing.</summary>
    public static Mesh PanelAsset()
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(PanelPath);
        if (existing != null) return existing;
        var root = PrefabUtility.LoadPrefabContents(GatePrefab);
        try
        {
            Transform panel = FindPanel(root);
            if (panel == null) return null;
            var door = panel.GetComponent<TempleDoubleDoor>();
            var mf = panel.GetComponent<MeshFilter>();
            Mesh src = door != null && door.sourceMesh != null ? door.sourceMesh : (mf != null ? mf.sharedMesh : null);
            if (src == null || !ReadPanel(panel, src, out Panel flat, out _, out _, out _)) return null;
            return SavePanel(flat);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static Mesh SavePanel(Panel flat)
    {
        if (!AssetDatabase.IsValidFolder(DoorDir)) AssetDatabase.CreateFolder("Assets/Temple_Assets", "Doors");
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(PanelPath);
        bool isNew = mesh == null;
        mesh = TempleDoorMeshes.ToFlatMesh(flat, mesh, "Temple_CarvedDoorPanel");
        if (isNew) AssetDatabase.CreateAsset(mesh, PanelPath); else EditorUtility.SetDirty(mesh);
        return mesh;
    }

    /// <summary>Builds (or rebuilds) both leaves from door.sourceMesh with the door's settings.</summary>
    public static bool Rebuild(TempleDoubleDoor door)
    {
        Transform panel = door.transform;
        Mesh src = door.sourceMesh;
        var renderer = panel.GetComponent<MeshRenderer>();
        Material[] mats = renderer != null ? renderer.sharedMaterials : new Material[0];

        if (!ReadPanel(panel, src, out Panel flat, out Vector3 across, out Vector3 up, out Vector3 front)) return false;
        SavePanel(flat);
        var L = TempleDoorMeshes.Analyse(flat);

        float unitsPerMetre = 1f / Mathf.Max(1e-5f, panel.TransformVector(across).magnitude);
        float T = door.thickness * unitsPerMetre;
        float gap = door.gapBetweenLeaves * unitsPerMetre * 0.5f;
        if (door.autoSplit) door.splitAt = Mathf.Clamp(Mathf.InverseLerp(L.xMin, L.xMax, L.seam), 0.2f, 0.8f);
        float split = Mathf.Lerp(L.xMin, L.xMax, door.splitAt);

        // flat door space -> the panel's own space (and the hinge lines: outer edge, bottom, middle of the thickness)
        float zMid = (L.front + L.back - T) * 0.5f;
        Vector3 ToMeshSpace(Vector3 f) => across * f.x + up * f.y + front * f.z;
        Vector3 hingeL = ToMeshSpace(new Vector3(L.xMin, L.bottom, zMid));
        Vector3 hingeR = ToMeshSpace(new Vector3(L.xMax, L.bottom, zMid));
        door.seamBottom = ToMeshSpace(new Vector3(split, L.bottom, L.front));
        door.seamTop = ToMeshSpace(new Vector3(split, L.top, L.front));

        Mesh MakeLeaf(float x0, float x1, Vector3 hinge, string path)
        {
            var part = TempleDoorMeshes.Clip(flat, x0, x1, float.NegativeInfinity, float.PositiveInfinity);
            var solid = TempleDoorMeshes.Solidify(part, T, door.carvedBack);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            var m = TempleDoorMeshes.ToMesh(solid, f => ToMeshSpace(f) - hinge, (f, n) => ToMeshSpace(n), existing, System.IO.Path.GetFileNameWithoutExtension(path));
            m.hideFlags = HideFlags.None;
            if (existing == null) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            return m;
        }

        if (!AssetDatabase.IsValidFolder(DoorDir)) AssetDatabase.CreateFolder("Assets/Temple_Assets", "Doors");
        Mesh left = MakeLeaf(float.NegativeInfinity, split - gap, hingeL, $"{DoorDir}/{src.name}_Left.asset");
        Mesh right = MakeLeaf(split + gap, float.PositiveInfinity, hingeR, $"{DoorDir}/{src.name}_Right.asset");

        door.leftDoor = MakeLeafObject(panel, "Door_Left", left, mats, hingeL);
        door.rightDoor = MakeLeafObject(panel, "Door_Right", right, mats, hingeR);
        door.hingeAxis = up;
        door.widthAxis = across;
        door.frontAxis = front;

        // the old flat panel: hidden, not deleted (switch these back on to undo)
        if (renderer != null) renderer.enabled = false;
        foreach (var col in panel.GetComponents<Collider>()) col.enabled = false;

        EditorUtility.SetDirty(door);
        AssetDatabase.SaveAssets();
        return true;
    }

    // Reads the panel into flat door space: works out which way is across / up / out of the carving.
    static bool ReadPanel(Transform panel, Mesh src, out Panel flat, out Vector3 across, out Vector3 up, out Vector3 front)
    {
        Panel p = null; Vector3 a = default, u = default, f = default;
        bool ok = WithReadable(src, m =>
        {
            Bounds b = m.bounds;
            int tAxis = 0;
            for (int k = 1; k < 3; k++) if (b.size[k] < b.size[tAxis]) tAxis = k;
            int hAxis = -1; float best = -1f;
            for (int k = 0; k < 3; k++)
            {
                if (k == tAxis) continue;
                float dot = Mathf.Abs(Vector3.Dot(panel.TransformDirection(Axis(k)).normalized, Vector3.up));
                if (dot > best) { best = dot; hAxis = k; }
            }
            int wAxis = 3 - tAxis - hAxis;
            u = Axis(hAxis) * (Vector3.Dot(panel.TransformDirection(Axis(hAxis)), Vector3.up) >= 0f ? 1f : -1f);

            // the carved side is the side the panel's faces look at
            var verts = m.vertices; var tris = m.triangles;
            float s = 0f;
            for (int i = 0; i + 2 < tris.Length; i += 3)
                s += Vector3.Cross(verts[tris[i + 1]] - verts[tris[i]], verts[tris[i + 2]] - verts[tris[i]])[tAxis];
            f = Axis(tAxis) * (s >= 0f ? 1f : -1f);
            p = TempleDoorMeshes.FromMesh(m, Axis(wAxis), u, f, out a);
        });
        flat = p; across = a; up = u; front = f;
        return ok && p != null;
    }

    static Vector3 Axis(int k) => k == 0 ? Vector3.right : k == 1 ? Vector3.up : Vector3.forward;

    // Runs 'use' with a readable copy of the mesh (switches Read/Write on in the model's import settings for a moment).
    internal static bool WithReadable(Mesh mesh, Action<Mesh> use)
    {
        if (mesh.isReadable) { use(mesh); return true; }
        string path = AssetDatabase.GetAssetPath(mesh);
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null)
        {
            EditorUtility.DisplayDialog("Temple door", "Can't read the door mesh. Tick Read/Write on " + path + " and try again.", "OK");
            return false;
        }
        string name = mesh.name;
        importer.isReadable = true;
        importer.SaveAndReimport();
        try
        {
            var m = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().FirstOrDefault(x => x.name == name);
            if (m == null || !m.isReadable) { EditorUtility.DisplayDialog("Temple door", "Can't read the door mesh in " + path, "OK"); return false; }
            use(m);
            return true;
        }
        finally
        {
            importer.isReadable = false;
            importer.SaveAndReimport();
        }
    }

    static Transform MakeLeafObject(Transform panel, string name, Mesh mesh, Material[] mats, Vector3 hinge)
    {
        Transform t = panel.Find(name);
        if (t == null)
        {
            t = new GameObject(name).transform;
            t.SetParent(panel, false);
        }
        t.gameObject.layer = panel.gameObject.layer;
        t.localPosition = hinge;
        t.localRotation = Quaternion.identity;
        t.localScale = Vector3.one;
        // (not '??': a missing Unity component isn't a real null, so '??' would never add it)
        var mf = t.GetComponent<MeshFilter>();
        if (mf == null) mf = t.gameObject.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = t.GetComponent<MeshRenderer>();
        if (mr == null) mr = t.gameObject.AddComponent<MeshRenderer>();
        mr.sharedMaterials = Enumerable.Range(0, mesh.subMeshCount).Select(i => mats.Length > 0 ? mats[Mathf.Min(i, mats.Length - 1)] : null).ToArray();
        var box = t.GetComponent<BoxCollider>();
        if (box == null) box = t.gameObject.AddComponent<BoxCollider>();
        box.center = mesh.bounds.center;
        box.size = mesh.bounds.size;
        GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);   // it can swing open
        return t;
    }
}

[CustomEditor(typeof(TempleDoubleDoor))]
public class TempleDoubleDoorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var door = (TempleDoubleDoor)target;
        EditorGUILayout.Space();
        if (door.sourceMesh == null)
        {
            EditorGUILayout.HelpBox("No source mesh. Use Tools > Temple > Fix Ruins Gate Door.", MessageType.Warning);
            return;
        }
        bool inPrefab = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage() != null;
        if (!inPrefab)
            EditorGUILayout.HelpBox("The door meshes are shared by every gate. Change Thickness / Gap / Split inside the " +
                                    "Ruins_Gate_Unity prefab and rebuild there, so all gates match.", MessageType.Info);
        if (GUILayout.Button("Rebuild Door"))
        {
            Undo.RegisterFullObjectHierarchyUndo(door.gameObject, "Rebuild Door");
            if (TempleGateDoorFix.Rebuild(door)) EditorUtility.SetDirty(door.gameObject);
        }
        if (Application.isPlaying)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Open")) door.Open();
                if (GUILayout.Button("Close")) door.Close();
            }
        }
    }
}
