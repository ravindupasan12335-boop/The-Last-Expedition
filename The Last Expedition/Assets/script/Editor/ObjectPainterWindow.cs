using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Object Painter
/// Paint prefabs (rocks, trees...) onto any surface with a collider, straight in the Scene view.
///   Left drag          = paint
///   Shift + left drag  = erase (only objects painted with this tool)
///   [  and  ]          = brush smaller / bigger
///   Esc                = stop painting
/// Every painted copy is a real prefab instance, so it keeps its scripts (RockObject, TreeObject...)
/// and changes to the prefab update all of them. Ctrl+Z undoes a stroke.
/// </summary>
public class ObjectPainterWindow : EditorWindow
{
    const string RootName = "Painted Objects";

    [SerializeField] List<GameObject> prefabs = new List<GameObject>();
    [SerializeField] float radius = 3f;
    [SerializeField] int objectsPerStamp = 3;
    [SerializeField] LayerMask surfaceMask = ~0;
    [SerializeField] bool useObjectSettings = true;
    [SerializeField] Vector2 scaleRange = new Vector2(0.8f, 1.2f);
    [SerializeField] bool randomYRotation = true;
    [SerializeField] float randomTilt = 0f;
    [SerializeField] bool alignToSurface = true;
    [SerializeField] float sinkDepth = 0f;
    [SerializeField] float spacing = 1f;

    bool painting;
    Vector3 lastStamp;
    readonly List<Vector3> placed = new List<Vector3>();
    SerializedObject so;
    Vector2 scroll;

    [MenuItem("Tools/The Last Expedition/Object Painter")]
    static void Open() => GetWindow<ObjectPainterWindow>("Object Painter");

    void OnEnable()
    {
        so = new SerializedObject(this);
        SceneView.duringSceneGui += OnSceneGUI;
    }

