using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Terrain Slope Brush
///
/// A terrain brush that paints SLOPES instead of one flat height.
/// You set a top point (Shift + click), an angle and a direction. That defines an invisible tilted
/// surface; every stroke pulls the ground towards it. Paint along a whole shore and it all ends up
/// on the same even slope, no matter how many strokes it takes.
///
/// Directions:
///   Fixed   - straight slope going down one way (a straight beach). Ctrl + click sets "downhill" towards that point.
///   Radial  - slopes down in every direction from the top point (a round island / hill / crater edge).
///
/// The dots inside the brush show how close the ground is: green = done, red = too high, blue = too low.
/// </summary>
public class TerrainSlopeBrushWindow : EditorWindow
{
    enum DirectionMode { Fixed, Radial }
    enum PaintMode { RaiseAndLower, OnlyLower, OnlyRaise }

    // Brush
    bool painting;
    float radius = 8f;
    float strength = 0.5f;
    float hardness = 0.5f;
    PaintMode paintMode = PaintMode.RaiseAndLower;

    // Slope
    DirectionMode directionMode = DirectionMode.Fixed;
    float slopeAngle = 8f;          // degrees
    float downhillHeading = 180f;   // compass: 0 = +Z, 90 = +X
    float flatTopRadius = 0f;       // radial only: keep the top flat inside this radius
    bool hasTop;
    Vector3 topPoint;               // world
    bool clampBottom = true;
    float bottomHeight = -5f;       // world Y, slope stops here (e.g. the seabed)
    bool clampTop;
    float topLimit = 50f;

    // Display
    bool showDots = true;
    float doneTolerance = 0.15f;

    // Stroke state
    bool strokeActive;
    Vector3 lastStampPos;
    readonly HashSet<Terrain> touched = new HashSet<Terrain>();
    Vector3 cursorPos;
    bool cursorOnTerrain;
    Terrain cursorTerrain;
    Vector2 scroll;

    [MenuItem("Tools/Terrain Slope Brush")]
    static void Open()
    {
        var w = GetWindow<TerrainSlopeBrushWindow>("Slope Brush");
        w.minSize = new Vector2(300, 420);
    }

