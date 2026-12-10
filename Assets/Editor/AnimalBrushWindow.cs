using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Animal Brush: paints animals (deer, capybara, frogs, leopards...) in the Scene view.
///
///   Click / drag      place Count animals in the circle (a herd)
///   Shift + click     erase painted animals in the circle         [ / ]: brush size      Esc: stop
///
/// Each animal gets a random size, facing, Wander Range (how far it roams from where it was placed) and Health,
/// plus any Custom Variables (walk speed, damage...). Animals never go into water, on slopes that are too steep,
/// or inside / against colliders (rocks, trees, walls, buildings), and Fit Wander To Obstacles shrinks an animal's
/// wander circle until little of it is blocked or under water. Their wander circles are drawn while the brush is open.
/// </summary>
public class AnimalBrushWindow : EditorWindow
{
    [System.Serializable]
    public class Slot
    {
        public GameObject prefab;
        public bool enabled = true;
        [Min(0f)] public float weight = 1f;
    }

    [SerializeField] List<Slot> slots = new List<Slot>();
    [SerializeField] float brushRadius = 8f;
    [SerializeField] int countPerClick = 3;
    [SerializeField] float minDistance = 2.5f;
    [SerializeField] LayerMask groundLayers = ~0;
    [SerializeField] float maxSlope = 35f;
    [SerializeField] bool avoidWater = true;
    [SerializeField] bool avoidColliders = true;
    [SerializeField] float clearance = 0.8f;

    [SerializeField] bool setWanderRange = true;
    [SerializeField] float minWander = 6f, maxWander = 12f;
    [SerializeField] bool fitWanderToObstacles = true;
    [SerializeField] float maxBlockedPercent = 20f;
    [SerializeField] bool setHealth = false;
    [SerializeField] float minHealth = 30f, maxHealth = 40f;
    [SerializeField] bool randomSize = true;
    [SerializeField] float minSize = 0.9f, maxSize = 1.1f;
    [SerializeField] bool randomRotation = true;
    [SerializeField] List<BrushPropertyOverride> customVariables = new List<BrushPropertyOverride>();
    [SerializeField] bool showWanderCircles = true;

    const string PrefsKey = "TLE.AnimalBrush.v1";
    const string RootName = "Painted Animals";
    bool brushEnabled, stroking;
    Vector3 lastStamp;
    Vector2 scroll;
    List<(string component, string path, string label, SerializedPropertyType type)> fieldCache;
    bool showCustom;

    [MenuItem("Tools/The Last Expedition/Animal Brush")]
    public static void Open() => GetWindow<AnimalBrushWindow>("Animal Brush");

    void OnEnable()
    {
        string json = EditorPrefs.GetString(PrefsKey, "");
        if (!string.IsNullOrEmpty(json)) EditorJsonUtility.FromJsonOverwrite(json, this);
        titleContent = new GUIContent("Animal Brush");
        if (slots.Count == 0) AddDefaultAnimals();
        SceneView.duringSceneGui += OnSceneGUI;
    }

    void OnDisable()
    {
        brushEnabled = false;
        SceneView.duringSceneGui -= OnSceneGUI;
        EditorPrefs.SetString(PrefsKey, EditorJsonUtility.ToJson(this));
    }

