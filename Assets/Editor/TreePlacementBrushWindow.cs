using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class TreePlacementBrushWindow : EditorWindow
{
    [Header("Tree Prefabs (Add Any Number)")]
    [SerializeField] private List<GameObject> treePrefabs = new List<GameObject>();
    [SerializeField] private int selectedPrefabIndex = 0;
    [SerializeField] private bool pickRandomPrefab = false;

    [Header("Hierarchy Organization")]
    [SerializeField] private Transform parentContainer;
    [SerializeField] private LayerMask groundLayers = ~0;

    [Header("Slope & Angle Settings")]
    [Tooltip("0 = perfectly straight up, 0.35 = slightly angled with the slope, 1 = fully aligned to terrain slope.")]
    [Range(0f, 1f)]
    [SerializeField] private float slopeTiltAmount = 0.35f;

    [Tooltip("Randomly spin each placed tree around its trunk so trees don't look copy-pasted.")]
    [SerializeField] private bool randomYRotation = true;

    [Tooltip("Slight negative offset (e.g. -0.08) sinks the base slightly so trunks never float on steep slopes.")]
    [SerializeField] private float heightOffset = -0.08f;

    [Header("Random Tree Size")]
    [Tooltip("Give every placed tree a random height between Min and Max (1 = the prefab's own size).")]
    [SerializeField] private bool randomHeight = true;
    [SerializeField] private float minHeightScale = 0.8f;
    [SerializeField] private float maxHeightScale = 1.25f;
    [Tooltip("On: the trunk gets thicker/thinner with the height (keeps the tree's proportions).\nOff: width is picked separately between Min and Max Width.")]
    [SerializeField] private bool lockWidthToHeight = true;
    [SerializeField] private float minWidthScale = 0.9f;
    [SerializeField] private float maxWidthScale = 1.1f;

    [Header("Erase Settings (Hold Shift + Click)")]
    [SerializeField] private float eraseRadius = 2.5f;

    // Size of the NEXT tree, rolled ahead of time so the preview shows exactly what will be placed.
    private Vector3 nextScale = Vector3.one;
    private bool brushEnabled = false;
    private SerializedObject serializedWindow;
    private Vector2 scrollPos;

    [MenuItem("Tools/Tree Placement Brush")]
    public static void ShowWindow()
    {
        GetWindow<TreePlacementBrushWindow>("Tree Brush");
    }

    private void OnEnable()
    {
        serializedWindow = new SerializedObject(this);
        RollNextScale();
        SceneView.duringSceneGui += OnSceneGUI;
    }

    private void OnDisable()
    {
        brushEnabled = false;
        SceneView.duringSceneGui -= OnSceneGUI;
    }

    private void OnGUI()
    {
        serializedWindow.Update();

        // Big clear ON / OFF toggle button
        Color originalBg = GUI.backgroundColor;
        GUI.backgroundColor = brushEnabled ? new Color(0.3f, 0.85f, 0.4f) : new Color(0.85f, 0.35f, 0.35f);
        if (GUILayout.Button(brushEnabled ? "BRUSH ACTIVE (Press ESC to Stop)" : "START TREE BRUSH", GUILayout.Height(34)))
        {
            brushEnabled = !brushEnabled;
            SceneView.RepaintAll();
        }
        GUI.backgroundColor = originalBg;

        EditorGUILayout.HelpBox(
            "Left-Click: Place 1 tree\n" +
            "Shift + Left-Click: Erase nearest tree\n" +
            "Alt + Drag: Orbit camera normally\n" +
            "ESC: Exit brush mode",
            MessageType.Info
        );

        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);

        // Tree Prefab List with quick one-click selection
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Tree Prefabs", EditorStyles.boldLabel);

        for (int i = 0; i < treePrefabs.Count; i++)
        {
            EditorGUILayout.BeginHorizontal();

            bool isSelected = !pickRandomPrefab && selectedPrefabIndex == i;
            GUI.backgroundColor = isSelected ? new Color(0.35f, 0.85f, 0.45f) : originalBg;
            if (GUILayout.Button(isSelected ? "Active" : "Use", GUILayout.Width(52)))
            {
                selectedPrefabIndex = i;
                pickRandomPrefab = false;
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = originalBg;

            treePrefabs[i] = (GameObject)EditorGUILayout.ObjectField(treePrefabs[i], typeof(GameObject), false);

            if (GUILayout.Button("X", GUILayout.Width(24)))
            {
                treePrefabs.RemoveAt(i);
                selectedPrefabIndex = Mathf.Clamp(selectedPrefabIndex, 0, Mathf.Max(0, treePrefabs.Count - 1));
                EditorGUILayout.EndHorizontal();
                break;
            }

            EditorGUILayout.EndHorizontal();
        }

        if (GUILayout.Button("+ Add Tree Slot"))
        {
            treePrefabs.Add(null);
            selectedPrefabIndex = treePrefabs.Count - 1;
        }

        EditorGUILayout.Space(8);
        EditorGUILayout.PropertyField(serializedWindow.FindProperty("pickRandomPrefab"));

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Placement & Slope Settings", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(serializedWindow.FindProperty("parentContainer"));
        EditorGUILayout.PropertyField(serializedWindow.FindProperty("groundLayers"));
        EditorGUILayout.PropertyField(serializedWindow.FindProperty("slopeTiltAmount"));
        EditorGUILayout.PropertyField(serializedWindow.FindProperty("randomYRotation"));
        EditorGUILayout.PropertyField(serializedWindow.FindProperty("heightOffset"));

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Random Tree Size", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(serializedWindow.FindProperty("randomHeight"));
        using (new EditorGUI.DisabledScope(!randomHeight))
        {
            DrawRangeSlider("Height", "minHeightScale", "maxHeightScale", 0.3f, 3f);
            EditorGUILayout.PropertyField(serializedWindow.FindProperty("lockWidthToHeight"));
            using (new EditorGUI.DisabledScope(lockWidthToHeight))
            {
                DrawRangeSlider("Width", "minWidthScale", "maxWidthScale", 0.3f, 3f);
            }
        }
        if (EditorGUI.EndChangeCheck())
        {
            serializedWindow.ApplyModifiedProperties();
            RollNextScale();
        }

        EditorGUILayout.Space(8);
        EditorGUILayout.PropertyField(serializedWindow.FindProperty("eraseRadius"));

        EditorGUILayout.EndScrollView();

        serializedWindow.ApplyModifiedProperties();
    }

    /// <summary>Min/max slider with number boxes, for a size range.</summary>
    private void DrawRangeSlider(string label, string minProp, string maxProp, float limitMin, float limitMax)
    {
        SerializedProperty min = serializedWindow.FindProperty(minProp);
        SerializedProperty max = serializedWindow.FindProperty(maxProp);
        float lo = min.floatValue, hi = max.floatValue;

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.PrefixLabel(label);
        lo = EditorGUILayout.FloatField(lo, GUILayout.Width(44));
        EditorGUILayout.MinMaxSlider(ref lo, ref hi, limitMin, limitMax);
        hi = EditorGUILayout.FloatField(hi, GUILayout.Width(44));
        EditorGUILayout.EndHorizontal();

        lo = Mathf.Clamp(lo, 0.05f, limitMax);
        hi = Mathf.Clamp(hi, lo, Mathf.Max(lo, 10f));
        min.floatValue = Mathf.Round(lo * 100f) / 100f;
        max.floatValue = Mathf.Round(hi * 100f) / 100f;
    }

    /// <summary>
    /// Picks the size for the next tree. Width is the same on X and Z so round colliders (capsules,
    /// spheres) stay round; the tree's scripts read this scale to size its stump, drops and regrowth.
    /// </summary>
    private void RollNextScale()
    {
        if (!randomHeight)
        {
            nextScale = Vector3.one;
            return;
        }

        float h = Random.Range(Mathf.Min(minHeightScale, maxHeightScale), Mathf.Max(minHeightScale, maxHeightScale));
        float w = lockWidthToHeight
            ? h
            : Random.Range(Mathf.Min(minWidthScale, maxWidthScale), Mathf.Max(minWidthScale, maxWidthScale));
        nextScale = new Vector3(w, h, w);
    }

    private void OnSceneGUI(SceneView sceneView)
    {
        if (!brushEnabled) return;

        Event e = Event.current;

        // Press Escape to cleanly turn off brush mode
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            brushEnabled = false;
            Repaint();
            sceneView.Repaint();
            e.Use();
            return;
        }

        // Let Alt + Mouse still orbit/zoom the Scene camera normally
        if (e.alt) return;

        // Prevent Scene View box-selection while left-clicking to plant trees
        int controlId = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(controlId);
        }

        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        if (!TryRaycastGround(ray, out RaycastHit hit))
        {
            return;
        }

        bool isErasing = e.shift;

        // Blend straight up with the terrain surface normal so trees lean naturally on slopes
        Vector3 blendedUp = Vector3.Slerp(Vector3.up, hit.normal, slopeTiltAmount).normalized;
        float terrainSlopeDeg = Vector3.Angle(Vector3.up, hit.normal);
        float finalTiltDeg = Vector3.Angle(Vector3.up, blendedUp);

        if (isErasing)
        {
            DrawErasePreview(hit, out GameObject targetToErase);

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (targetToErase != null)
                {
                    Undo.DestroyObjectImmediate(targetToErase);
                }
                e.Use();
            }
        }
        else
        {
            DrawPlacePreview(hit, blendedUp, terrainSlopeDeg, finalTiltDeg);

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                PlaceSingleTree(hit.point, blendedUp);
                e.Use();
            }
        }

        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag)
        {
            sceneView.Repaint();
        }
    }

    private void DrawPlacePreview(RaycastHit hit, Vector3 blendedUp, float terrainSlopeDeg, float finalTiltDeg)
    {
        // Green circle on ground
        Handles.color = new Color(0.2f, 0.95f, 0.35f, 0.9f);
        Handles.DrawWireDisc(hit.point + hit.normal * 0.05f, hit.normal, 0.9f);

        // Preview line showing the exact angle the tree trunk will lean
        Handles.color = Color.cyan;
        Handles.DrawAAPolyLine(4f, hit.point, hit.point + blendedUp * (3.5f * nextScale.y));

        GameObject previewPrefab = GetPrefabToPlace(previewOnly: true);
        string prefabName = previewPrefab != null ? previewPrefab.name : "No Prefab Assigned";
        string sizeText = !randomHeight ? ""
            : lockWidthToHeight ? $" | Size: x{nextScale.y:0.00}"
            : $" | Height: x{nextScale.y:0.00} Width: x{nextScale.x:0.00}";
        string label = pickRandomPrefab
            ? $"Random Tree | Slope: {terrainSlopeDeg:F0}° (Tilt: {finalTiltDeg:F0}°){sizeText}"
            : $"{prefabName} | Slope: {terrainSlopeDeg:F0}° (Tilt: {finalTiltDeg:F0}°){sizeText}";

        Handles.Label(hit.point + Vector3.up * 1.2f, label);
    }

    private void DrawErasePreview(RaycastHit hit, out GameObject closestTree)
    {
        Handles.color = new Color(1f, 0.25f, 0.25f, 0.95f);
        Handles.DrawWireDisc(hit.point + hit.normal * 0.05f, hit.normal, eraseRadius);

        closestTree = FindClosestPlacedTree(hit.point, eraseRadius);
        if (closestTree != null)
        {
            Handles.DrawAAPolyLine(4f, hit.point, closestTree.transform.position + Vector3.up * 1.5f);
            Handles.Label(closestTree.transform.position + Vector3.up * 2f, $"Erase: {closestTree.name}");
        }
    }

    private void PlaceSingleTree(Vector3 groundPoint, Vector3 blendedUp)
    {
        GameObject prefab = GetPrefabToPlace(previewOnly: false);
        if (prefab == null)
        {
            Debug.LogWarning("Tree Brush: Add and select at least one tree prefab first.");
            return;
        }

        EnsureParentContainer();

        // Spin randomly around trunk first, then tilt trunk from Up to the blended slope direction
        Quaternion yawRot = randomYRotation ? Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) : Quaternion.identity;
        Quaternion slopeRot = Quaternion.FromToRotation(Vector3.up, blendedUp);
        Quaternion finalRot = slopeRot * yawRot;

        Vector3 spawnPos = groundPoint + Vector3.up * heightOffset;

        GameObject spawned = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        if (spawned == null)
        {
            spawned = Instantiate(prefab);
        }

        spawned.transform.SetPositionAndRotation(spawnPos, finalRot);
        // Random size goes on the ROOT only, on top of the prefab's own scale. Everything under it
        // (colliders, drop spawn points, LODs) scales with it; the tree scripts size the stump,
        // fallback drop heights, coconuts and the regrown tree from this scale.
        spawned.transform.localScale = Vector3.Scale(spawned.transform.localScale, nextScale);
        spawned.transform.SetParent(parentContainer, true);

        Undo.RegisterCreatedObjectUndo(spawned, "Place Tree");
        RollNextScale();
    }

    private GameObject GetPrefabToPlace(bool previewOnly)
    {
        List<GameObject> validPrefabs = new List<GameObject>();
        foreach (GameObject p in treePrefabs)
        {
            if (p != null) validPrefabs.Add(p);
        }

        if (validPrefabs.Count == 0) return null;

        if (pickRandomPrefab)
        {
            return previewOnly ? validPrefabs[0] : validPrefabs[Random.Range(0, validPrefabs.Count)];
        }

        if (selectedPrefabIndex >= 0 && selectedPrefabIndex < treePrefabs.Count && treePrefabs[selectedPrefabIndex] != null)
        {
            return treePrefabs[selectedPrefabIndex];
        }

        return validPrefabs[0];
    }

    private bool TryRaycastGround(Ray ray, out RaycastHit validHit)
    {
        RaycastHit[] hits = Physics.RaycastAll(ray, 5000f, groundLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit h in hits)
        {
            // Ignore already-placed trees or anchors so you never accidentally plant a tree on top of another tree
            if (h.collider.GetComponentInParent<TreeRegrowAnchor>() != null) continue;
            if (h.collider.GetComponentInParent<HarvestablePalmTree>() != null) continue;
            if (parentContainer != null && h.transform.IsChildOf(parentContainer)) continue;

            validHit = h;
            return true;
        }

        validHit = default;
        return false;
    }

    private GameObject FindClosestPlacedTree(Vector3 point, float maxRadius)
    {
        float bestDistSqr = maxRadius * maxRadius;
        GameObject closest = null;

        if (parentContainer != null)
        {
            for (int i = 0; i < parentContainer.childCount; i++)
            {
                Transform child = parentContainer.GetChild(i);
                float distSqr = (child.position - point).sqrMagnitude;
                if (distSqr <= bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    closest = child.gameObject;
                }
            }
        }
        else
        {
            foreach (TreeRegrowAnchor anchor in FindObjectsByType<TreeRegrowAnchor>(FindObjectsSortMode.None))
            {
                float distSqr = (anchor.transform.position - point).sqrMagnitude;
                if (distSqr <= bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    closest = anchor.gameObject;
                }
            }
        }

        return closest;
    }

    private void EnsureParentContainer()
    {
        if (parentContainer != null) return;

        GameObject existing = GameObject.Find("Painted_Trees");
        if (existing != null)
        {
            parentContainer = existing.transform;
            return;
        }

        GameObject container = new GameObject("Painted_Trees");
        Undo.RegisterCreatedObjectUndo(container, "Create Painted_Trees Container");
        parentContainer = container.transform;
    }
}