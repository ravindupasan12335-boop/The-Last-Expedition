using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Temple > Create Square Room (Same Size As Round)
/// Makes "Temple_Square_Room" with a square floor, a square wall with two openings and a square roof, the exact size of
/// the round floor / wall / roof in the open scene (if there are none, the round set's sizes are used: 45.6 m across,
/// wall 9 m high and 0.8 m thick). The heights between the three pieces are copied from the round set too.
/// It's put at the Scene view's focus point: move the parent to place the whole room.
/// Also: the square wall's Inspector has "Add Opening", and the Scene view has handles to slide openings along a side.
/// </summary>
public static class TempleSquareRoomCreator
{
    [MenuItem("Tools/Temple/Create Square Room (Same Size As Round)")]
    static void Create()
    {
        var roundFloor = Object.FindAnyObjectByType<TempleRoundFloor>();
        var roundWall = Object.FindAnyObjectByType<TempleCircularWall>();
        var roundRoof = Object.FindAnyObjectByType<TempleRoundRoof>();

        // sizes: the round set's outside diameter
        float size = 45.6f, height = 9f, thickness = 0.8f;
        if (roundWall != null) { size = 2f * (roundWall.radius + roundWall.thickness); height = roundWall.height; thickness = roundWall.thickness; }
        else if (roundFloor != null) size = 2f * roundFloor.radius;
        else if (roundRoof != null) size = 2f * roundRoof.radius;

        // heights relative to the floor's top
        float wallY = 0f, roofY = height;
        if (roundFloor != null && roundWall != null) wallY = roundWall.transform.position.y - roundFloor.transform.position.y;
        if (roundFloor != null && roundRoof != null) roofY = roundRoof.transform.position.y - roundFloor.transform.position.y;
        else roofY = wallY + height;

        Vector3 pos = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        var root = new GameObject("Temple_Square_Room");
        Undo.RegisterCreatedObjectUndo(root, "Create Square Room");
        root.transform.position = pos;

        var flags = StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;

        // floor
        var floorGo = Child(root, "Temple_Square_Floor", 0f, flags);
        var floor = floorGo.AddComponent<TempleSquareFloor>();
        floor.size = size;
        if (roundFloor != null)
        {
            floor.edgeDepth = roundFloor.edgeDepth; floor.medallionRadius = roundFloor.medallionRadius;
            floor.slabSize = roundFloor.slabSize; floor.kerbWidth = roundFloor.kerbWidth;
            floor.stoneMaterial = roundFloor.stoneMaterial; floor.earthMaterial = roundFloor.earthMaterial;
        }
        else floor.stoneMaterial = AssetDatabase.LoadAssetAtPath<Material>(TempleRoundFloor.PavingMaterialPath);
        floor.Rebuild();

        // wall: two 8 x 6.6 m openings facing each other (like the round wall's)
        var wallGo = Child(root, "Temple_Square_Wall", wallY, flags);
        var wall = wallGo.AddComponent<TempleSquareWall>();
        wall.size = size; wall.height = height; wall.thickness = thickness;
        float ow = 8f, oh = 6.6f;
        if (roundWall != null)
        {
            if (roundWall.openings.Count > 0 && roundWall.openings[0] != null) { ow = roundWall.openings[0].width; oh = roundWall.openings[0].height; }
            wall.courseHeight = roundWall.courseHeight; wall.blockLength = roundWall.blockLength;
            wall.plinth = roundWall.plinth; wall.carvedFrieze = roundWall.carvedFrieze; wall.coping = roundWall.coping;
            wall.bevel = roundWall.bevel; wall.wear = roundWall.wear; wall.lintelOverhang = roundWall.lintelOverhang;
            wall.wallMaterial = roundWall.wallMaterial;
        }
        wall.openings.Clear();
        wall.openings.Add(new TempleSquareWall.Opening(TempleSquareWall.Side.South, 0f, ow, oh));
        wall.openings.Add(new TempleSquareWall.Opening(TempleSquareWall.Side.North, 0f, ow, oh));
        wall.Rebuild();

        // roof
        var roofGo = Child(root, "Temple_Square_Roof", roofY, flags);
        var roof = roofGo.AddComponent<TempleSquareRoof>();
        roof.size = size;
        if (roundRoof != null)
        {
            roof.thickness = roundRoof.thickness; roof.topSteps = roundRoof.topSteps; roof.topStepHeight = roundRoof.topStepHeight;
            roof.panelSize = roundRoof.panelSize; roof.beamWidth = roundRoof.beamWidth; roof.beamDepth = roundRoof.beamDepth;
            roof.openCentre = roundRoof.oculusRadius > 0.2f;
            roof.stoneMaterial = roundRoof.stoneMaterial; roof.panelMaterial = roundRoof.panelMaterial; roof.runeMaterial = roundRoof.runeMaterial;
        }
        roof.Rebuild();

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        Debug.Log($"[Temple] Made \"{root.name}\": {size:0.##} x {size:0.##} m, wall {height:0.##} m high and {thickness:0.##} m thick, " +
                  $"two {ow:0.##} x {oh:0.##} m openings (South and North). Move the parent to place it.");
    }

    static GameObject Child(GameObject root, string name, float y, StaticEditorFlags flags)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.transform.localPosition = new Vector3(0f, y, 0f);
        GameObjectUtility.SetStaticEditorFlags(go, flags);
        return go;
    }
}

[CustomEditor(typeof(TempleSquareWall))]
public class TempleSquareWallEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var w = (TempleSquareWall)target;
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Drag the round handles in the Scene view to slide openings along their side.", MessageType.Info);
        if (GUILayout.Button("Add Opening"))
        {
            Undo.RecordObject(w, "Add Opening");
            w.openings.Add(new TempleSquareWall.Opening(TempleSquareWall.Side.East, 0f, 2.4f, 3.2f));
            w.MarkDirty();
            EditorUtility.SetDirty(w);
        }
    }

    void OnSceneGUI()
    {
        var w = (TempleSquareWall)target;
        Transform t = w.transform;
        for (int i = 0; i < w.openings.Count; i++)
        {
            var o = w.openings[i];
            if (o == null) continue;
            Vector3 pos = t.TransformPoint(w.OpeningPoint(o, Mathf.Min(o.height, w.height) * 0.5f));
            float size = HandleUtility.GetHandleSize(pos) * 0.2f;
            Handles.color = new Color(1f, 0.75f, 0.2f);
            Handles.Label(pos + Vector3.up * size * 2f, $"Opening {i + 1} ({o.side})");
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.FreeMoveHandle(pos, size, Vector3.zero, Handles.SphereHandleCap);
            if (EditorGUI.EndChangeCheck())
            {
                Vector3 local = t.InverseTransformPoint(moved);
                Undo.RecordObject(w, "Move Opening");
                o.offset = Mathf.Round(Vector3.Dot(local, TempleSquareWall.Along(o.side)) * 10f) / 10f; // 10 cm steps
                w.MarkDirty();
                EditorUtility.SetDirty(w);
            }
        }
    }
}
