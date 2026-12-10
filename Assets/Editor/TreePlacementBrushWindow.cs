using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Tree Placement Brush ("Placement Brush"): paints trees, rocks, bushes, props... in the Scene view.
///
///   Click            Single mode: one object. Brush mode: Count objects scattered in the brush circle.
///   Click + drag     Brush mode: keeps painting along the stroke.
///   Shift + click    erase (Single: the nearest object; Brush: everything in the circle)
///   [ / ]            brush smaller / bigger        Alt + drag: orbit the camera        Esc: stop
///
/// Every copy gets a random prefab (by weight), size, rotation, lean and sink, and can skip steep slopes,
/// water, other colliders and spots too close to other copies. Custom Variables set any number / tick-box of
/// the prefab's scripts on each copy. Optimisation: far-distance culling (LOD Group), no shadows for small
/// things, static batching for plain decoration, GPU instancing on the materials and chunk groups.
/// Settings are saved between editor sessions.
/// </summary>
public class TreePlacementBrushWindow : EditorWindow
{
    [System.Serializable]
    public class Slot
    {
        public GameObject prefab;
        public bool enabled = true;
        [Min(0f)] public float weight = 1f;
    }

    public enum Mode { Single, Brush }

    // prefabs
    [SerializeField] List<Slot> slots = new List<Slot>();
    [SerializeField] bool pickRandomPrefab = true;
    [SerializeField] int selectedPrefabIndex = 0;

    // brush
    [SerializeField] Mode mode = Mode.Brush;
    [SerializeField] float brushRadius = 6f;
    [SerializeField] int countPerClick = 5;
    [SerializeField] float minDistance = 2.5f;
    [SerializeField] float strokeStep = 3f;

    // where
    [SerializeField] Transform parentContainer;
    [SerializeField] LayerMask groundLayers = ~0;
    [SerializeField] float maxSlope = 40f;
    [SerializeField] bool limitHeight = false;
    [SerializeField] float minAltitude = 0f, maxAltitude = 200f;
    [SerializeField] bool avoidWater = true;
    [SerializeField] bool avoidColliders = true;
    [SerializeField] float colliderCheckRadius = 0.6f;

    // rotation
    [SerializeField] float slopeTiltAmount = 0.35f;
    [SerializeField] bool randomYRotation = true;
    [SerializeField] float minYRotation = 0f, maxYRotation = 360f;
    [SerializeField] float randomLean = 0f;
    [SerializeField] float minHeightOffset = -0.08f, maxHeightOffset = -0.08f;

    // size
    [SerializeField] bool randomHeight = true;
    [SerializeField] float minHeightScale = 0.8f, maxHeightScale = 1.25f;
    [SerializeField] bool lockWidthToHeight = true;
    [SerializeField] float minWidthScale = 0.9f, maxWidthScale = 1.1f;

    // custom variables
    [SerializeField] List<BrushPropertyOverride> customVariables = new List<BrushPropertyOverride>();

    // optimisation
    [SerializeField] bool addDistanceCulling = true;
    [SerializeField] float cullPercent = 1.5f;
    [SerializeField] bool noShadowsWhenSmall = true;
    [SerializeField] float noShadowBelowSize = 1.2f;
    [SerializeField] bool staticWhenPlain = true;
    [SerializeField] bool groupInChunks = true;
    [SerializeField] float chunkSize = 64f;

    // erase
    [SerializeField] float eraseRadius = 2.5f;
    [SerializeField] bool eraseOnlyListedPrefabs = false;

    const string PrefsKey = "TLE.PlacementBrush.v2";
    bool brushEnabled;
    Vector2 scrollPos;
    Vector3 nextScale = Vector3.one;
    Vector3 lastStamp;
    bool stroking;
    BrushPlacementUtil.SpacingGrid grid;
    List<(string component, string path, string label, SerializedPropertyType type)> fieldCache;
    bool showWhere = true, showRotation = true, showSize = true, showCustom = false, showOptimise = true;

    [MenuItem("Tools/Tree Placement Brush")]
    public static void ShowWindow() => GetWindow<TreePlacementBrushWindow>("Placement Brush");

    void OnEnable()
    {
        string json = EditorPrefs.GetString(PrefsKey, "");
        if (!string.IsNullOrEmpty(json)) EditorJsonUtility.FromJsonOverwrite(json, this);
        titleContent = new GUIContent("Placement Brush");
        RollNextScale();
        SceneView.duringSceneGui += OnSceneGUI;
    }

