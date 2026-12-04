using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Creates a <see cref="TempleStairs"/> object.
///  - GameObject > 3D Object > Temple Stairs      : at the Scene view's focus point.
///  - Tools > Temple > Create Stairs Near Temple  : next to the "Temple" object.
/// The first time this script compiles with a scene containing "Temple" open, it does the second one automatically.
/// The stairs pick the temple materials (Ruins_Floor_Tile + Ruins_Block_01) by themselves.
/// </summary>
[InitializeOnLoad]
public static class TempleStairsCreator
{
    const string AutoKey = "TheLastExpedition.TempleStairs.AutoCreated";

    static TempleStairsCreator()
    {
        EditorApplication.delayCall += AutoCreateOnce;
    }

    const string RoofAutoKey = "TheLastExpedition.TempleStairs.RoofAutoAdded";

    const string SpiralAutoKey = "TheLastExpedition.TempleSpiralStairs.AutoCreated";

    static void AutoCreateOnce()
    {
        AutoAddRoofOnce();
        AutoCreateSpiralOnce();
        if (EditorPrefs.GetBool(AutoKey, false) || Application.isPlaying) return;
        if (GameObject.Find("Temple") == null) return; // try again next time scripts reload
        EditorPrefs.SetBool(AutoKey, true);
        if (Object.FindAnyObjectByType<TempleStairs>() != null) return;
        CreateNearTemple();
    }

    // Once: give the existing stairs in the open scene a roof.
    static void AutoAddRoofOnce()
    {
        if (EditorPrefs.GetBool(RoofAutoKey, false) || Application.isPlaying) return;
        var stairs = Object.FindObjectsByType<TempleStairs>();
        if (stairs.Length == 0) return; // try again next time scripts reload
        EditorPrefs.SetBool(RoofAutoKey, true);
        foreach (var s in stairs)
            if (s.GetComponentInChildren<TempleStairsRoof>(true) == null) AddRoof(s);
    }

    [MenuItem("Tools/Temple/Add Roof To Selected Stairs")]
    static void AddRoofToSelection()
    {
        var s = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<TempleStairs>() : null;
        if (s == null) { EditorUtility.DisplayDialog("Temple Stairs", "Select a Temple Stairs object first.", "OK"); return; }
        var existing = s.GetComponentInChildren<TempleStairsRoof>(true);
        if (existing != null) { Selection.activeGameObject = existing.gameObject; return; }
        AddRoof(s);
    }

    static void AddRoof(TempleStairs s)
    {
        var go = new GameObject("Roof");
        Undo.RegisterCreatedObjectUndo(go, "Add Temple Stairs Roof");
        go.transform.SetParent(s.transform, false); // local zero: lines up with the stairs
        go.AddComponent<TempleStairsRoof>().Rebuild();
        GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(s.gameObject));
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        Debug.Log($"[Temple] Added a roof to \"{s.name}\". Select \"Roof\" to change headroom, steps per section, pillar size etc.");
    }

    [MenuItem("Tools/Temple/Create Stairs Near Temple")]
    public static void CreateNearTemple()
    {
        GameObject temple = GameObject.Find("Temple");
        if (temple == null)
        {
            EditorUtility.DisplayDialog("Temple Stairs", "No object called \"Temple\" in the open scene.", "OK");
            return;
        }

        // Put the stairs just beside the temple's pieces, on the ground.
        Bounds b = new Bounds(temple.transform.position, Vector3.zero);
        foreach (Renderer r in temple.GetComponentsInChildren<Renderer>())
            b.Encapsulate(r.bounds);
        Vector3 pos = new Vector3(b.max.x + 4f, b.min.y, b.center.z);
        if (Physics.Raycast(pos + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
            pos.y = hit.point.y;

        GameObject go = Create(pos, Quaternion.Euler(0f, -90f, 0f)); // climbs towards the temple (-X)
        Debug.Log($"[Temple] Created \"{go.name}\" next to Temple at {pos}. Select it and change Step Count / Total Height etc. in the Inspector.");
    }

    // ---------------------------------------------------------------- spiral stairs
    static void AutoCreateSpiralOnce()
    {
        if (EditorPrefs.GetBool(SpiralAutoKey, false) || Application.isPlaying) return;
        if (GameObject.Find("Temple") == null) return; // try again next time scripts reload
        EditorPrefs.SetBool(SpiralAutoKey, true);
        if (Object.FindAnyObjectByType<TempleSpiralStairs>() != null) return;
        CreateSpiralNearTemple();
    }

    [MenuItem("Tools/Temple/Create Spiral Stairs Near Temple")]
    public static void CreateSpiralNearTemple()
    {
        GameObject temple = GameObject.Find("Temple");
        if (temple == null)
        {
            EditorUtility.DisplayDialog("Temple Stairs", "No object called \"Temple\" in the open scene.", "OK");
            return;
        }

        // On the opposite side of the temple from the straight stairs, on the ground.
        Bounds b = new Bounds(temple.transform.position, Vector3.zero);
        foreach (Renderer r in temple.GetComponentsInChildren<Renderer>())
            b.Encapsulate(r.bounds);
        const float radius = 0.45f + 1.6f + 0.3f; // default column + step + wall
        Vector3 pos = new Vector3(b.min.x - 4f - radius, b.min.y, b.center.z);
        if (Physics.Raycast(pos + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
            pos.y = hit.point.y;

        GameObject go = CreateSpiral(pos, Quaternion.identity);
        Debug.Log($"[Temple] Created \"{go.name}\" next to Temple at {pos}. Select it and change Step Count / Total Height / Steps Per Turn etc. in the Inspector.");
    }

    [MenuItem("GameObject/3D Object/Temple Spiral Stairs", false, 11)]
    static void CreateSpiralAtView(MenuCommand cmd)
    {
        Vector3 pos = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        GameObject go = CreateSpiral(pos, Quaternion.identity);
        GameObjectUtility.SetParentAndAlign(go, cmd.context as GameObject);
    }

    static GameObject CreateSpiral(Vector3 pos, Quaternion rot)
    {
        var go = new GameObject("Temple_Spiral_Stairs");
        go.transform.SetPositionAndRotation(pos, rot);
        go.AddComponent<TempleSpiralStairs>().Rebuild();
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);

        Undo.RegisterCreatedObjectUndo(go, "Create Temple Spiral Stairs");
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        return go;
    }

    [MenuItem("GameObject/3D Object/Temple Stairs", false, 10)]
    static void CreateAtView(MenuCommand cmd)
    {
        Vector3 pos = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        GameObject go = Create(pos, Quaternion.identity);
        GameObjectUtility.SetParentAndAlign(go, cmd.context as GameObject);
    }

    static GameObject Create(Vector3 pos, Quaternion rot)
    {
        var go = new GameObject("Temple_Stairs");
        go.transform.SetPositionAndRotation(pos, rot);
        var stairs = go.AddComponent<TempleStairs>();
        stairs.Rebuild();
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);

        Undo.RegisterCreatedObjectUndo(go, "Create Temple Stairs");
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        return go;
    }
}
