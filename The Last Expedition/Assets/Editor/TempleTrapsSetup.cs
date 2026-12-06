using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Temple > Traps > Create Temple Traps
/// Builds the temple trap prefabs (Assets/Temple_Assets/Traps) out of the trap pack's demo scene and puts one of each
/// in the open scene under "Temple Traps (test)" at the Scene view's centre:
///   Trap_SpinningLog    - spinning spiked log travelling along a path       (25% damage + push)
///   Trap_SpikedPillar   - spinning stack of spiked slabs travelling a path  (25% damage + push)
///   Trap_SwingingHammer - hammer swinging on a chain                        (30% damage + push)
///   Trap_SpikedBall     - spiked ball swinging on a chain                   (30% damage + push)
///   Trap_SpikePit       - floor full of spikes, instant death
/// Safe to run again: the prefabs are rebuilt (copies already in scenes update).
/// </summary>
public static class TempleTrapsSetup
{
    const string FbxPath = "Assets/3d-mesh/temple/booby traps/obstacles/scenes/obstacles.fbx";
    const string MatPath = "Assets/3d-mesh/temple/booby traps/M_BoobyTraps.mat";
    const string PrefabDir = "Assets/Temple_Assets/Traps";

    [MenuItem("Tools/Temple/Traps/Create Temple Traps")]
    public static void CreateAll()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (model == null) { Debug.LogError("TempleTrapsSetup: can't load " + FbxPath); return; }
        if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/Temple_Assets", "Traps");