    void OnDisable()
    {
        brushEnabled = false;
        SceneView.duringSceneGui -= OnSceneGUI;
        EditorPrefs.SetString(PrefsKey, EditorJsonUtility.ToJson(this));
    }

    IEnumerable<GameObject> Prefabs { get { foreach (Slot s in slots) if (s != null && s.prefab != null) yield return s.prefab; } }

    // ------------------------------------------------------------------ window

    void OnGUI()
    {
        Color bg = GUI.backgroundColor;
        GUI.backgroundColor = brushEnabled ? new Color(0.3f, 0.85f, 0.4f) : new Color(0.85f, 0.35f, 0.35f);
        if (GUILayout.Button(brushEnabled ? "BRUSH ACTIVE (Esc to stop)" : "START PLACEMENT BRUSH", GUILayout.Height(34)))
        {
            brushEnabled = !brushEnabled;
            SceneView.RepaintAll();
        }
        GUI.backgroundColor = bg;
        EditorGUILayout.HelpBox(
            (mode == Mode.Brush ? "Click / drag: paint Count objects in the circle\nShift + click / drag: erase in the circle\n[ / ]: brush size\n"
                                : "Click: place 1 object\nShift + click: erase the nearest\n") +
            "Alt + drag: orbit the camera   Esc: stop", MessageType.Info);

        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);

        // ---- prefabs
        EditorGUILayout.LabelField("Prefabs (trees, rocks, bushes, props...)", EditorStyles.boldLabel);
        for (int i = 0; i < slots.Count; i++)
        {
            Slot s = slots[i];
            EditorGUILayout.BeginHorizontal();
            if (pickRandomPrefab) s.enabled = EditorGUILayout.Toggle(s.enabled, GUILayout.Width(16));
            else
            {
                bool sel = selectedPrefabIndex == i;
                GUI.backgroundColor = sel ? new Color(0.35f, 0.85f, 0.45f) : bg;
                if (GUILayout.Button(sel ? "Active" : "Use", GUILayout.Width(52))) selectedPrefabIndex = i;
                GUI.backgroundColor = bg;
            }
            EditorGUI.BeginChangeCheck();
            s.prefab = (GameObject)EditorGUILayout.ObjectField(s.prefab, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck()) fieldCache = null;
            if (pickRandomPrefab)
            {
                GUILayout.Label("Weight", GUILayout.Width(44));
                s.weight = Mathf.Max(0f, EditorGUILayout.FloatField(s.weight, GUILayout.Width(36)));
            }
            if (GUILayout.Button("X", GUILayout.Width(24))) { slots.RemoveAt(i); fieldCache = null; EditorGUILayout.EndHorizontal(); break; }
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("+ Add Prefab Slot")) slots.Add(new Slot());
        if (GUILayout.Button("+ Add Selected Prefabs"))
        {
            foreach (Object o in Selection.objects)
                if (o is GameObject g && PrefabUtility.IsPartOfPrefabAsset(g) && !slots.Exists(x => x.prefab == g)) slots.Add(new Slot { prefab = g });
            fieldCache = null;
        }
        EditorGUILayout.EndHorizontal();
        pickRandomPrefab = EditorGUILayout.Toggle(new GUIContent("Mix Prefabs (by weight)", "On: every copy picks a random ticked prefab (higher weight = more often). Off: only the Active one."), pickRandomPrefab);

        // ---- brush
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Brush", EditorStyles.boldLabel);
        mode = (Mode)EditorGUILayout.EnumPopup("Mode", mode);
        using (new EditorGUI.DisabledScope(mode != Mode.Brush))
        {
            brushRadius = EditorGUILayout.Slider(new GUIContent("Brush Radius", "Size of the circle (metres). [ and ] change it in the Scene view."), brushRadius, 0.5f, 60f);
            countPerClick = EditorGUILayout.IntSlider(new GUIContent("Count", "How many objects one click (or each step of a drag) places in the circle."), countPerClick, 1, 100);
            strokeStep = EditorGUILayout.Slider(new GUIContent("Drag Step", "While dragging, paint again every this many metres."), strokeStep, 0.5f, 30f);
        }
        minDistance = EditorGUILayout.Slider(new GUIContent("Min Distance", "No two copies closer than this (metres), also to ones already placed."), minDistance, 0f, 20f);

