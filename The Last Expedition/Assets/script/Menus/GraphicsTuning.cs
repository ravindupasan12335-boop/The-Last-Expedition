using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The numbers behind the "View Distance" and "Depth of Field" graphics settings, editable in the Inspector:
/// Resources/GraphicsTuning.asset (Tools > The Last Expedition > Settings > Graphics Tuning selects / creates it).
/// Changes show the next time settings are applied (opening and closing Settings, or a preset change).
/// Every array has one entry per level: View Distance = Low, Medium, High, Ultra; Depth of Field = Low, Medium, High (Off = none).
/// </summary>
[CreateAssetMenu(menuName = "The Last Expedition/Graphics Tuning", fileName = "GraphicsTuning")]
public class GraphicsTuning : ScriptableObject
{
    [Header("View Distance  (Low, Medium, High, Ultra)")]
    [Tooltip("How far the player's camera draws anything (metres). The map is 1000 m across; fog hides the far edge.")]
    public float[] cameraFarClip = { 600f, 750f, 900f, 1000f };
    [Tooltip("LOD distance multiplier: higher = trees, bushes and buildings keep their detail and stay visible farther (more GPU/CPU).")]
    public float[] lodBias = { 1f, 1.15f, 1.5f, 2.2f };
    [Tooltip("How far Unity terrain trees are drawn (metres).")]
    public float[] terrainTreeDistance = { 150f, 200f, 250f, 400f };

    [Header("Depth of Field  (Low, Medium, High)")]
    [Tooltip("Gaussian = soft distance blur, cheap. Bokeh = photographic blur around a focus distance, costs more GPU.")]
    public DepthOfFieldMode[] mode = { DepthOfFieldMode.Gaussian, DepthOfFieldMode.Gaussian, DepthOfFieldMode.Bokeh };
    [Tooltip("Gaussian: distance (m) where the blur starts.")]
    public float[] blurStart = { 120f, 70f, 45f };
    [Tooltip("Gaussian: distance (m) where the blur is at full strength.")]
    public float[] blurEnd = { 400f, 260f, 180f };
    [Tooltip("Gaussian: blur strength (0.5 - 1.5).")]
    public float[] blurRadius = { 0.6f, 1f, 1.3f };
    [Tooltip("Bokeh: distance (m) that stays sharp.")]
    public float[] focusDistance = { 30f, 30f, 30f };
    [Tooltip("Bokeh: lens aperture (f-stop). Lower = stronger blur away from the focus distance.")]
    public float[] aperture = { 8f, 5.6f, 5.6f };
    [Tooltip("Bokeh: focal length (mm). Higher = shallower focus.")]
    public float[] focalLength = { 35f, 50f, 50f };

    static GraphicsTuning cached;

    /// <summary>The asset from Resources, or built-in defaults when it is missing.</summary>
    public static GraphicsTuning Get
    {
        get
        {
            if (cached == null) cached = Resources.Load<GraphicsTuning>("GraphicsTuning");
            if (cached == null) { cached = CreateInstance<GraphicsTuning>(); cached.hideFlags = HideFlags.DontSave; }
            return cached;
        }
    }

    /// <summary>Entry i of an array, clamped (so a shorter array in the Inspector can't break anything).</summary>
    public static T At<T>(T[] a, int i, T fallback) => a == null || a.Length == 0 ? fallback : a[Mathf.Clamp(i, 0, a.Length - 1)];
}
