using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Temple circular wall:
///  - Tools > Temple > Create Circular Wall (select a round floor first to fit the wall around its edge).
///  - GameObject > 3D Object > Temple Circular Wall.
///  - Inspector: "Add Opening" button. Scene view: drag the round handles to slide openings around the ring.
/// </summary>
[CustomEditor(typeof(TempleCircularWall))]
public class TempleCircularWallEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var w = (TempleCircularWall)target;
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Drag the round handles in the Scene view to move openings around the ring.", MessageType.Info);
        if (GUILayout.Button("Add Opening (facing the Scene camera)"))
        {
            Undo.RecordObject(w, "Add Opening");
            w.openings.Add(new TempleCircularWall.Opening(AngleFacingCamera(w), 2.4f, 3.2f));
            w.MarkDirty();
            EditorUtility.SetDirty(w);
        }
        if (GUILayout.Button("Add Doors + Levers To All Openings"))
            AddDoors(w);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Carved double door (the Ruins gate door, curved to fit)", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            doubleDoorOpening = EditorGUILayout.IntSlider("Opening (element)", doubleDoorOpening, 0, Mathf.Max(0, w.openings.Count - 1));
            using (new EditorGUI.DisabledScope(w.openings.Count == 0))
                if (GUILayout.Button("Add Double Door", GUILayout.Width(120))) AddDoubleDoor(w, doubleDoorOpening);
        }
    }

    static int doubleDoorOpening = 1;

    static void AddDoubleDoor(TempleCircularWall w, int index)
    {
        if (System.Array.Exists(w.GetComponentsInChildren<TempleRingDoubleDoor>(true), d => d.openingIndex == index))
        {
            EditorUtility.DisplayDialog("Double door", $"Opening {index} already has a double door.", "OK");
            return;
        }
        var panel = TempleGateDoorFix.PanelAsset();
        if (panel == null)
        {
            EditorUtility.DisplayDialog("Double door", "Couldn't get the carved door from Ruins_Gate_Unity. Run Tools > Temple > " +
                                                       "Fix Ruins Gate Door first.", "OK");
            return;
        }
        var go = new GameObject($"Double Door (opening {index})");
        Undo.RegisterCreatedObjectUndo(go, "Add Double Door");
        go.transform.SetParent(w.transform, false);
        var door = go.AddComponent<TempleRingDoubleDoor>();
        door.openingIndex = index;
        door.carvedPanel = panel;
        door.doorMaterial = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(TempleGateDoorFix.DoorMaterialGuid));
        door.Rebuild();
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(w.gameObject.scene);
    }

    // ---------------------------------------------------------------- doors and levers
    const string IronPath = "Assets/Temple_Assets/Materials/Temple_Lever_Iron.mat";
    const string StoneGuid = "5125f07b37c4b6847beef4c265302373"; // Ruins_Block_01 texture_diffuse.mat

    [MenuItem("Tools/Temple/Add Doors + Levers To Selected Wall")]
    static void AddDoorsMenu()
    {
        var w = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<TempleCircularWall>() : null;
        if (w == null) { EditorUtility.DisplayDialog("Temple doors", "Select a Temple Circular Wall first.", "OK"); return; }
        AddDoors(w);
    }

    [MenuItem("Tools/Temple/Add Inside Lever To Selected Door")]
    static void AddInsideLeverMenu()
    {
        var d = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<TempleRingDoor>() : null;
        if (d == null)
        {
            var l = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<TempleLever>() : null;
            if (l != null) d = l.door;
        }
        if (d == null) { EditorUtility.DisplayDialog("Temple doors", "Select a door (or its lever) first.", "OK"); return; }
        Selection.activeGameObject = AddLever(d, TempleLever.Side.Inside).gameObject;
    }

    // One door + one outside lever for every opening that doesn't have a door yet.
    static void AddDoors(TempleCircularWall w)
    {
        var existing = w.GetComponentsInChildren<TempleRingDoor>(true);
        int added = 0;
        Undo.SetCurrentGroupName("Add Temple Doors");
        for (int i = 0; i < w.openings.Count; i++)
        {
            if (System.Array.Exists(existing, d => d.openingIndex == i)) continue;
            var go = new GameObject($"Door {i + 1}");
            Undo.RegisterCreatedObjectUndo(go, "Add Temple Door");
            go.transform.SetParent(w.transform, false);
            var door = go.AddComponent<TempleRingDoor>();
            door.openingIndex = i;
            door.Rebuild();
            AddLever(door, TempleLever.Side.Outside);
            added++;
        }
        EditorSceneManager.MarkSceneDirty(w.gameObject.scene);
        Debug.Log(added > 0
            ? $"[Temple] Added {added} door(s) with a lever each to \"{w.name}\". Press F on a lever in Play mode to open its door."
            : $"[Temple] Every opening of \"{w.name}\" already has a door.");
    }

    static TempleLever AddLever(TempleRingDoor door, TempleLever.Side side)
    {
        var go = new GameObject($"{door.name} Lever ({side})");
        Undo.RegisterCreatedObjectUndo(go, "Add Temple Lever");
        go.transform.SetParent(door.transform.parent, false);
        go.transform.SetSiblingIndex(door.transform.GetSiblingIndex() + 1);
        var lever = go.AddComponent<TempleLever>();
        lever.door = door;
        lever.side = side;
        lever.BuildParts(AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(StoneGuid)), IronMaterial());
        lever.Place();
        EditorSceneManager.MarkSceneDirty(go.scene);
        return lever;
    }

    static Material IronMaterial()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(IronPath);
        if (m != null) return m;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) return null;
        m = new Material(shader) { name = "Temple_Lever_Iron" };
        var col = new Color(0.20f, 0.18f, 0.16f);
        m.SetColor("_BaseColor", col);
        m.SetColor("_Color", col);
        m.SetFloat("_Metallic", 0.75f);
        m.SetFloat("_Smoothness", 0.35f);
        if (!AssetDatabase.IsValidFolder("Assets/Temple_Assets/Materials"))
            AssetDatabase.CreateFolder("Assets/Temple_Assets", "Materials");
        AssetDatabase.CreateAsset(m, IronPath);
        AssetDatabase.SaveAssets();
        return m;
    }

    void OnSceneGUI()
    {
        var w = (TempleCircularWall)target;
        Transform t = w.transform;
        for (int i = 0; i < w.openings.Count; i++)
        {
            var o = w.openings[i];
            if (o == null) continue;
            float y = Mathf.Min(o.height, w.height) * 0.5f;
            Vector3 pos = t.TransformPoint(w.PointAt(o.angle, y));
            float size = HandleUtility.GetHandleSize(pos) * 0.2f;
            Handles.color = new Color(1f, 0.75f, 0.2f);
            Handles.Label(pos + Vector3.up * size * 2f, $"Opening {i + 1}");
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.FreeMoveHandle(pos, size, Vector3.zero, Handles.SphereHandleCap);
            if (EditorGUI.EndChangeCheck())
            {
                Vector3 local = t.InverseTransformPoint(moved);
                Undo.RecordObject(w, "Move Opening");
                o.angle = Mathf.Round(Mathf.Atan2(local.z, local.x) * Mathf.Rad2Deg * 2f) / 2f; // half-degree steps
                w.MarkDirty();
                EditorUtility.SetDirty(w);
            }
        }
    }

    static float AngleFacingCamera(TempleCircularWall w)
    {
        var view = SceneView.lastActiveSceneView;
        if (view == null) return 0f;
        Vector3 local = w.transform.InverseTransformPoint(view.camera.transform.position);
        return Mathf.Atan2(local.z, local.x) * Mathf.Rad2Deg;
    }

    // ---------------------------------------------------------------- creating
    [MenuItem("Tools/Temple/Create Circular Wall")]
    static void CreateFromTools() => Create(null);

    [MenuItem("GameObject/3D Object/Temple Circular Wall", false, 12)]
    static void CreateFromGameObjectMenu(MenuCommand cmd) => Create(cmd.context as GameObject);

    static void Create(GameObject parent)
    {
        var go = new GameObject("Temple_Circular_Wall");
        var wall = go.AddComponent<TempleCircularWall>();
        GameObject floor = Selection.activeGameObject;
        Renderer[] rs = floor != null ? floor.GetComponentsInChildren<Renderer>() : new Renderer[0];

        if (rs.Length > 0)
        {
            // Fit around the selected floor: centred on it, outside face on its edge, standing on its top.
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            float R = Mathf.Min(b.extents.x, b.extents.z);
            wall.radius = Mathf.Max(1f, R - wall.thickness);
            float y = b.max.y;
            Vector3 probe = new Vector3(b.center.x + R - wall.thickness * 0.5f, b.max.y + 5f, b.center.z);
            foreach (var hit in Physics.RaycastAll(probe, Vector3.down, b.size.y + 10f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.transform.IsChildOf(floor.transform)) { y = hit.point.y; break; }
            go.transform.position = new Vector3(b.center.x, y, b.center.z);
            go.name = "Temple_Circular_Wall (" + floor.name + ")";
        }
        else
        {
            go.transform.position = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            if (parent != null) GameObjectUtility.SetParentAndAlign(go, parent);
        }

        wall.Rebuild();
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
        Undo.RegisterCreatedObjectUndo(go, "Create Temple Circular Wall");
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
    }
}
