using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public class AngledPanelGraphic : MaskableGraphic
{
    [Header("Corner Cut Sizes (Pixels)")]
    [Tooltip("Cuts the bottom-right corner inward to create the slanted header tab.")]
    public float bottomRightSlant = 0f;

    [Tooltip("Cuts the bottom-left corner at a 45-degree chamfer for the details panel.")]
    public float bottomLeftChamfer = 0f;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = GetPixelAdjustedRect();
        float xMin = rect.xMin;
        float xMax = rect.xMax;
        float yMin = rect.yMin;
        float yMax = rect.yMax;

        float blCut = Mathf.Clamp(bottomLeftChamfer, 0f, Mathf.Min(rect.width, rect.height));
        float brCut = Mathf.Clamp(bottomRightSlant, 0f, rect.width);

        // Define polygon vertices clockwise starting from top-left
        Vector2 topLeft = new Vector2(xMin, yMax);
        Vector2 topRight = new Vector2(xMax, yMax);
        Vector2 bottomRight = new Vector2(xMax - brCut, yMin);
        Vector2 bottomLeftRightEdge = new Vector2(xMin + blCut, yMin);
        Vector2 bottomLeftTopEdge = new Vector2(xMin, yMin + blCut);

        UIVertex vert = UIVertex.simpleVert;
        vert.color = color;

        vert.position = topLeft; vh.AddVert(vert);               // 0
        vert.position = topRight; vh.AddVert(vert);              // 1
        vert.position = bottomRight; vh.AddVert(vert);           // 2
        vert.position = bottomLeftRightEdge; vh.AddVert(vert);   // 3
        vert.position = bottomLeftTopEdge; vh.AddVert(vert);     // 4

        vh.AddTriangle(0, 1, 2);
        vh.AddTriangle(0, 2, 3);
        vh.AddTriangle(0, 3, 4);
    }
}