        var made = new List<GameObject>
        {
            Build(model, "cylinder_low", "Trap_SpinningLog", SpinningLog),
            Build(model, "pillow_low", "Trap_SpikedPillar", SpikedPillar),
            Build(model, "hammer_swing_low", "Trap_SwingingHammer",
                  (src, name) => Swing(src, name, new[] { "hammer_swing_low" }, TempleSwingTrap.Axis.X, 2.4f, 0f)),
            Build(model, "sphere_low", "Trap_SpikedBall",
                  (src, name) => Swing(src, name, new[] { "sphere_low", "sphere_hang_low" }, TempleSwingTrap.Axis.X, 2.8f, 0.25f)),
            Build(model, "floor_cone_low", "Trap_SpikePit", SpikePit),
        };
        made.RemoveAll(p => p == null);
        AssetDatabase.SaveAssets();
        PlaceInScene(made);
        Debug.Log($"TempleTrapsSetup: {made.Count} trap prefabs in {PrefabDir}, one of each placed under 'Temple Traps (test)'.");
    }

    // Copies one group out of the FBX's demo scene, builds the trap from it, saves it as a prefab.
    static GameObject Build(GameObject model, string group, string prefabName, System.Func<Transform, string, GameObject> build)
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        GameObject root = null;
        try
        {
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Transform demo = FindDeep(inst.transform, "demo_scene");
            Transform src = demo != null ? FindChild(demo, group) : null;
            if (src == null) src = FindDeep(inst.transform, group);
            if (src == null) { Debug.LogWarning($"TempleTrapsSetup: '{group}' not found in {FbxPath}; skipped {prefabName}."); return null; }
            src.SetParent(null, true);
            src.name = "Model";

            root = build(src, prefabName);
            if (root == null) return null;
            root.transform.position = Vector3.zero;
            if (root.TryGetComponent(out TempleSpikePit pit)) { pit.Rebuild(); pit.Clear(); } // sizes the kill zone; spikes are generated, not saved
            if (src != null && src.parent == null) Object.DestroyImmediate(src.gameObject);
            return PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{prefabName}.prefab");
        }
        finally
        {
            if (root != null) Object.DestroyImmediate(root);
            if (inst != null) Object.DestroyImmediate(inst);
        }
    }

    // ---------------------------------------------------------------- spinning traps

    static GameObject SpinningLog(Transform src, string name)
    {
        // the spiked log is the biggest part; the caps and axle rods move along with it but don't spin
        Transform log = src.GetComponentsInChildren<MeshRenderer>(true)
                           .OrderByDescending(r => r.name == "cylinder_low" ? 1 : 0)
                           .ThenByDescending(r => Volume(r.bounds)).Select(r => r.transform).FirstOrDefault();
        if (log == null) return null;
        var root = SpinningBase(src, name, out var trap, out var mover);
        var spinner = Child(mover, "Spinner", Vector3.zero);
        spinner.position = log.GetComponent<Renderer>().bounds.center;
        log.SetParent(spinner, true);
        AddColliders(spinner, true);
        AddColliders(src, false);
        trap.spinner = spinner;
        return root;
    }

    static GameObject SpikedPillar(Transform src, string name)
    {
        var root = SpinningBase(src, name, out var trap, out var mover);
        var spinner = Child(mover, "Spinner", Vector3.zero);
        spinner.position = BoundsOf(src.gameObject).center;
        src.SetParent(spinner, true);
        AddColliders(spinner, true);
        trap.spinner = spinner;
        return root;
    }

    // Root (bottom centre) > Path (Point 1, Point 2) + Mover (Rigidbody, damage) > Model
    static GameObject SpinningBase(Transform src, string name, out TempleSpinningTrap trap, out Transform mover)
    {
        Bounds b = BoundsOf(src.gameObject);
        var root = new GameObject(name);
        root.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
        trap = root.AddComponent<TempleSpinningTrap>();
        var path = Child(root.transform, "Path", Vector3.zero);
        Child(path, "Point 1", Vector3.zero);
        Child(path, "Point 2", new Vector3(0f, 0f, 4f));
        mover = Child(root.transform, "Mover", Vector3.zero);
        src.SetParent(mover, true);
        Dangerous(mover.gameObject, 25f);
        trap.pathRoot = path;
        trap.mover = mover;
        return root;
    }

    // ---------------------------------------------------------------- swinging traps

    // Root (hinge) > Mount (still) + Arm (Rigidbody, damage) > Link 1..n + Weight
    static GameObject Swing(Transform src, string name, string[] weightPrefixes, TempleSwingTrap.Axis axis, float period, float phase)
    {
        bool IsWeight(string n) => weightPrefixes.Any(n.StartsWith);
        bool IsLink(string n) => n.StartsWith("chain_low");
        var all = src.GetComponentsInChildren<Transform>(true);
        Transform mount = all.FirstOrDefault(t => t.name.StartsWith("sphere_ceiling_hang_low"));
        var links = all.Where(t => IsLink(t.name) && (t.parent == null || !IsLink(t.parent.name)) && t.GetComponentInChildren<Renderer>(true) != null)
                       .OrderByDescending(t => BoundsOf(t.gameObject).center.y).ToList();
        var weights = all.Where(t => IsWeight(t.name) && (t.parent == null || !IsWeight(t.parent.name))).ToList();
        if (weights.Count == 0) { Debug.LogWarning($"TempleTrapsSetup: no weight found for {name}."); return null; }

        Vector3 hinge;
        if (mount != null) hinge = BoundsOf(mount.gameObject).center;
        else { Bounds sb = BoundsOf(src.gameObject); hinge = new Vector3(sb.center.x, sb.max.y, sb.center.z); }

        var root = new GameObject(name);
        root.transform.position = hinge;
        var trap = root.AddComponent<TempleSwingTrap>();
        src.SetParent(root.transform, true);
        if (mount != null) { mount.SetParent(root.transform, true); mount.name = "Mount"; }

        var arm = Child(root.transform, "Arm", Vector3.zero);
        var wrappers = new List<Transform>();
        for (int i = 0; i < links.Count; i++)
        {
            // each link sits in an upright holder, so Chain Thickness widens it around the chain's length
            var holder = Child(arm, "Link " + (i + 1), Vector3.zero);
            holder.position = BoundsOf(links[i].gameObject).center;
            links[i].SetParent(holder, true);
            wrappers.Add(holder);
        }
        var weight = Child(arm, "Weight", Vector3.zero);
        Bounds wb = BoundsOf(weights[0].gameObject);
        foreach (var w in weights) wb.Encapsulate(BoundsOf(w.gameObject));
        weight.position = wb.center;
        foreach (var w in weights) w.SetParent(weight, true);
        AddColliders(weight, true);
        Dangerous(arm.gameObject, 30f);

        if (src.GetComponentInChildren<Renderer>(true) == null) Object.DestroyImmediate(src.gameObject);

        trap.arm = arm;
        trap.weight = weight;
        trap.chainLinks = wrappers.ToArray();
        trap.swingAxis = axis;
        trap.period = period;
        trap.phase = phase;
        trap.CaptureChain();
        trap.chainLength = Mathf.Round(trap.ModelledChainLength * 100f) / 100f;
        return root;
    }

    // ---------------------------------------------------------------- spike pit

    static GameObject SpikePit(Transform src, string name)
    {
        var rs = src.GetComponentsInChildren<MeshRenderer>(true);
        var cones = rs.Where(r => r.name.StartsWith("floor_cone") && !r.name.Contains("base")).ToList();
        var plate = rs.FirstOrDefault(r => r.name.Contains("base"));
        if (cones.Count == 0) { Debug.LogWarning("TempleTrapsSetup: no floor cones found."); return null; }

        var root = new GameObject(name);
        var pit = root.AddComponent<TempleSpikePit>();
        Transform c0 = cones[0].transform;
        pit.spikeMeshes = cones.Select(r => r.GetComponent<MeshFilter>().sharedMesh).Where(m => m != null).Distinct().ToArray();
        pit.baseMesh = plate != null ? plate.GetComponent<MeshFilter>().sharedMesh : null;
        pit.material = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (pit.material == null) pit.material = cones[0].sharedMaterial;
        pit.meshScale = c0.lossyScale.x;
        pit.meshRotation = c0.rotation.eulerAngles;
        var hit = root.GetComponent<TempleTrapHit>();
        hit.instantKill = true;
        hit.knockback = 0f;
        hit.knockUp = 0f;
        return root;
    }

    // ---------------------------------------------------------------- test copies in the scene

    static void PlaceInScene(List<GameObject> prefabs)
    {
        if (prefabs.Count == 0) return;
        Vector3 at = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        var parent = new GameObject("Temple Traps (test)");
        Undo.RegisterCreatedObjectUndo(parent, "Create Temple Traps");
        parent.transform.position = at;
        float x = 0f;
        foreach (var prefab in prefabs)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
            inst.transform.localPosition = new Vector3(x, 0f, 0f);
            if (inst.GetComponent<TempleSwingTrap>() != null)
            {
                // hang it so the weight passes just above the floor
                Bounds b = BoundsOf(inst);
                inst.transform.position += Vector3.up * (at.y + 0.3f - b.min.y);
            }
            x += inst.GetComponent<TempleSpikePit>() != null ? 6f : 4f;
        }
        Selection.activeGameObject = parent;
    }

    // ---------------------------------------------------------------- helpers

    static void Dangerous(GameObject go, float damagePercent)
    {
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        var hit = go.AddComponent<TempleTrapHit>();
        hit.damagePercent = damagePercent;
    }

    static void AddColliders(Transform t, bool trigger)
    {
        foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.GetComponent<Collider>() != null || !r.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
            var c = r.gameObject.AddComponent<MeshCollider>();
            c.sharedMesh = mf.sharedMesh;
            c.convex = true;      // moving parts and triggers must be convex
            c.isTrigger = trigger;
        }
    }

    static Transform Child(Transform parent, string name, Vector3 localPos)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    static float Volume(Bounds b) => b.size.x * b.size.y * b.size.z;

    static Bounds BoundsOf(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Transform FindChild(Transform parent, string name)
    {
        foreach (Transform c in parent) if (c.name == name) return c;
        foreach (Transform c in parent) if (c.name.StartsWith(name)) return c;
        return null;
    }

    static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            Transform f = FindDeep(c, name);
            if (f != null) return f;
        }
        return null;
    }
}