    void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        painting = false;
    }

    void OnGUI()
    {
        so.Update();
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.HelpBox("Left drag = paint   |   Shift + drag = erase   |   [ ] = brush size   |   Esc = stop\n" +
                                "The ground needs a collider. Ctrl+Z undoes a stroke.", MessageType.Info);

        EditorGUILayout.PropertyField(so.FindProperty(nameof(prefabs)), new GUIContent("Prefabs (one picked at random)"), true);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Brush", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(so.FindProperty(nameof(radius)), new GUIContent("Radius (m)"));
        EditorGUILayout.PropertyField(so.FindProperty(nameof(objectsPerStamp)), new GUIContent("Objects Per Stamp"));
        EditorGUILayout.PropertyField(so.FindProperty(nameof(surfaceMask)), new GUIContent("Paint On Layers"));

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Placement", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(so.FindProperty(nameof(useObjectSettings)),
            new GUIContent("Use Object's Settings", "Use the 'Painting' values on each prefab's WorldObject script (RockObject, TreeObject...). Off = use the values below for everything."));
        using (new EditorGUI.DisabledScope(useObjectSettings))
        {
            EditorGUILayout.PropertyField(so.FindProperty(nameof(scaleRange)), new GUIContent("Scale Range"));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(randomYRotation)), new GUIContent("Random Y Rotation"));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(randomTilt)), new GUIContent("Random Tilt (deg)"));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(alignToSurface)), new GUIContent("Align To Surface"));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(sinkDepth)), new GUIContent("Sink Depth (m)"));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(spacing)), new GUIContent("Min Spacing (m)"));
        }
        so.ApplyModifiedProperties();
        radius = Mathf.Max(0.1f, radius);
        objectsPerStamp = Mathf.Max(1, objectsPerStamp);

        EditorGUILayout.Space();
        var old = GUI.backgroundColor;
        GUI.backgroundColor = painting ? new Color(1f, 0.5f, 0.5f) : new Color(0.5f, 1f, 0.5f);
        if (GUILayout.Button(painting ? "STOP PAINTING (Esc)" : "START PAINTING", GUILayout.Height(36)))
        {
            painting = !painting;
            if (painting && prefabs.All(p => p == null)) Debug.LogWarning("Object Painter: add at least one prefab first.");
            SceneView.RepaintAll();
        }
        GUI.backgroundColor = old;

        EditorGUILayout.Space();
        if (GUILayout.Button("Select All Painted Objects"))
        {
            GameObject root = GameObject.Find(RootName);
            if (root != null) Selection.objects = root.GetComponentsInChildren<Transform>().Where(t => t.parent != null && t.parent.parent == root.transform).Select(t => (Object)t.gameObject).ToArray();
        }
        EditorGUILayout.EndScrollView();
    }

    void OnSceneGUI(SceneView sv)
    {
        if (!painting) return;
        Event e = Event.current;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id); // stop clicks from selecting objects

        if (e.type == EventType.KeyDown)
        {
            if (e.keyCode == KeyCode.Escape) { painting = false; Repaint(); e.Use(); return; }
            if (e.keyCode == KeyCode.LeftBracket) { radius = Mathf.Max(0.1f, radius * 0.85f); Repaint(); e.Use(); }
            if (e.keyCode == KeyCode.RightBracket) { radius *= 1.15f; Repaint(); e.Use(); }
        }

        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        if (!SurfaceRaycast(ray, out RaycastHit hit)) return;

        Handles.color = e.shift ? new Color(1f, 0.3f, 0.3f) : new Color(0.3f, 1f, 0.4f);
        Handles.DrawWireDisc(hit.point, hit.normal, radius);
        Handles.DrawLine(hit.point, hit.point + hit.normal * Mathf.Min(1f, radius * 0.5f));

        bool leftMouse = e.button == 0 && !e.alt;
        if (leftMouse && e.type == EventType.MouseDown)
        {
            CollectExisting();
            Stroke(hit.point, e.shift);
            e.Use();
        }
        else if (leftMouse && e.type == EventType.MouseDrag)
        {
            if (Vector3.Distance(hit.point, lastStamp) >= radius * 0.5f) Stroke(hit.point, e.shift);
            e.Use();
        }
        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag) sv.Repaint();
    }

    void Stroke(Vector3 center, bool erase)
    {
        lastStamp = center;
        if (erase) Erase(center);
        else Stamp(center);
    }

    void Stamp(Vector3 center)
    {
        var valid = prefabs.Where(p => p != null).ToList();
        if (valid.Count == 0) return;
        Physics.SyncTransforms();
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();

        for (int i = 0; i < objectsPerStamp; i++)
        {
            GameObject prefab = valid[Random.Range(0, valid.Count)];
            Settings s = SettingsFor(prefab);

            Vector2 r = Random.insideUnitCircle * radius;
            Vector3 p = center + new Vector3(r.x, 0f, r.y);
            if (!SurfaceRaycast(new Ray(p + Vector3.up * 50f, Vector3.down), out RaycastHit h)) continue;
            if (placed.Any(q => (q - h.point).sqrMagnitude < s.spacing * s.spacing)) continue;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(go, "Paint Objects");

            Quaternion up = s.align ? Quaternion.FromToRotation(Vector3.up, h.normal) : Quaternion.identity;
            float yaw = s.randomYaw ? Random.Range(0f, 360f) : 0f;
            Quaternion tilt = Quaternion.Euler(Random.Range(-s.tilt, s.tilt), 0f, Random.Range(-s.tilt, s.tilt));
            go.transform.SetPositionAndRotation(h.point - h.normal * s.sink,
                up * tilt * Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation);
            go.transform.localScale = prefab.transform.localScale * Random.Range(s.scale.x, s.scale.y);
            Undo.SetTransformParent(go.transform, GroupFor(prefab), "Paint Objects");
            placed.Add(h.point);
        }
        Undo.CollapseUndoOperations(group);
    }

    void Erase(Vector3 center)
    {
        GameObject root = GameObject.Find(RootName);
        if (root == null) return;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        foreach (Transform g in root.transform.Cast<Transform>().ToList())
        {
            foreach (Transform t in g.Cast<Transform>().ToList())
            {
                Vector3 d = t.position - center;
                d.y = 0f;
                if (d.sqrMagnitude <= radius * radius) Undo.DestroyObjectImmediate(t.gameObject);
            }
        }
        Undo.CollapseUndoOperations(group);
        CollectExisting();
    }

    struct Settings { public Vector2 scale; public bool randomYaw; public float tilt; public bool align; public float sink; public float spacing; }

    Settings SettingsFor(GameObject prefab)
    {
        WorldObject w = useObjectSettings ? prefab.GetComponentInChildren<WorldObject>() : null;
        if (w != null)
        {
            return new Settings { scale = w.paintScaleRange, randomYaw = w.paintRandomYRotation, tilt = w.paintRandomTilt,
                                  align = w.paintAlignToSurface, sink = w.paintSinkDepth, spacing = w.paintSpacing };
        }
        return new Settings { scale = scaleRange, randomYaw = randomYRotation, tilt = randomTilt,
                              align = alignToSurface, sink = sinkDepth, spacing = spacing };
    }

    /// <summary>"Painted Objects/&lt;prefab name&gt;" in the scene, created when needed.</summary>
    Transform GroupFor(GameObject prefab)
    {
        GameObject root = GameObject.Find(RootName);
        if (root == null)
        {
            root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Paint Objects");
        }
        Transform g = root.transform.Find(prefab.name);
        if (g == null)
        {
            g = new GameObject(prefab.name).transform;
            Undo.RegisterCreatedObjectUndo(g.gameObject, "Paint Objects");
            Undo.SetTransformParent(g, root.transform, "Paint Objects");
        }
        return g;
    }

    void CollectExisting()
    {
        placed.Clear();
        GameObject root = GameObject.Find(RootName);
        if (root == null) return;
        foreach (Transform g in root.transform)
            foreach (Transform t in g) placed.Add(t.position);
    }

    /// <summary>Closest surface under the ray, ignoring painted objects, triggers and the player.</summary>
    bool SurfaceRaycast(Ray ray, out RaycastHit hit)
    {
        GameObject root = GameObject.Find(RootName);
        foreach (RaycastHit h in Physics.RaycastAll(ray, 1000f, surfaceMask, QueryTriggerInteraction.Ignore).OrderBy(x => x.distance))
        {
            Transform t = h.collider.transform;
            if (root != null && t.IsChildOf(root.transform)) continue;
            if (h.collider.GetComponentInParent<WorldObject>() != null) continue;
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            hit = h;
            return true;
        }
        hit = default;
        return false;
    }
}
