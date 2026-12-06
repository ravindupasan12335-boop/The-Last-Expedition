using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Hidden traps: the same traps, but they wait switched off just outside the room and only slide in and start working
/// when their pressure plate is stepped on.
///   Tools > Temple > Traps > Create Hidden Trap Set
///       Two spinning traps (log, pillar), two swinging traps (hammer, spiked ball), a lion fire wall and one pressure
///       plate that brings them all out. Also saves "Hidden_..." prefabs in Assets/Temple_Assets/Traps/Hidden.
///   Tools > Temple > Traps > Make Selected Traps Hidden
///       Adds Hidden Trap to the selected traps (and links them to a selected pressure plate, if any).
///   Tools > Temple > Traps > Link Selected Plate And Hidden Traps
/// </summary>
public static class TempleHiddenTrapSetup
{
    const string TrapDir = "Assets/Temple_Assets/Traps";
    const string HiddenDir = TrapDir + "/Hidden";

    static readonly string[] Sources =
    {
        "Trap_SpinningLog", "Trap_SpikedPillar", "Trap_SwingingHammer", "Trap_SpikedBall", "Trap_LionFireWall",
    };

    [MenuItem("Tools/Temple/Traps/Create Hidden Trap Set")]
    public static void CreateSet()
    {
        var missing = Sources.Where(s => AssetDatabase.LoadAssetAtPath<GameObject>($"{TrapDir}/{s}.prefab") == null).ToList();
        if (missing.Count > 0)
        {
            EditorUtility.DisplayDialog("Hidden traps",
                "These trap prefabs are missing:\n" + string.Join("\n", missing) +
                "\n\nRun Tools > Temple > Traps > Create Temple Traps and Create Lion Fire Trap first.", "OK");
            return;
        }
        if (!AssetDatabase.IsValidFolder(HiddenDir)) AssetDatabase.CreateFolder(TrapDir, "Hidden");

        Vector3 at = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        var group = new GameObject("Hidden Trap Set");
        Undo.RegisterCreatedObjectUndo(group, "Create Hidden Trap Set");
        group.transform.position = at;

        var plate = TempleArrowTrapSetup.NewPlate(group.transform);
        plate.name = "Pressure Plate (hidden traps)";
        plate.oneShot = true;

        for (int i = 0; i < Sources.Length; i++)
        {
            GameObject prefab = HiddenPrefab(Sources[i]);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group.transform);
            Undo.RegisterCreatedObjectUndo(go, "Create Hidden Trap Set");
            bool fire = Sources[i] == "Trap_LionFireWall";
            go.transform.localPosition = new Vector3(0f, 0f, 4f + i * 4f);
            if (fire) go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // breathes back towards the plate
            var h = go.GetComponent<TempleHiddenTrap>();
            h.revealDelay = i * 0.25f;                                               // they come out one after another
            plate.hiddenTraps.Add(h);
        }