        // ---- where
        EditorGUILayout.Space(4);
        showWhere = EditorGUILayout.Foldout(showWhere, "Where It Can Go", true, EditorStyles.foldoutHeader);
        if (showWhere)
        {
            parentContainer = (Transform)EditorGUILayout.ObjectField(new GUIContent("Parent Container", "Empty = 'Painted_Trees'."), parentContainer, typeof(Transform), true);
            groundLayers = LayerMaskField("Ground Layers", groundLayers);
            maxSlope = EditorGUILayout.Slider(new GUIContent("Max Slope", "Steeper ground (degrees) is skipped."), maxSlope, 0f, 90f);
            limitHeight = EditorGUILayout.Toggle(new GUIContent("Limit Altitude", "Only between these world heights."), limitHeight);
            if (limitHeight) DrawRange("Altitude Min / Max", ref minAltitude, ref maxAltitude, -100f, 500f);
            avoidWater = EditorGUILayout.Toggle(new GUIContent("Avoid Water", "Never in ponds, swamps or the sea."), avoidWater);
            avoidColliders = EditorGUILayout.Toggle(new GUIContent("Avoid Colliders", "Skip spots where something solid (rocks, walls, buildings, other objects) is in the way."), avoidColliders);
            if (avoidColliders) colliderCheckRadius = EditorGUILayout.Slider("Clearance Radius", colliderCheckRadius, 0.05f, 5f);
        }

        // ---- rotation
        showRotation = EditorGUILayout.Foldout(showRotation, "Rotation & Ground", true, EditorStyles.foldoutHeader);
        if (showRotation)
        {
            slopeTiltAmount = EditorGUILayout.Slider(new GUIContent("Slope Tilt", "0 = straight up, 1 = follows the ground's slope."), slopeTiltAmount, 0f, 1f);
            randomYRotation = EditorGUILayout.Toggle("Random Y Rotation", randomYRotation);
            if (randomYRotation) DrawRange("Y Rotation Min / Max", ref minYRotation, ref maxYRotation, 0f, 360f);
            randomLean = EditorGUILayout.Slider(new GUIContent("Random Lean", "Random tilt in any direction (degrees)."), randomLean, 0f, 45f);
            DrawRange("Height Offset Min / Max", ref minHeightOffset, ref maxHeightOffset, -3f, 3f, "Negative = sunk into the ground (no floating on slopes).");
        }

        // ---- size
        showSize = EditorGUILayout.Foldout(showSize, "Random Size", true, EditorStyles.foldoutHeader);
        if (showSize)
        {
            EditorGUI.BeginChangeCheck();
            randomHeight = EditorGUILayout.Toggle("Random Size", randomHeight);
            using (new EditorGUI.DisabledScope(!randomHeight))
            {
                DrawRange("Height", ref minHeightScale, ref maxHeightScale, 0.1f, 4f);
                lockWidthToHeight = EditorGUILayout.Toggle("Lock Width To Height", lockWidthToHeight);
                using (new EditorGUI.DisabledScope(lockWidthToHeight)) DrawRange("Width", ref minWidthScale, ref maxWidthScale, 0.1f, 4f);
            }
            if (EditorGUI.EndChangeCheck()) RollNextScale();
        }

        // ---- custom variables
        showCustom = EditorGUILayout.Foldout(showCustom, $"Custom Variables ({customVariables.Count})", true, EditorStyles.foldoutHeader);
        if (showCustom)
        {
            EditorGUILayout.HelpBox("Set any number / tick-box of the prefab's scripts on every copy (e.g. Tree Object > Hits To Break 3-6).", MessageType.None);
            BrushPropertyOverrideGUI.Draw(customVariables, Prefabs, ref fieldCache);
        }