    void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGUI;
    }

    void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        FinishStroke();
    }

    // ------------------------------------------------------------------ Window

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.Space();
        var oldColor = GUI.backgroundColor;
        GUI.backgroundColor = painting ? new Color(0.5f, 1f, 0.5f) : Color.white;
        if (GUILayout.Button(painting ? "PAINTING ON  (click to stop)" : "Start Painting", GUILayout.Height(32)))
        {
            painting = !painting;
            SceneView.RepaintAll();
        }
        GUI.backgroundColor = oldColor;

        EditorGUILayout.HelpBox(
            "1. Shift + click the terrain where the slope should START (the top).\n" +
            "2. Fixed: Ctrl + click a point further down to aim the slope (or type the direction).\n" +
            "3. Hold left mouse and paint. Dots: green = done, red = too high, blue = too low.\n" +
            "[ and ] change the brush size.",
            MessageType.Info);

        EditorGUILayout.LabelField("Slope", EditorStyles.boldLabel);
        directionMode = (DirectionMode)EditorGUILayout.EnumPopup(new GUIContent("Direction",
            "Fixed = one straight direction (a straight beach). Radial = down in every direction from the top point (round island)."), directionMode);
        slopeAngle = EditorGUILayout.Slider(new GUIContent("Angle (degrees)", "How steep. Beaches are usually 3-10, hills 15-30."), slopeAngle, 0.5f, 60f);
        float rise = Mathf.Tan(slopeAngle * Mathf.Deg2Rad);
        EditorGUILayout.LabelField(" ", $"drops {rise:0.00} m every 1 m  ( {rise * 10f:0.0} m per 10 m )", EditorStyles.miniLabel);

        if (directionMode == DirectionMode.Fixed)
            downhillHeading = EditorGUILayout.Slider(new GUIContent("Downhill Direction",
                "Which way the ground goes DOWN, like a compass seen from above: 0 = +Z (blue), 90 = +X (red), 180 = -Z, 270 = -X."),
                downhillHeading, 0f, 360f);
        else
            flatTopRadius = EditorGUILayout.FloatField(new GUIContent("Flat Top Radius (m)",
                "Inside this distance from the top point the ground stays flat at the top height."), Mathf.Max(0f, flatTopRadius));

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PrefixLabel("Top Point");
            if (hasTop) topPoint = EditorGUILayout.Vector3Field(GUIContent.none, topPoint);
            else EditorGUILayout.LabelField("not set: Shift + click the terrain", EditorStyles.miniLabel);
        }

        clampBottom = EditorGUILayout.Toggle(new GUIContent("Stop At Bottom Height", "The slope flattens out at this height (e.g. the sea floor)."), clampBottom);
        if (clampBottom) bottomHeight = EditorGUILayout.FloatField("   Bottom Height (world Y)", bottomHeight);
        clampTop = EditorGUILayout.Toggle(new GUIContent("Stop At Top Height", "The slope never goes above this height."), clampTop);
        if (clampTop) topLimit = EditorGUILayout.FloatField("   Top Height (world Y)", topLimit);

        var ocean = Object.FindAnyObjectByType<OceanSurface>();
        if (ocean != null && GUILayout.Button("Use Ocean Seabed As Bottom Height"))
        {
            clampBottom = true;
            bottomHeight = ocean.SeaLevel - ocean.depth;
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Brush", EditorStyles.boldLabel);
        radius = EditorGUILayout.Slider("Size (radius, m)", radius, 0.5f, 100f);
        strength = EditorGUILayout.Slider(new GUIContent("Strength", "How fast the ground moves to the slope. 1 = straight there."), strength, 0.01f, 1f);
        hardness = EditorGUILayout.Slider(new GUIContent("Hardness", "0 = very soft edge, 1 = hard edge."), hardness, 0f, 1f);
        paintMode = (PaintMode)EditorGUILayout.EnumPopup(new GUIContent("Mode",
            "Raise And Lower = fit the slope exactly. Only Lower = cut down, never build up. Only Raise = build up, never dig."), paintMode);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Display", EditorStyles.boldLabel);
        showDots = EditorGUILayout.Toggle("Show Done / High / Low Dots", showDots);
        doneTolerance = EditorGUILayout.Slider(new GUIContent("Counts As Done Within (m)"), doneTolerance, 0.02f, 1f);

        if (hasTop && GUILayout.Button("Clear Top Point")) { hasTop = false; SceneView.RepaintAll(); }

        EditorGUILayout.EndScrollView();

        if (GUI.changed) SceneView.RepaintAll();
    }

    // ------------------------------------------------------------------ The slope

    Vector2 DownhillDir => Rotate(downhillHeading);

    static Vector2 Rotate(float heading)
    {
        float r = heading * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(r), Mathf.Cos(r));
    }

    /// <summary>Height (world Y) the slope wants at this x/z.</summary>
    float TargetHeight(float x, float z)
    {
        float tan = Mathf.Tan(slopeAngle * Mathf.Deg2Rad);
        Vector2 d = new Vector2(x - topPoint.x, z - topPoint.z);
        float along = directionMode == DirectionMode.Fixed
            ? Vector2.Dot(d, DownhillDir)
            : Mathf.Max(0f, d.magnitude - flatTopRadius);
        float h = topPoint.y - tan * along;
        if (clampBottom) h = Mathf.Max(h, bottomHeight);
        if (clampTop) h = Mathf.Min(h, topLimit);
        return h;
    }

    // ------------------------------------------------------------------ Scene view

    void OnSceneGUI(SceneView view)
    {
        Event e = Event.current;
        if (!painting) return;

        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id); // stop clicks selecting things

        // Brush size keys
        if (e.type == EventType.KeyDown)
        {
            if (e.keyCode == KeyCode.LeftBracket) { radius = Mathf.Max(0.5f, radius * 0.85f); e.Use(); Repaint(); }
            if (e.keyCode == KeyCode.RightBracket) { radius = Mathf.Min(100f, radius / 0.85f); e.Use(); Repaint(); }
            if (e.keyCode == KeyCode.Escape) { painting = false; e.Use(); Repaint(); }
        }

        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag || e.type == EventType.MouseDown || e.type == EventType.Repaint)
            cursorOnTerrain = RaycastTerrain(HandleUtility.GUIPointToWorldRay(e.mousePosition), out cursorPos, out cursorTerrain);

        if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && cursorOnTerrain)
        {
            if (e.shift)
            {
                topPoint = cursorPos;
                hasTop = true;
                e.Use(); Repaint();
            }
            else if (e.control || e.command)
            {
                if (hasTop)
                {
                    Vector2 d = new Vector2(cursorPos.x - topPoint.x, cursorPos.z - topPoint.z);
                    if (d.sqrMagnitude > 0.01f)
                    {
                        downhillHeading = (Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg + 360f) % 360f;
                        directionMode = DirectionMode.Fixed;
                    }
                }
                e.Use(); Repaint();
            }
            else if (hasTop)
            {
                strokeActive = true;
                touched.Clear();
                Stamp(cursorPos);
                lastStampPos = cursorPos;
                e.Use();
            }
            else
            {
                ShowNotification(new GUIContent("Shift + click the terrain first to set the top of the slope"));
                e.Use();
            }
        }
        else if (e.type == EventType.MouseDrag && e.button == 0 && strokeActive && cursorOnTerrain)
        {
            // Stamp every so often along the drag so fast strokes don't skip
            float spacing = Mathf.Max(0.1f, radius * 0.2f);
            Vector3 from = lastStampPos;
            float dist = Vector3.Distance(from, cursorPos);
            int steps = Mathf.Min(50, Mathf.FloorToInt(dist / spacing));
            for (int s = 1; s <= steps; s++)
            {
                Vector3 p = Vector3.Lerp(from, cursorPos, s * spacing / dist);
                Stamp(p);
                lastStampPos = p;
            }
            e.Use();
        }
        else if ((e.type == EventType.MouseUp && e.button == 0) || e.type == EventType.MouseLeaveWindow)
        {
            if (strokeActive) { FinishStroke(); e.Use(); }
        }

        if (e.type == EventType.Repaint) DrawPreview();
        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag) view.Repaint();
    }

    void DrawPreview()
    {
        // Top point + direction
        if (hasTop)
        {
            float s = HandleUtility.GetHandleSize(topPoint) * 0.15f;
            Handles.color = Color.yellow;
            Handles.SphereHandleCap(0, topPoint, Quaternion.identity, s, EventType.Repaint);
            Handles.Label(topPoint + Vector3.up * s * 2f, $"  Top  ({topPoint.y:0.00} m)", EditorStyles.whiteBoldLabel);
            if (directionMode == DirectionMode.Fixed)
            {
                Vector2 dd = DownhillDir;
                Vector3 dir = new Vector3(dd.x, 0f, dd.y);
                float len = Mathf.Max(radius * 2f, 10f);
                Vector3 end = topPoint + dir * len;
                end.y = TargetHeight(end.x, end.z);
                Handles.DrawAAPolyLine(4f, topPoint, end);
                Handles.ConeHandleCap(0, end, Quaternion.LookRotation(end - topPoint), s * 2f, EventType.Repaint);
            }
            else
            {
                Handles.DrawWireDisc(new Vector3(topPoint.x, topPoint.y, topPoint.z), Vector3.up, Mathf.Max(flatTopRadius, 0.5f));
            }
        }

        if (!cursorOnTerrain) return;

        // Brush circle
        Handles.color = new Color(1f, 1f, 1f, 0.9f);
        DrawTerrainCircle(cursorPos, radius);
        Handles.color = new Color(1f, 1f, 1f, 0.35f);
        DrawTerrainCircle(cursorPos, radius * Mathf.Lerp(0.2f, 0.95f, hardness));

        string info = $"Ground {cursorPos.y:0.00} m";
        if (cursorTerrain != null)
        {
            var td = cursorTerrain.terrainData;
            Vector3 local = cursorPos - cursorTerrain.transform.position;
            float steep = td.GetSteepness(local.x / td.size.x, local.z / td.size.z);
            info += $"   slope {steep:0.0}°";
        }

        if (hasTop)
        {
            float target = TargetHeight(cursorPos.x, cursorPos.z);
            float diff = cursorPos.y - target;
            info += $"\nTarget {target:0.00} m   " + (Mathf.Abs(diff) <= doneTolerance ? "DONE" : diff > 0 ? $"{diff:0.00} m too high" : $"{-diff:0.00} m too low");

            // Done / too high / too low dots across the brush
            if (showDots)
            {
                const int n = 13;
                float dotSize = radius / n * 0.35f;
                for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                {
                    float ox = (ix / (n - 1f) * 2f - 1f) * radius;
                    float oz = (iz / (n - 1f) * 2f - 1f) * radius;
                    if (ox * ox + oz * oz > radius * radius) continue;
                    float x = cursorPos.x + ox, z = cursorPos.z + oz;
                    if (!SampleGround(x, z, out float ground)) continue;
                    float d = ground - TargetHeight(x, z);
                    Color c = Mathf.Abs(d) <= doneTolerance ? new Color(0.2f, 1f, 0.3f)
                            : d > 0 ? Color.Lerp(new Color(1f, 0.6f, 0.4f), Color.red, Mathf.Clamp01(d / 2f))
                                    : Color.Lerp(new Color(0.5f, 0.7f, 1f), Color.blue, Mathf.Clamp01(-d / 2f));
                    Handles.color = c;
                    Vector3 p = new Vector3(x, ground + 0.05f, z);
                    Handles.DotHandleCap(0, p, Quaternion.identity, Mathf.Min(dotSize, HandleUtility.GetHandleSize(p) * 0.03f), EventType.Repaint);
                }
            }
        }

        Handles.BeginGUI();
        Vector2 gp = HandleUtility.WorldToGUIPoint(cursorPos);
        GUI.Label(new Rect(gp.x + 18, gp.y + 10, 260, 40), info, EditorStyles.helpBox);
        Handles.EndGUI();
    }

    void DrawTerrainCircle(Vector3 center, float r)
    {
        const int seg = 48;
        var pts = new Vector3[seg + 1];
        for (int i = 0; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            float x = center.x + Mathf.Cos(a) * r, z = center.z + Mathf.Sin(a) * r;
            pts[i] = new Vector3(x, SampleGround(x, z, out float h) ? h + 0.05f : center.y, z);
        }
        Handles.DrawAAPolyLine(2f, pts);
    }

    // ------------------------------------------------------------------ Painting

    void Stamp(Vector3 center)
    {
        foreach (Terrain t in Terrain.activeTerrains)
        {
            if (t == null) continue;
            var td = t.terrainData;
            Vector3 tp = t.transform.position;
            Vector3 size = td.size;
            int res = td.heightmapResolution;

            // Brush area in heightmap samples
            int x0 = Mathf.FloorToInt((center.x - radius - tp.x) / size.x * (res - 1));
            int x1 = Mathf.CeilToInt((center.x + radius - tp.x) / size.x * (res - 1));
            int z0 = Mathf.FloorToInt((center.z - radius - tp.z) / size.z * (res - 1));
            int z1 = Mathf.CeilToInt((center.z + radius - tp.z) / size.z * (res - 1));
            x0 = Mathf.Max(0, x0); z0 = Mathf.Max(0, z0);
            x1 = Mathf.Min(res - 1, x1); z1 = Mathf.Min(res - 1, z1);
            if (x1 < x0 || z1 < z0) continue; // brush not on this terrain

            if (touched.Add(t)) Undo.RegisterCompleteObjectUndo(td, "Slope Brush");

            int w = x1 - x0 + 1, h = z1 - z0 + 1;
            float[,] heights = td.GetHeights(x0, z0, w, h);
            float inner = Mathf.Lerp(0.05f, 0.95f, hardness);

            for (int iz = 0; iz < h; iz++)
            for (int ix = 0; ix < w; ix++)
            {
                float wx = tp.x + (x0 + ix) / (float)(res - 1) * size.x;
                float wz = tp.z + (z0 + iz) / (float)(res - 1) * size.z;
                float dist = Mathf.Sqrt((wx - center.x) * (wx - center.x) + (wz - center.z) * (wz - center.z)) / radius;
                if (dist >= 1f) continue;

                // 1 in the middle, soft towards the edge
                float falloff = dist <= inner ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (dist - inner) / (1f - inner));
                float target01 = Mathf.Clamp01((TargetHeight(wx, wz) - tp.y) / size.y);
                float current = heights[iz, ix];
                float next = Mathf.Lerp(current, target01, falloff * strength);
                if (paintMode == PaintMode.OnlyLower) next = Mathf.Min(current, next);
                if (paintMode == PaintMode.OnlyRaise) next = Mathf.Max(current, next);
                heights[iz, ix] = next;
            }
            td.SetHeightsDelayLOD(x0, z0, heights);
        }
    }

    void FinishStroke()
    {
        if (!strokeActive) return;
        strokeActive = false;
        foreach (Terrain t in touched)
        {
            if (t == null) continue;
            t.terrainData.SyncHeightmap();
            EditorUtility.SetDirty(t.terrainData);
        }
        touched.Clear();
    }

    // ------------------------------------------------------------------ Helpers

    static bool RaycastTerrain(Ray ray, out Vector3 point, out Terrain terrain)
    {
        point = default;
        terrain = null;
        float best = float.MaxValue;
        foreach (Terrain t in Terrain.activeTerrains)
        {
            if (t == null) continue;
            var col = t.GetComponent<TerrainCollider>();
            if (col == null || !col.enabled) continue;
            if (col.Raycast(ray, out RaycastHit hit, 100000f) && hit.distance < best)
            {
                best = hit.distance;
                point = hit.point;
                terrain = t;
            }
        }
        return terrain != null;
    }

    static bool SampleGround(float x, float z, out float height)
    {
        foreach (Terrain t in Terrain.activeTerrains)
        {
            if (t == null) continue;
            Vector3 tp = t.transform.position, size = t.terrainData.size;
            if (x < tp.x || z < tp.z || x > tp.x + size.x || z > tp.z + size.z) continue;
            height = t.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
            return true;
        }
        height = 0f;
        return false;
    }
}