        Selection.activeGameObject = group;
        Debug.Log("TempleHiddenTrapSetup: hidden trap set created. Move each trap to where it should work, then drag its " +
                  "yellow handle (Scene view, trap selected) to its hiding spot outside the wall. Step on the plate in Play mode.");
    }

    // A prefab variant of the trap with Hidden Trap on it (made once, then reused).
    static GameObject HiddenPrefab(string source)
    {
        string path = $"{HiddenDir}/{source.Replace("Trap_", "Hidden_")}.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;

        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{TrapDir}/{source}.prefab");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
        var h = inst.AddComponent<TempleHiddenTrap>();
        h.hiddenOffset = DefaultOffset(inst, source == "Trap_LionFireWall");
        var saved = PrefabUtility.SaveAsPrefabAsset(inst, path);
        Object.DestroyImmediate(inst);
        return saved;
    }

    // Spinning / swinging traps wait 5 m to the side; the fire wall waits right behind itself (pushed into the wall).
    static Vector3 DefaultOffset(GameObject trap, bool wall)
    {
        if (!wall) return new Vector3(-5f, 0f, 0f);
        var rends = trap.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
        if (rends.Length == 0) return new Vector3(0f, 0f, -1f);
        Bounds b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        // "front" = the way the fire blows
        var fire = trap.GetComponent<TempleFireTrap>();
        Vector3 front = fire != null && fire.mouth != null ? fire.mouth.forward : trap.transform.forward;
        front.y = 0f;
        if (front.sqrMagnitude < 1e-4f) front = trap.transform.forward;
        front.Normalize();
        float depth = Mathf.Abs(front.x) * b.size.x + Mathf.Abs(front.z) * b.size.z;
        return Quaternion.Inverse(trap.transform.rotation) * (-front * (depth + 0.1f));
    }

    [MenuItem("Tools/Temple/Traps/Make Selected Traps Hidden")]
    public static void MakeHidden()
    {
        var traps = Selection.gameObjects.Select(TrapRoot).Where(t => t != null).Distinct().ToList();
        if (traps.Count == 0)
        {
            EditorUtility.DisplayDialog("Hidden traps", "Select one or more traps (spinning, swinging or fire traps).", "OK");
            return;
        }
        var plates = Selection.gameObjects.Select(g => g.GetComponentInParent<TemplePressurePlate>()).Where(p => p != null).Distinct().ToList();
        foreach (var t in traps)
        {
            var h = t.GetComponent<TempleHiddenTrap>();
            if (h == null)
            {
                h = Undo.AddComponent<TempleHiddenTrap>(t);
                h.hiddenOffset = DefaultOffset(t, t.GetComponent<TempleFireTrap>() != null);
            }
            foreach (var p in plates)
            {
                Undo.RecordObject(p, "Link Hidden Traps");
                if (!p.hiddenTraps.Contains(h)) p.hiddenTraps.Add(h);
                EditorUtility.SetDirty(p);
            }
        }
        Debug.Log($"TempleHiddenTrapSetup: {traps.Count} trap(s) are now hidden" +
                  (plates.Count > 0 ? $" and linked to {plates.Count} plate(s)." : ". Link them to a pressure plate (Link Selected Plate And Hidden Traps)."));
    }

    [MenuItem("Tools/Temple/Traps/Link Selected Plate And Hidden Traps")]
    public static void Link()
    {
        var hidden = Selection.gameObjects.Select(g => g.GetComponentInParent<TempleHiddenTrap>()).Where(h => h != null).Distinct().ToList();
        var plates = Selection.gameObjects.Select(g => g.GetComponentInParent<TemplePressurePlate>()).Where(p => p != null).Distinct().ToList();
        if (hidden.Count == 0 || plates.Count == 0)
        {
            EditorUtility.DisplayDialog("Link", "Select at least one pressure plate and one hidden trap (Ctrl+click both).", "OK");
            return;
        }
        foreach (var p in plates)
        {
            Undo.RecordObject(p, "Link Hidden Traps");
            foreach (var h in hidden) if (!p.hiddenTraps.Contains(h)) p.hiddenTraps.Add(h);
            EditorUtility.SetDirty(p);
        }
        Debug.Log($"TempleHiddenTrapSetup: {plates.Count} plate(s) now bring out {hidden.Count} hidden trap(s).");
    }

    static GameObject TrapRoot(GameObject g)
    {
        Component c = g.GetComponentInParent<TempleSpinningTrap>();
        if (c == null) c = g.GetComponentInParent<TempleSwingTrap>();
        if (c == null) c = g.GetComponentInParent<TempleFireTrap>();
        return c != null ? c.gameObject : null;
    }
}

[CustomEditor(typeof(TempleHiddenTrap))]
[CanEditMultipleObjects]
public class TempleHiddenTrapEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var h = (TempleHiddenTrap)target;
        EditorGUILayout.Space();
        if (Application.isPlaying)
        {
            EditorGUILayout.LabelField("State", h.CurrentStage.ToString());
            using (new EditorGUI.DisabledScope(h.CurrentStage != TempleHiddenTrap.Stage.Hidden))
                if (GUILayout.Button("Bring It Out Now (test)")) h.Reveal();
        }
        else
        {
            EditorGUILayout.HelpBox("Place the trap where it should WORK. The yellow box in the Scene view is where it hides " +
                                    "until its pressure plate is stepped on: drag the yellow handle to move it.", MessageType.Info);
            if (FindPlates(h) == 0)
                EditorGUILayout.HelpBox("No pressure plate brings this trap out yet: it will stay hidden. Select a plate and this " +
                                        "trap, then Tools > Temple > Traps > Link Selected Plate And Hidden Traps.", MessageType.Warning);
        }
    }

    static int FindPlates(TempleHiddenTrap h)
    {
        int n = 0;
        foreach (var p in Object.FindObjectsByType<TemplePressurePlate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (p.hiddenTraps.Contains(h)) n++;
        return n;
    }

    void OnSceneGUI()
    {
        if (Application.isPlaying) return;
        var h = (TempleHiddenTrap)target;
        Vector3 home = h.transform.position, hidden = h.HiddenWorldPosition(home);
        Handles.color = new Color(1f, 0.85f, 0.2f);
        Handles.Label(hidden + Vector3.up * 0.3f, "Hiding spot");
        EditorGUI.BeginChangeCheck();
        Vector3 moved = Handles.PositionHandle(hidden, Tools.pivotRotation == PivotRotation.Local ? h.transform.rotation : Quaternion.identity);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(h, "Move Hiding Spot");
            h.SetHiddenWorldPosition(home, moved);
            EditorUtility.SetDirty(h);
        }
    }
}
