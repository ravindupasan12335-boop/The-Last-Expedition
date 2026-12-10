using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The poisoned look on the screen: a green border, as if painted round the edge with rough brush strokes that
/// reach inwards (some short, some long), with bristle lines and darker green at the very edge. It fades in,
/// slowly breathes and pulses while you're poisoned, and fades out as the poison wears off.
/// PoisonFX / PoisonHaze drive it: PoisonBorder.Show(0..1). It makes its own overlay canvas when first needed.
/// </summary>
public class PoisonBorder : MonoBehaviour
{
    static PoisonBorder instance;
    static float target;
    static Texture2D texture;

    RawImage image;
    float current;

    /// <summary>How strong the border should be: 0 = gone, 1 = full. It eases towards this.</summary>
    public static void Show(float amount)
    {
        target = Mathf.Clamp01(amount);
        if (instance == null && target > 0f && Application.isPlaying) Create();
    }

    static void Create()
    {
        var go = new GameObject("Poison Border");
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;                         // over the game, under menus that sort higher

        var edge = new GameObject("Painted Edge");
        edge.transform.SetParent(go.transform, false);
        var img = edge.AddComponent<RawImage>();
        img.raycastTarget = false;
        img.texture = Texture();
        img.color = new Color(1f, 1f, 1f, 0f);
        var rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;

        instance = go.AddComponent<PoisonBorder>();
        instance.image = img;
    }

    void Update()
    {
        // In quickly, out slowly
        current = Mathf.MoveTowards(current, target, Time.unscaledDeltaTime * (target > current ? 1.2f : 0.5f));
        bool show = current > 0.001f;
        if (image.enabled != show) image.enabled = show;
        if (!show) return;

        float t = Time.unscaledTime;
        float pulse = 0.8f + 0.12f * Mathf.Sin(t * 2.2f) + 0.08f * Mathf.Sin(t * 0.9f + 1.3f);   // a sick, uneven throb
        image.color = new Color(1f, 1f, 1f, current * pulse);

        // Breathing: the strokes creep in and draw back a little
        float z = 0.03f * (0.5f + 0.5f * Mathf.Sin(t * 1.1f));
        image.uvRect = new Rect(z, z * 0.8f, 1f - 2f * z, 1f - 1.6f * z);
    }

    void OnDestroy() { if (instance == this) instance = null; }

    // ------------------------------------------------------------------ The painted border

    static Texture2D Texture()
    {
        if (texture != null) return texture;
        // Stroke lengths round the edge: a mix of waves, sharpened so a few strokes reach far in
        return texture = Painted("FX Poison Border", 19,
            new[] { 7, 13, 23, 37, 59, 89, 137 }, new[] { 0.28f, 0.24f, 0.18f, 0.12f, 0.08f, 0.06f, 0.04f },
            0.46f, 260f, 0.12f,
            new Color(0.55f, 0.95f, 0.18f), new Color(0.22f, 0.65f, 0.08f), new Color(0.05f, 0.24f, 0.03f));
    }

    /// <summary>
    /// A border painted round the screen edge with brush strokes. <paramref name="freqs"/> / <paramref name="amps"/>: how the
    /// stroke lengths vary round the edge (fewer, lower numbers = fewer, broader strokes). <paramref name="reach"/>: how far the
    /// longest strokes come in. <paramref name="bristles"/>: how fine the bristle lines are. <paramref name="tint"/>: the faint wash.
    /// </summary>
    internal static Texture2D Painted(string name, int seed, int[] freqs, float[] amps, float reach, float bristles, float tint,
                                      Color bright, Color mid, Color dark)
    {
        const int W = 768, H = 432;
        const float Aspect = (float)W / H;
        var rng = new System.Random(seed);
        float[] phase = new float[freqs.Length], phase2 = new float[freqs.Length];
        for (int i = 0; i < freqs.Length; i++) { phase[i] = (float)(rng.NextDouble() * 6.283); phase2[i] = (float)(rng.NextDouble() * 6.283); }
        float ampSum = 0f;
        foreach (var a in amps) ampSum += a;

        var px = new Color32[W * H];

        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float u = (x + 0.5f) / W * 2f - 1f, v = (y + 0.5f) / H * 2f - 1f;
            // Distance towards the edge (1 = the edge), a rounded rectangle so the corners are filled too
            float d = Mathf.Pow(Mathf.Pow(Mathf.Abs(u), 6f) + Mathf.Pow(Mathf.Abs(v), 6f), 1f / 6f);
            float ang = Mathf.Atan2(v, u * Aspect);

            float n = 0f, hue = 0f;
            for (int i = 0; i < freqs.Length; i++)
            {
                n += amps[i] * (0.5f + 0.5f * Mathf.Sin(freqs[i] * ang + phase[i]));
                hue += amps[i] * (0.5f + 0.5f * Mathf.Sin(freqs[i] * ang + phase2[i]));
            }
            n /= ampSum;
            hue /= ampSum;
            n = n * n * (3f - 2f * n);
            n = Mathf.Pow(n, 1.6f);

            float inner = 0.96f - reach * n;                                       // where this stroke's tip is
            float tip = 0.1f + 0.12f * n;
            float stroke = ParticleFX.Smooth(inner, inner + tip, d);

            // Bristle lines along the strokes, and a ragged dry-brush tip
            float bristle = 0.62f + 0.38f * (0.5f + 0.5f * Mathf.Sin(bristles * ang + 3f * Mathf.Sin(41f * ang) + d * 6f));
            float dry = 0.5f + 0.5f * Mathf.Sin(330f * ang + 9f * Mathf.Sin(17f * ang));
            float nearTip = 1f - ParticleFX.Smooth(inner + tip * 0.3f, inner + tip * 1.6f, d);
            float a = stroke * Mathf.Lerp(1f, bristle, 0.75f) * Mathf.Lerp(1f, dry, nearTip * 0.6f);

            // A faint green tint washing in further than the strokes
            a = Mathf.Max(a * 0.9f, tint * ParticleFX.Smooth(0.5f, 1f, d));
            a *= 0.9f + 0.1f * (float)rng.NextDouble();                            // paper grain
            a = Mathf.Clamp01(a);

            // Colour: deep green at the edge, brighter, yellower green towards the tips
            float deep = ParticleFX.Smooth(inner, 1.02f, d);
            Color c = Color.Lerp(Color.Lerp(bright, mid, hue), dark, deep * 0.85f);
            px[y * W + x] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(a * 255f));
        }

        var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        t.SetPixels32(px);
        t.Apply(false, true);
        return t;
    }
}
