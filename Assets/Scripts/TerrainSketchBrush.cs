using System;
using System.Collections.Generic;
using UnityEngine;

public class TerrainSketchBrush : MonoBehaviour
{
    [Serializable]
    public class SketchStroke
    {
        public Color color = Color.cyan;
        public List<Vector3> points = new List<Vector3>();
    }

    [Header("Brush Settings")]
    [Tooltip("Enable to draw by Left-Click dragging in the Scene view (or hold Shift + Left-Drag anytime).")]
    public bool paintMode = true;

    [Tooltip("Keep strokes visible in the Scene view even when another object (like your Terrain) is selected.")]
    public bool alwaysShowInScene = true;

    [Tooltip("Color applied to the next stroke you draw.")]
    public Color brushColor = Color.green;

    [Tooltip("Visual thickness of the drawn line in the Scene view.")]
    [Range(1f, 10f)]
    public float lineThickness = 4f;

    [Tooltip("Minimum distance (meters) moved before recording a new point. Lower = smoother curves.")]
    [Range(0.05f, 3f)]
    public float pointSpacing = 0.25f;

    [Tooltip("Tiny offset above ground to prevent clipping underneath terrain. Set to 0 for exact surface.")]
    [Range(0f, 0.2f)]
    public float surfaceOffset = 0.01f;

    [Header("Target Terrain (Optional)")]
    [Tooltip("Leave empty to raycast against any collider, or assign your Terrain to snap strictly to it.")]
    public Terrain targetTerrain;

    [Header("Auto Border Colliders")]
    [Tooltip("ON: every visible stroke (any color) becomes a wall. OFF: only strokes matching Border Color.")]
    public bool useAllVisibleStrokes = true;

    [Tooltip("Stroke color treated as map borders when Use All Visible Strokes is off.")]
    public Color borderColor = Color.white;

    [Tooltip("Color tolerance when matching border strokes (0.15 handles slight color picker variations).")]
    [Range(0.01f, 0.6f)]
    public float colorTolerance = 0.15f;

    [Tooltip("Height of each generated border BoxCollider (meters).")]
    [Range(0.5f, 30f)]
    public float wallHeight = 6f;

    [Tooltip("Thickness (depth) of each generated border BoxCollider (meters).")]
    [Range(0.1f, 10f)]
    public float wallThickness = 1.5f;

    [Tooltip("Skips tiny segments shorter than this distance (meters) to avoid overlapping micro-colliders.")]
    [Range(0.05f, 5f)]
    public float minSegmentLength = 0.5f;

    [HideInInspector]
    public List<SketchStroke> strokes = new List<SketchStroke>();

    [NonSerialized]
    public SketchStroke activeStroke;

    private const string BorderContainerName = "Generated_Map_Borders";

    public void ClearAllStrokes()
    {
        strokes.Clear();
        activeStroke = null;
    }

    public void UndoLastStroke()
    {
        if (strokes.Count > 0)
        {
            strokes.RemoveAt(strokes.Count - 1);
        }
    }

    public int GenerateBorderColliders(Func<Vector3, Vector3> snapToSurface)
    {
        ClearGeneratedBorders();

        Transform container = GetOrCreateBorderContainer();
        int segmentCount = 0;
        int matchedStrokes = 0;

        for (int s = 0; s < strokes.Count; s++)
        {
            SketchStroke stroke = strokes[s];
            if (stroke == null || stroke.points == null || stroke.points.Count < 2) continue;
            if (useAllVisibleStrokes) { if (stroke.color.a < 0.1f) continue; }
            else if (!IsMatchingColor(stroke.color, borderColor, colorTolerance)) continue;

            matchedStrokes++;

            Vector3 previousPoint = snapToSurface != null ? snapToSurface(stroke.points[0]) : stroke.points[0];

            for (int p = 1; p < stroke.points.Count; p++)
            {
                Vector3 rawPt = stroke.points[p];
                Vector3 currentPoint = snapToSurface != null ? snapToSurface(rawPt) : rawPt;
                float dist = Vector3.Distance(previousPoint, currentPoint);

                if (dist < minSegmentLength)
                {
                    continue;
                }

                CreateWallSegment(container, previousPoint, currentPoint, segmentCount);
                segmentCount++;
                previousPoint = currentPoint;
            }

            // close the stroke's tail if the last points were shorter than Min Segment Length
            Vector3 last = snapToSurface != null ? snapToSurface(stroke.points[stroke.points.Count - 1]) : stroke.points[stroke.points.Count - 1];
            if (Vector3.Distance(previousPoint, last) > 0.05f)
            {
                CreateWallSegment(container, previousPoint, last, segmentCount);
                segmentCount++;
            }
        }

        Debug.Log($"TerrainSketchBrush: Total strokes={strokes.Count}, Matched border strokes={matchedStrokes}, Created walls={segmentCount}");
        return segmentCount;
    }

    public void ClearGeneratedBorders()
    {
        Transform existing = transform.Find(BorderContainerName);
        if (existing != null)
        {
            DestroyImmediate(existing.gameObject);
        }
    }

    private Transform GetOrCreateBorderContainer()
    {
        Transform existing = transform.Find(BorderContainerName);
        if (existing != null)
        {
            return existing;
        }

        GameObject go = new GameObject(BorderContainerName);
        go.transform.SetParent(transform, false);
        return go.transform;
    }

    private void CreateWallSegment(Transform parent, Vector3 startPos, Vector3 endPos, int index)
    {
        Vector3 delta = endPos - startPos;
        float length = delta.magnitude;
        if (length <= 0.001f) return;

        GameObject seg = new GameObject($"Border_Wall_{index:000}");
        seg.transform.SetParent(parent, true);

        // bottom sits 1 m under the lower end (no gap on slopes), top is Wall Height above the higher end
        float bottom = Mathf.Min(startPos.y, endPos.y) - 1f;
        float top = Mathf.Max(startPos.y, endPos.y);
        // in the sea / a lake: measure Wall Height from the water surface, so swimmers can't pass over the wall
        if (PlayerSwimming.TryGetSurface(startPos, out float s1)) top = Mathf.Max(top, s1);
        if (PlayerSwimming.TryGetSurface(endPos, out float s2)) top = Mathf.Max(top, s2);
        top += wallHeight;
        Vector3 midpoint = (startPos + endPos) * 0.5f;
        seg.transform.position = new Vector3(midpoint.x, (bottom + top) * 0.5f, midpoint.z);

        Vector3 flatDir = new Vector3(delta.x, 0f, delta.z);
        if (flatDir.sqrMagnitude > 0.0001f)
        {
            seg.transform.rotation = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
        }

        // flat length plus one wall thickness, so neighbouring pieces overlap at bends instead of leaving gaps
        BoxCollider box = seg.AddComponent<BoxCollider>();
        box.size = new Vector3(wallThickness, top - bottom, flatDir.magnitude + wallThickness);
    }

    private static bool IsMatchingColor(Color a, Color b, float tolerance)
    {
        if (b.r > 0.85f && b.g > 0.85f && b.b > 0.85f)
        {
            float maxC = Mathf.Max(a.r, Mathf.Max(a.g, a.b));
            float minC = Mathf.Min(a.r, Mathf.Min(a.g, a.b));
            if (maxC > 0.7f && (maxC - minC) <= Mathf.Max(0.25f, tolerance))
            {
                return true;
            }
        }

        float diff = Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
        return diff <= Mathf.Max(0.35f, tolerance * 3f);
    }
}