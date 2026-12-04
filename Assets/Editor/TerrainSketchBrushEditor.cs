using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(TerrainSketchBrush))]
public class TerrainSketchBrushEditor : Editor
{
    private static bool globalHookRegistered;
    private bool isDrawing;

    [InitializeOnLoadMethod]
    private static void InitGlobalSceneDrawer()
    {
        if (!globalHookRegistered)
        {
            SceneView.duringSceneGui += OnGlobalSceneGUI;
            globalHookRegistered = true;
        }
    }

    void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGUI;
    }

    void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
    }

    private static void OnGlobalSceneGUI(SceneView sceneView)
    {
        TerrainSketchBrush[] brushes = Object.FindObjectsByType<TerrainSketchBrush>(FindObjectsSortMode.None);
        if (brushes == null || brushes.Length == 0) return;

        for (int b = 0; b < brushes.Length; b++)
        {
            TerrainSketchBrush brush = brushes[b];
            if (brush == null || !brush.gameObject.activeInHierarchy) continue;

            // Selected brush is drawn by OnSceneGUI; when deselected, only draw if Always Show In Scene is ON
            if (Selection.activeGameObject == brush.gameObject) continue;
            if (!brush.alwaysShowInScene) continue;

            for (int i = 0; i < brush.strokes.Count; i++)
            {
                DrawStrokeStatic(brush, brush.strokes[i]);
            }
        }
    }

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        TerrainSketchBrush brush = (TerrainSketchBrush)target;

        EditorGUILayout.Space(6);
        string buttonLabel = brush.alwaysShowInScene
            ? "Keep Visible After Deselect: ON (Click to Turn OFF)"
            : "Keep Visible After Deselect: OFF (Click to Turn ON)";

        if (GUILayout.Button(buttonLabel))
        {
            Undo.RecordObject(brush, "Toggle Keep Visible After Deselect");
            brush.alwaysShowInScene = !brush.alwaysShowInScene;
            SceneView.RepaintAll();
        }

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField($"Strokes Drawn: {brush.strokes.Count}", EditorStyles.miniBoldLabel);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Undo Last Stroke"))
        {
            Undo.RecordObject(brush, "Undo Terrain Sketch Stroke");
            brush.UndoLastStroke();
            SceneView.RepaintAll();
        }
        if (GUILayout.Button("Clear All"))
        {
            Undo.RecordObject(brush, "Clear Terrain Sketch Strokes");
            brush.ClearAllStrokes();
            SceneView.RepaintAll();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Border Colliders", EditorStyles.miniBoldLabel);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Generate Border Colliders"))
        {
            Undo.RegisterFullObjectHierarchyUndo(brush.gameObject, "Generate Border Colliders");
            int created = brush.GenerateBorderColliders(pt => SnapPointStatic(brush, pt));
            Debug.Log($"TerrainSketchBrush: Generated {created} border collider segments.");
            SceneView.RepaintAll();
        }
        if (GUILayout.Button("Clear Borders"))
        {
            Undo.RegisterFullObjectHierarchyUndo(brush.gameObject, "Clear Border Colliders");
            brush.ClearGeneratedBorders();
            SceneView.RepaintAll();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.HelpBox(
            "How to draw:\n" +
            "• Left-Click & drag on terrain (or hold Shift + Left-Drag).\n" +
            "• Sketches always show while Terrain_Brush is selected.\n" +
            "• Tick Always Show In Scene (or toggle the button) to keep them visible after deselecting Terrain_Brush; untick to hide on deselect.",
            MessageType.Info
        );
    }

    private void OnSceneGUI(SceneView sceneView)
    {
        if (target == null) return;
        TerrainSketchBrush brush = (TerrainSketchBrush)target;
        if (brush == null || !brush.gameObject.activeInHierarchy) return;

        // Always draw while Terrain_Brush is selected, or if alwaysShowInScene is enabled
        if (Selection.activeGameObject == brush.gameObject || brush.alwaysShowInScene)
        {
            for (int i = 0; i < brush.strokes.Count; i++)
            {
                DrawStrokeStatic(brush, brush.strokes[i]);
            }

            if (isDrawing && brush.activeStroke != null)
            {
                DrawStrokeStatic(brush, brush.activeStroke);
            }
        }

        // Only allow painting/input when Terrain_Brush is actually selected
        if (Selection.activeGameObject != brush.gameObject)
        {
            if (isDrawing) FinishStroke(brush);
            return;
        }

        Event e = Event.current;
        bool wantsToPaint = brush.paintMode || e.shift;

        if (!wantsToPaint)
        {
            if (isDrawing) FinishStroke(brush);
            return;
        }

        if (e.alt) return;

        int controlId = GUIUtility.GetControlID(FocusType.Passive);

        if (e.type == EventType.MouseDown && e.button == 0)
        {
            if (TryGetTerrainHitPoint(brush, e.mousePosition, out Vector3 hitPoint))
            {
                Undo.RecordObject(brush, "Draw Terrain Stroke");
                isDrawing = true;
                brush.activeStroke = new TerrainSketchBrush.SketchStroke
                {
                    color = brush.brushColor
                };
                brush.activeStroke.points.Add(hitPoint);

                GUIUtility.hotControl = controlId;
                e.Use();
                sceneView.Repaint();
            }
        }
        else if (e.type == EventType.MouseDrag && e.button == 0 && isDrawing && brush.activeStroke != null)
        {
            if (TryGetTerrainHitPoint(brush, e.mousePosition, out Vector3 hitPoint))
            {
                List<Vector3> pts = brush.activeStroke.points;
                if (pts.Count == 0 || Vector3.Distance(pts[pts.Count - 1], hitPoint) >= brush.pointSpacing)
                {
                    pts.Add(hitPoint);
                    e.Use();
                    sceneView.Repaint();
                }
            }
        }
        else if ((e.type == EventType.MouseUp && e.button == 0) && isDrawing)
        {
            FinishStroke(brush);
            if (GUIUtility.hotControl == controlId)
            {
                GUIUtility.hotControl = 0;
            }
            e.Use();
            sceneView.Repaint();
        }
    }

    private void FinishStroke(TerrainSketchBrush brush)
    {
        isDrawing = false;
        if (brush.activeStroke != null && brush.activeStroke.points.Count >= 2)
        {
            brush.strokes.Add(brush.activeStroke);
        }
        brush.activeStroke = null;
    }

    private static void DrawStrokeStatic(TerrainSketchBrush brush, TerrainSketchBrush.SketchStroke stroke)
    {
        if (stroke == null || stroke.points == null || stroke.points.Count < 2) return;

        Handles.color = stroke.color;

        for (int i = 0; i < stroke.points.Count - 1; i++)
        {
            Vector3 p1 = SnapPointStatic(brush, stroke.points[i]);
            Vector3 p2 = SnapPointStatic(brush, stroke.points[i + 1]);
            Handles.DrawAAPolyLine(brush.lineThickness, p1, p2);
        }
    }

    private static Vector3 SnapPointStatic(TerrainSketchBrush brush, Vector3 worldPos)
    {
        if (brush.targetTerrain != null)
        {
            float y = brush.targetTerrain.SampleHeight(worldPos) + brush.targetTerrain.transform.position.y;
            return new Vector3(worldPos.x, y + brush.surfaceOffset, worldPos.z);
        }

        Vector3 origin = new Vector3(worldPos.x, worldPos.y + 100f, worldPos.z);
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 250f))
        {
            return hit.point + Vector3.up * brush.surfaceOffset;
        }

        return worldPos;
    }

    private bool TryGetTerrainHitPoint(TerrainSketchBrush brush, Vector2 guiPos, out Vector3 hitPoint)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(guiPos);

        if (brush.targetTerrain != null)
        {
            Collider terrainCol = brush.targetTerrain.GetComponent<Collider>();
            if (terrainCol != null && terrainCol.Raycast(ray, out RaycastHit terrainHit, 2000f))
            {
                hitPoint = terrainHit.point + Vector3.up * brush.surfaceOffset;
                return true;
            }
        }

        if (Physics.Raycast(ray, out RaycastHit hit, 2000f))
        {
            hitPoint = hit.point + Vector3.up * brush.surfaceOffset;
            return true;
        }

        hitPoint = Vector3.zero;
        return false;
    }
}