        // ---- optimisation
        showOptimise = EditorGUILayout.Foldout(showOptimise, "Optimisation", true, EditorStyles.foldoutHeader);
        if (showOptimise)
        {
            addDistanceCulling = EditorGUILayout.Toggle(new GUIContent("Hide When Far", "Adds a LOD Group that stops drawing the copy when it is tiny on screen."), addDistanceCulling);
            if (addDistanceCulling) cullPercent = EditorGUILayout.Slider(new GUIContent("Hide Below % Of Screen", "Bigger = hidden sooner. 1-2 for trees, 3-5 for small rocks / bushes."), cullPercent, 0.2f, 10f);
            noShadowsWhenSmall = EditorGUILayout.Toggle(new GUIContent("No Shadows When Small", "Small parts (under the size below) don't cast shadows."), noShadowsWhenSmall);
            if (noShadowsWhenSmall) noShadowBelowSize = EditorGUILayout.Slider("Small = Under (m)", noShadowBelowSize, 0.1f, 5f);
            staticWhenPlain = EditorGUILayout.Toggle(new GUIContent("Static When Plain", "Plain decoration (no scripts, no Rigidbody) is marked Static so Unity batches it. Trees you chop / rocks you pick up are never made static."), staticWhenPlain);
            groupInChunks = EditorGUILayout.Toggle(new GUIContent("Group In Chunks", "Copies go under 'Chunk x_z' groups by area (tidier hierarchy, faster erase)."), groupInChunks);
            if (groupInChunks) chunkSize = EditorGUILayout.Slider("Chunk Size (m)", chunkSize, 16f, 256f);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Enable GPU Instancing", "On every material of these prefabs.")))
                ShowNotification(new GUIContent($"GPU instancing on {BrushPlacementUtil.EnableInstancing(Prefabs)} materials"));
            if (GUILayout.Button(new GUIContent("Optimise Placed Now", "Apply the settings above to everything already in the container.")))
                OptimiseAllPlaced();
            EditorGUILayout.EndHorizontal();
        }

        // ---- erase
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Erase (hold Shift)", EditorStyles.boldLabel);
        if (mode == Mode.Single) eraseRadius = EditorGUILayout.FloatField("Erase Radius", eraseRadius);
        eraseOnlyListedPrefabs = EditorGUILayout.Toggle(new GUIContent("Only Listed Prefabs", "Erase only copies of the prefabs in the list above."), eraseOnlyListedPrefabs);

        EditorGUILayout.Space(4);
        Transform cont = parentContainer != null ? parentContainer : (GameObject.Find("Painted_Trees")?.transform);
        EditorGUILayout.LabelField($"Placed in '{(cont != null ? cont.name : "Painted_Trees")}': {BrushPlacementUtil.Placed(cont).Count}", EditorStyles.miniLabel);