/// <summary>Spinning trap Inspector: "Add Path Point" button, and drag handles for every path point in the Scene view.</summary>
[CustomEditor(typeof(TempleSpinningTrap))]
public class TempleSpinningTrapEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var trap = (TempleSpinningTrap)target;
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("The trap travels through the Path's child points in order. Drag the orange handles in the Scene view, " +
                                "or move / duplicate / reorder the points in the Hierarchy.", MessageType.Info);
        using (new EditorGUI.DisabledScope(trap.pathRoot == null))
        {
            if (GUILayout.Button("Add Path Point")) AddPoint(trap);
            if (GUILayout.Button("Remove Last Point") && trap.pathRoot.childCount > 1)
                Undo.DestroyObjectImmediate(trap.pathRoot.GetChild(trap.pathRoot.childCount - 1).gameObject);
        }
        if (trap.pathRoot == null && GUILayout.Button("Create Path"))
        {
            var path = new GameObject("Path").transform;
            Undo.RegisterCreatedObjectUndo(path.gameObject, "Create Path");
            path.SetParent(trap.transform, false);
            Undo.RecordObject(trap, "Create Path");
            trap.pathRoot = path;
            AddPoint(trap);
            AddPoint(trap);
        }
    }

    static void AddPoint(TempleSpinningTrap trap)
    {
        Transform path = trap.pathRoot;
        int n = path.childCount;
        Vector3 pos = Vector3.zero;
        if (n == 1) pos = path.GetChild(0).localPosition + new Vector3(0f, 0f, 2f);
        else if (n >= 2)
        {
            Vector3 last = path.GetChild(n - 1).localPosition, prev = path.GetChild(n - 2).localPosition;
            Vector3 d = last - prev;
            pos = last + (d.sqrMagnitude > 1e-4f ? d.normalized * 2f : new Vector3(0f, 0f, 2f));
        }
        var p = new GameObject("Point " + (n + 1)).transform;
        Undo.RegisterCreatedObjectUndo(p.gameObject, "Add Path Point");
        p.SetParent(path, false);
        p.localPosition = pos;
    }

    void OnSceneGUI()
    {
        var trap = (TempleSpinningTrap)target;
        if (trap.pathRoot == null) return;
        Handles.color = new Color(1f, 0.45f, 0.1f);
        foreach (Transform p in trap.pathRoot)
        {
            Handles.Label(p.position + Vector3.up * 0.4f, p.name);
            EditorGUI.BeginChangeCheck();
            Vector3 np = Handles.PositionHandle(p.position, Tools.pivotRotation == PivotRotation.Local ? p.rotation : Quaternion.identity);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(p, "Move Path Point");
                p.position = np;
            }
        }
    }
}