    void AddDefaultAnimals()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/PREFABS/creatures" }))
        {
            var g = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (g != null && g.GetComponent<FishAI>() == null)   // fish live in a Fish Area (Tools > The Last Expedition > Fish)
                slots.Add(new Slot { prefab = g, enabled = false });
        }
    }

    IEnumerable<GameObject> Prefabs { get { foreach (Slot s in slots) if (s != null && s.prefab != null) yield return s.prefab; } }

    void OnGUI()
    {
        Color bg = GUI.backgroundColor;
        GUI.backgroundColor = brushEnabled ? new Color(0.3f, 0.85f, 0.4f) : new Color(0.85f, 0.35f, 0.35f);
        if (GUILayout.Button(brushEnabled ? "ANIMAL BRUSH ACTIVE (Esc to stop)" : "START ANIMAL BRUSH", GUILayout.Height(34))) { brushEnabled = !brushEnabled; SceneView.RepaintAll(); }
        GUI.backgroundColor = bg;
        EditorGUILayout.HelpBox("Click / drag: place Count animals in the circle\nShift + click: erase painted animals in the circle\n[ / ]: brush size   Alt + drag: orbit   Esc: stop", MessageType.Info);

        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("Animals (tick the ones to paint)", EditorStyles.boldLabel);
        for (int i = 0; i < slots.Count; i++)
        {
            Slot s = slots[i];
            EditorGUILayout.BeginHorizontal();
            s.enabled = EditorGUILayout.Toggle(s.enabled, GUILayout.Width(16));
            EditorGUI.BeginChangeCheck();
            s.prefab = (GameObject)EditorGUILayout.ObjectField(s.prefab, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck()) fieldCache = null;
            GUILayout.Label("Weight", GUILayout.Width(44));
            s.weight = Mathf.Max(0f, EditorGUILayout.FloatField(s.weight, GUILayout.Width(36)));
            if (GUILayout.Button("X", GUILayout.Width(24))) { slots.RemoveAt(i); fieldCache = null; EditorGUILayout.EndHorizontal(); break; }
            EditorGUILayout.EndHorizontal();
        }
        if (GUILayout.Button("+ Add Animal Slot")) slots.Add(new Slot());

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Brush", EditorStyles.boldLabel);
        brushRadius = EditorGUILayout.Slider("Brush Radius", brushRadius, 1f, 60f);
        countPerClick = EditorGUILayout.IntSlider(new GUIContent("How Many", "Animals placed per click (a herd)."), countPerClick, 1, 30);
        minDistance = EditorGUILayout.Slider(new GUIContent("Min Distance", "Between animals (metres)."), minDistance, 0f, 15f);

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Where", EditorStyles.boldLabel);
        int lm = UnityEditorInternal.InternalEditorUtility.LayerMaskToConcatenatedLayersMask(groundLayers);
        groundLayers = UnityEditorInternal.InternalEditorUtility.ConcatenatedLayersMaskToLayerMask(EditorGUILayout.MaskField("Ground Layers", lm, UnityEditorInternal.InternalEditorUtility.layers));
        maxSlope = EditorGUILayout.Slider("Max Slope", maxSlope, 0f, 80f);
        avoidWater = EditorGUILayout.Toggle("Avoid Water", avoidWater);
        avoidColliders = EditorGUILayout.Toggle(new GUIContent("Avoid Colliders", "Not inside or against rocks, trees, walls, buildings, other animals."), avoidColliders);
        if (avoidColliders) clearance = EditorGUILayout.Slider("Clearance Radius", clearance, 0.1f, 5f);

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Each Animal", EditorStyles.boldLabel);
        setWanderRange = EditorGUILayout.Toggle(new GUIContent("Set Wander Range", "How far (metres) it roams from where it is placed (the AI's Wander Radius)."), setWanderRange);
        if (setWanderRange)
        {
            Range("Wander Range Min / Max", ref minWander, ref maxWander, 0f, 80f);
            fitWanderToObstacles = EditorGUILayout.Toggle(new GUIContent("Fit Wander To Obstacles", "Shrink the wander circle until at most the % below of it is blocked by colliders or under water."), fitWanderToObstacles);
            if (fitWanderToObstacles) maxBlockedPercent = EditorGUILayout.Slider("Max Blocked %", maxBlockedPercent, 0f, 80f);
        }
        setHealth = EditorGUILayout.Toggle(new GUIContent("Set Health", "Max Health and Health of the AI."), setHealth);
        if (setHealth) Range("Health Min / Max", ref minHealth, ref maxHealth, 1f, 1000f);
        randomSize = EditorGUILayout.Toggle("Random Size", randomSize);
        if (randomSize) Range("Size Min / Max", ref minSize, ref maxSize, 0.2f, 3f);
        randomRotation = EditorGUILayout.Toggle("Random Facing", randomRotation);

        showCustom = EditorGUILayout.Foldout(showCustom, $"Custom Variables ({customVariables.Count})", true, EditorStyles.foldoutHeader);
        if (showCustom) BrushPropertyOverrideGUI.Draw(customVariables, Prefabs, ref fieldCache);

        EditorGUILayout.Space(4);
        showWanderCircles = EditorGUILayout.Toggle("Show Wander Circles", showWanderCircles);
        Transform root = GameObject.Find(RootName)?.transform;
        int count = 0;
        if (root != null) foreach (Transform g in root) count += g.childCount;
        EditorGUILayout.LabelField($"Painted animals: {count}", EditorStyles.miniLabel);
        if (root != null && GUILayout.Button("Re-fit Wander Range Of All Painted Animals")) RefitAll(root);
        EditorGUILayout.EndScrollView();
    }

    void Range(string label, ref float lo, ref float hi, float a, float b)
    {
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.PrefixLabel(label);
        lo = EditorGUILayout.FloatField(lo, GUILayout.Width(44));
        EditorGUILayout.MinMaxSlider(ref lo, ref hi, a, b);
        hi = EditorGUILayout.FloatField(hi, GUILayout.Width(44));
        EditorGUILayout.EndHorizontal();
        lo = Mathf.Clamp(lo, a, b); hi = Mathf.Clamp(hi, lo, b);
    }

    // ------------------------------------------------------------------ scene

    void OnSceneGUI(SceneView view)
    {
        if (showWanderCircles && (brushEnabled || focusedWindow == this)) DrawWanderCircles();
        if (!brushEnabled) return;
        Event e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { brushEnabled = false; Repaint(); e.Use(); return; }
        if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.LeftBracket || e.keyCode == KeyCode.RightBracket))
        { brushRadius = Mathf.Clamp(brushRadius * (e.keyCode == KeyCode.LeftBracket ? 0.85f : 1.18f), 1f, 60f); Repaint(); e.Use(); return; }
        if (e.alt) return;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 5000f, groundLayers, QueryTriggerInteraction.Ignore)) return;
        Handles.color = e.shift ? new Color(1f, 0.3f, 0.3f) : new Color(1f, 0.8f, 0.2f);
        Handles.DrawWireDisc(hit.point + hit.normal * 0.05f, hit.normal, brushRadius);
        if (!e.shift) Handles.Label(hit.point + Vector3.up * 1.5f, $"x{countPerClick} animals | wander {minWander:0}-{maxWander:0} m");

        bool down = e.type == EventType.MouseDown && e.button == 0;
        bool drag = e.type == EventType.MouseDrag && e.button == 0 && stroking && (hit.point - lastStamp).magnitude > brushRadius;
        if (down || drag)
        {
            if (down) { stroking = true; Undo.IncrementCurrentGroup(); }
            lastStamp = hit.point;
            if (e.shift) Erase(hit.point);
            else Stamp(hit.point);
            e.Use();
        }
        if (e.type == EventType.MouseUp && e.button == 0) stroking = false;
        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag) view.Repaint();
    }

    void DrawWanderCircles()
    {
        Transform root = GameObject.Find(RootName)?.transform;
        if (root == null) return;
        Handles.color = new Color(1f, 0.85f, 0.2f, 0.5f);
        foreach (Transform g in root)
            foreach (Transform a in g)
            {
                float r = WanderOf(a.gameObject);
                if (r > 0f) Handles.DrawWireDisc(a.position, Vector3.up, r);
            }
    }

    GameObject Pick()
    {
        float total = 0f;
        foreach (Slot s in slots) if (s != null && s.prefab != null && s.enabled) total += s.weight;
        if (total <= 0f) return null;
        float roll = Random.value * total;
        foreach (Slot s in slots)
        {
            if (s == null || s.prefab == null || !s.enabled) continue;
            roll -= s.weight;
            if (roll <= 0f) return s.prefab;
        }
        return null;
    }

    void Stamp(Vector3 centre)
    {
        Transform root = GameObject.Find(RootName)?.transform;
        if (root == null) { var r = new GameObject(RootName); Undo.RegisterCreatedObjectUndo(r, "Animal Root"); root = r.transform; }
        var grid = new BrushPlacementUtil.SpacingGrid(Mathf.Max(1f, minDistance));
        foreach (Transform g in root) foreach (Transform a in g) grid.Add(a.position);

        int placed = 0, tries = 0;
        while (placed < countPerClick && tries < countPerClick * 15)
        {
            tries++;
            Vector2 d = Random.insideUnitCircle * brushRadius;
            Vector3 p = centre + new Vector3(d.x, 0f, d.y);
            if (!BrushPlacementUtil.GroundAt(p, groundLayers, t => t.root.name == RootName, out RaycastHit ground)) continue;
            p = ground.point;
            if (Vector3.Angle(Vector3.up, ground.normal) > maxSlope) continue;
            if (avoidWater && BrushPlacementUtil.InWater(p)) continue;
            if (grid.AnyWithin(p, minDistance)) continue;
            if (avoidColliders && BrushPlacementUtil.Blocked(p, clearance, ground.collider, null)) continue;
            GameObject prefab = Pick();
            if (prefab == null) { ShowNotification(new GUIContent("Tick at least one animal")); return; }

            Transform group = root.Find(prefab.name);
            if (group == null) { var go2 = new GameObject(prefab.name); Undo.RegisterCreatedObjectUndo(go2, "Animal Group"); group = go2.transform; group.SetParent(root, false); }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.SetPositionAndRotation(p, randomRotation ? Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) : Quaternion.identity);
            if (randomSize) go.transform.localScale *= Random.Range(minSize, maxSize);
            go.transform.SetParent(group, true);

            if (setWanderRange)
            {
                float w = Random.Range(minWander, maxWander);
                if (fitWanderToObstacles) w = Fit(p, w);
                SetFloat(go, "wanderRadius", w);
            }
            if (setHealth)
            {
                float h = Mathf.Round(Random.Range(minHealth, maxHealth));
                SetFloat(go, "maxHealth", h);
                SetFloat(go, "health", h);
            }
            foreach (BrushPropertyOverride o in customVariables) o.Apply(go);
            Undo.RegisterCreatedObjectUndo(go, "Paint Animal");
            grid.Add(p);
            placed++;
        }
        Undo.SetCurrentGroupName("Paint Animals");
        if (placed == 0) ShowNotification(new GUIContent("No free spot here (water, slope or colliders)"));
    }

    /// <summary>Largest radius up to r where at most Max Blocked % of sample points are blocked or in water.</summary>
    float Fit(Vector3 c, float r)
    {
        for (int step = 0; step < 8 && r > 1f; step++)
        {
            int bad = 0, total = 0;
            for (int ring = 1; ring <= 3; ring++)
                for (int i = 0; i < 12; i++)
                {
                    float a = i * Mathf.PI / 6f + ring * 0.3f;
                    Vector3 q = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r * ring / 3f;
                    total++;
                    if (!BrushPlacementUtil.GroundAt(q, groundLayers, t => t.root.name == RootName, out RaycastHit g)) { bad++; continue; }
                    if (Vector3.Angle(Vector3.up, g.normal) > maxSlope || BrushPlacementUtil.InWater(g.point) ||
                        BrushPlacementUtil.Blocked(g.point, 0.4f, g.collider, t => t.root.name == RootName)) bad++;
                }
            if (bad * 100f / total <= maxBlockedPercent) return r;
            r *= 0.8f;
        }
        return Mathf.Max(1f, r);
    }

    void RefitAll(Transform root)
    {
        int n = 0;
        foreach (Transform g in root)
            foreach (Transform a in g)
            {
                float w = WanderOf(a.gameObject);
                if (w <= 0f) continue;
                Undo.RegisterFullObjectHierarchyUndo(a.gameObject, "Re-fit Wander");
                SetFloat(a.gameObject, "wanderRadius", Fit(a.position, Mathf.Max(w, maxWander)));
                n++;
            }
        ShowNotification(new GUIContent($"Re-fitted {n} animals"));
    }

    void Erase(Vector3 c)
    {
        Transform root = GameObject.Find(RootName)?.transform;
        if (root == null) return;
        var doomed = new List<GameObject>();
        foreach (Transform g in root)
            foreach (Transform a in g)
            {
                Vector3 d = a.position - c; d.y = 0f;
                if (d.magnitude <= brushRadius) doomed.Add(a.gameObject);
            }
        foreach (GameObject g in doomed) Undo.DestroyObjectImmediate(g);
    }

    /// <summary>Sets a float field with this name on every script of the animal that has one (PreyAI, LeopardAI...).</summary>
    static void SetFloat(GameObject go, string field, float v)
    {
        foreach (MonoBehaviour m in go.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (m == null) continue;
            var so = new SerializedObject(m);
            var p = so.FindProperty(field);
            if (p == null || p.propertyType != SerializedPropertyType.Float) continue;
            p.floatValue = v;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    static float WanderOf(GameObject go)
    {
        foreach (MonoBehaviour m in go.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (m == null) continue;
            var p = new SerializedObject(m).FindProperty("wanderRadius");
            if (p != null && p.propertyType == SerializedPropertyType.Float) return p.floatValue;
        }
        return 0f;
    }
}