        EditorGUILayout.EndScrollView();
    }

    static LayerMask LayerMaskField(string label, LayerMask mask)
    {
        int field = UnityEditorInternal.InternalEditorUtility.LayerMaskToConcatenatedLayersMask(mask);
        field = EditorGUILayout.MaskField(label, field, UnityEditorInternal.InternalEditorUtility.layers);
        return UnityEditorInternal.InternalEditorUtility.ConcatenatedLayersMaskToLayerMask(field);
    }

    void DrawRange(string label, ref float lo, ref float hi, float limitMin, float limitMax, string tip = null)
    {
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.PrefixLabel(new GUIContent(label, tip));
        lo = EditorGUILayout.FloatField(lo, GUILayout.Width(44));
        EditorGUILayout.MinMaxSlider(ref lo, ref hi, limitMin, limitMax);
        hi = EditorGUILayout.FloatField(hi, GUILayout.Width(44));
        EditorGUILayout.EndHorizontal();
        lo = Mathf.Round(Mathf.Clamp(lo, limitMin, limitMax) * 100f) / 100f;
        hi = Mathf.Round(Mathf.Clamp(hi, lo, limitMax) * 100f) / 100f;
    }

    void RollNextScale()
    {
        if (!randomHeight) { nextScale = Vector3.one; return; }
        float h = Random.Range(Mathf.Min(minHeightScale, maxHeightScale), Mathf.Max(minHeightScale, maxHeightScale));
        float w = lockWidthToHeight ? h : Random.Range(Mathf.Min(minWidthScale, maxWidthScale), Mathf.Max(minWidthScale, maxWidthScale));
        nextScale = new Vector3(w, h, w);   // same on X and Z so round colliders stay round
    }

    // ------------------------------------------------------------------ scene view

    void OnSceneGUI(SceneView sceneView)
    {
        if (!brushEnabled) return;
        Event e = Event.current;

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { brushEnabled = false; Repaint(); e.Use(); return; }
        if (e.type == EventType.KeyDown && mode == Mode.Brush && (e.keyCode == KeyCode.LeftBracket || e.keyCode == KeyCode.RightBracket))
        {
            brushRadius = Mathf.Clamp(brushRadius * (e.keyCode == KeyCode.LeftBracket ? 0.85f : 1.18f), 0.5f, 60f);
            Repaint(); e.Use(); return;
        }
        if (e.alt) return;

        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        if (!TryRaycastGround(ray, out RaycastHit hit)) return;
        EnsureParentContainer();

        bool erase = e.shift;
        float r = mode == Mode.Brush ? brushRadius : eraseRadius;
        Handles.color = erase ? new Color(1f, 0.3f, 0.3f, 0.95f) : new Color(0.25f, 0.95f, 0.4f, 0.95f);
        Handles.DrawWireDisc(hit.point + hit.normal * 0.05f, hit.normal, mode == Mode.Brush || erase ? r : 0.9f);
        if (!erase)
        {
            Vector3 up = Vector3.Slerp(Vector3.up, hit.normal, slopeTiltAmount).normalized;
            Handles.color = Color.cyan;
            Handles.DrawAAPolyLine(4f, hit.point, hit.point + up * 3.5f * nextScale.y);
            float slope = Vector3.Angle(Vector3.up, hit.normal);
            string what = pickRandomPrefab ? "Mixed" : (PrefabAt(selectedPrefabIndex)?.name ?? "No prefab");
            Handles.Label(hit.point + Vector3.up * 1.4f,
                $"{what} | {(mode == Mode.Brush ? $"x{countPerClick} r{brushRadius:0.#}" : "single")} | slope {slope:0}°{(slope > maxSlope ? " (too steep)" : "")}");
        }

        bool down = e.type == EventType.MouseDown && e.button == 0;
        bool drag = e.type == EventType.MouseDrag && e.button == 0 && mode == Mode.Brush && stroking;
        if (down)
        {
            stroking = true;
            lastStamp = hit.point;
            Undo.IncrementCurrentGroup();
            if (erase) Erase(hit.point, r);
            else Stamp(hit);
            e.Use();
        }
        else if (drag && (hit.point - lastStamp).magnitude >= (erase ? r * 0.5f : strokeStep))
        {
            lastStamp = hit.point;
            if (erase) Erase(hit.point, r);
            else Stamp(hit);
            e.Use();
        }
        if (e.type == EventType.MouseUp && e.button == 0) { stroking = false; grid = null; }
        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag) sceneView.Repaint();
    }

    GameObject PrefabAt(int i) => i >= 0 && i < slots.Count && slots[i] != null ? slots[i].prefab : null;

    GameObject PickPrefab()
    {
        if (!pickRandomPrefab) return PrefabAt(selectedPrefabIndex) ?? (slots.Find(s => s?.prefab != null)?.prefab);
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

    bool IgnoreForGround(Transform t)
    {
        if (parentContainer != null && t.IsChildOf(parentContainer)) return true;
        if (t.GetComponentInParent<TreeRegrowAnchor>() != null || t.GetComponentInParent<HarvestablePalmTree>() != null) return true;
        return false;
    }

    bool TryRaycastGround(Ray ray, out RaycastHit hit)
    {
        RaycastHit[] hits = Physics.RaycastAll(ray, 5000f, groundLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit h in hits)
        {
            if (IgnoreForGround(h.transform)) continue;
            hit = h;
            return true;
        }
        hit = default;
        return false;
    }

    void BuildGrid()
    {
        grid = new BrushPlacementUtil.SpacingGrid(Mathf.Max(1f, minDistance));
        foreach (Transform t in BrushPlacementUtil.Placed(parentContainer)) grid.Add(t.position);
    }

    /// <summary>One click / drag step: Count objects in the circle (Brush) or one at the cursor (Single).</summary>
    void Stamp(RaycastHit centre)
    {
        if (grid == null) BuildGrid();
        int want = mode == Mode.Brush ? countPerClick : 1;
        int placed = 0, tries = 0;
        while (placed < want && tries < want * 12)
        {
            tries++;
            Vector3 p = centre.point;
            RaycastHit ground = centre;
            if (mode == Mode.Brush)
            {
                Vector2 d = Random.insideUnitCircle * brushRadius;
                p = centre.point + new Vector3(d.x, 0f, d.y);
                if (!BrushPlacementUtil.GroundAt(p, groundLayers, IgnoreForGround, out ground)) continue;
                p = ground.point;
            }
            if (Vector3.Angle(Vector3.up, ground.normal) > maxSlope) { if (mode == Mode.Single) Warn("Too steep here"); continue; }
            if (limitHeight && (p.y < minAltitude || p.y > maxAltitude)) continue;
            if (avoidWater && BrushPlacementUtil.InWater(p)) { if (mode == Mode.Single) Warn("That's water"); continue; }
            if (grid.AnyWithin(p, minDistance)) continue;
            if (avoidColliders && BrushPlacementUtil.Blocked(p, colliderCheckRadius, ground.collider, IgnoreForGroundButPlaced)) { if (mode == Mode.Single) Warn("Something is in the way"); continue; }
            if (Place(p, ground.normal) != null) { grid.Add(p); placed++; }
        }
        Undo.SetCurrentGroupName("Paint Objects");
    }

    /// <summary>Placed copies DO block (so they don't overlap); only the ground is ignored.</summary>
    bool IgnoreForGroundButPlaced(Transform t) => false;

    void Warn(string msg) { foreach (SceneView v in SceneView.sceneViews) v.ShowNotification(new GUIContent(msg), 0.6f); }

    GameObject Place(Vector3 groundPoint, Vector3 normal)
    {
        GameObject prefab = PickPrefab();
        if (prefab == null) { Warn("Add a prefab first"); return null; }

        Vector3 up = Vector3.Slerp(Vector3.up, normal, slopeTiltAmount).normalized;
        float yaw = randomYRotation ? Random.Range(minYRotation, maxYRotation) : 0f;
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, yaw, 0f);
        if (randomLean > 0f) rot = Quaternion.AngleAxis(Random.Range(0f, randomLean), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward) * rot;
        Vector3 pos = groundPoint + Vector3.up * Random.Range(minHeightOffset, maxHeightOffset);

        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        if (go == null) go = Instantiate(prefab);
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = Vector3.Scale(go.transform.localScale, nextScale);
        Transform parent = groupInChunks ? BrushPlacementUtil.Chunk(parentContainer, pos, chunkSize) : parentContainer;
        go.transform.SetParent(parent, true);

        foreach (BrushPropertyOverride o in customVariables) o.Apply(go);
        Optimise(go);
        Undo.RegisterCreatedObjectUndo(go, "Paint Object");
        RollNextScale();
        return go;
    }

    void Optimise(GameObject go)
    {
        if (addDistanceCulling) BrushPlacementUtil.AddCulling(go, cullPercent);
        if (noShadowsWhenSmall) BrushPlacementUtil.SmallNoShadows(go, noShadowBelowSize);
        if (staticWhenPlain && BrushPlacementUtil.CanBeStatic(go)) BrushPlacementUtil.MakeStatic(go);
    }

    void OptimiseAllPlaced()
    {
        EnsureParentContainer();
        int n = 0;
        foreach (Transform t in BrushPlacementUtil.Placed(parentContainer))
        {
            Undo.RegisterFullObjectHierarchyUndo(t.gameObject, "Optimise Placed");
            Optimise(t.gameObject);
            n++;
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(parentContainer.gameObject.scene);
        ShowNotification(new GUIContent($"Optimised {n} objects"));
    }

    void Erase(Vector3 point, float radius)
    {
        var listed = new HashSet<GameObject>(Prefabs);
        var doomed = new List<GameObject>();
        if (mode == Mode.Single)
        {
            GameObject best = null; float bestD = radius * radius;
            foreach (Transform t in Candidates())
            {
                float d = (t.position - point).sqrMagnitude;
                if (d <= bestD && Allowed(t.gameObject, listed)) { bestD = d; best = t.gameObject; }
            }
            if (best != null) doomed.Add(best);
        }
        else
            foreach (Transform t in Candidates())
            {
                Vector3 d = t.position - point; d.y = 0f;
                if (d.sqrMagnitude <= radius * radius && Allowed(t.gameObject, listed)) doomed.Add(t.gameObject);
            }
        foreach (GameObject g in doomed) Undo.DestroyObjectImmediate(g);
        if (doomed.Count > 0) grid = null;
    }

    bool Allowed(GameObject g, HashSet<GameObject> listed) => !eraseOnlyListedPrefabs || listed.Contains(BrushPlacementUtil.SourceOf(g));

    IEnumerable<Transform> Candidates()
    {
        foreach (Transform t in BrushPlacementUtil.Placed(parentContainer)) yield return t;
        // trees placed before the container existed
        foreach (TreeRegrowAnchor a in FindObjectsByType<TreeRegrowAnchor>(FindObjectsSortMode.None))
            if (parentContainer == null || !a.transform.IsChildOf(parentContainer)) yield return a.transform;
    }

    void EnsureParentContainer()
    {
        if (parentContainer != null) return;
        GameObject existing = GameObject.Find("Painted_Trees");
        if (existing == null)
        {
            existing = new GameObject("Painted_Trees");
            Undo.RegisterCreatedObjectUndo(existing, "Create Painted_Trees");
        }
        parentContainer = existing.transform;
    }
}
