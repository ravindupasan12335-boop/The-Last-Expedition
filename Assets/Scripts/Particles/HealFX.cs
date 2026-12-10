using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Healing flash: the moment health is restored, the screen flashes. A white border painted round the edge
/// (like the poison one, but with fewer, broader strokes) and a faint white flash over the whole screen both
/// appear at once at full strength, then fade away: the full-screen flash quickly, the border a little slower.
/// A bigger heal flashes brighter. Healing again while it's fading flashes it straight back up.
///
/// Already hooked in: SurvivalStats.Restore (herbs, medkits, food with health...) calls HealFX.Flash(amount)
/// whenever it actually adds health. The slow natural regeneration doesn't flash.
/// Other code (resting, a bandage...): HealFX.Flash(healthAdded).
/// To see it: Play mode, Tools > Particles > Test Heal Flash.
/// </summary>
public class HealFX : MonoBehaviour
{
    public static bool Enabled = true;

    [Tooltip("Seconds for the painted border to fade away.")]
    public float borderFade = 1.4f;
    [Tooltip("Seconds for the whole-screen flash to fade away.")]
    public float screenFade = 0.45f;
    [Tooltip("How bright the whole-screen flash is at its peak (0..1).")]
    public float screenFlash = 0.22f;

    static HealFX instance;
    static Texture2D borderTexture;

    RawImage border, wash;
    float level;            // 1 = just flashed, falls to 0
    float startLevel = 1f;
    float elapsed = 99f;

    /// <summary>Health was restored by <paramref name="healthAdded"/>: flash the screen (bigger heals flash brighter).</summary>
    public static void Flash(float healthAdded = 25f)
    {
        if (!Enabled || !Application.isPlaying || healthAdded <= 0f) return;
        if (instance == null) Create();
        float strength = Mathf.Clamp(0.55f + healthAdded / 50f, 0.55f, 1f);
        // Instantly up to full, even in the middle of a fade
        instance.startLevel = Mathf.Max(strength, instance.level);
        instance.level = instance.startLevel;
        instance.elapsed = 0f;
        instance.Apply();
    }

    static void Create()
    {
        var go = new GameObject("Heal Flash");
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 61;                          // just over the poison border

        instance = go.AddComponent<HealFX>();
        instance.wash = Layer(go.transform, "Screen Flash", null);
        instance.border = Layer(go.transform, "Painted Edge", BorderTexture());
    }

    static RawImage Layer(Transform parent, string name, Texture tex)
    {
        var o = new GameObject(name);
        o.transform.SetParent(parent, false);
        var img = o.AddComponent<RawImage>();
        img.raycastTarget = false;
        img.texture = tex;                                  // none = plain white
        img.color = new Color(1f, 1f, 1f, 0f);
        img.enabled = false;
        var rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return img;
    }

    void Update()
    {
        if (elapsed > 50f) return;
        elapsed += Time.unscaledDeltaTime;
        Apply();
        if (elapsed > Mathf.Max(borderFade, screenFade)) { elapsed = 99f; level = 0f; border.enabled = wash.enabled = false; }
    }

    void Apply()
    {
        // Everything starts at full and eases away (fast at first, then gently)
        float b = 1f - Mathf.Clamp01(elapsed / Mathf.Max(0.05f, borderFade));
        float s = 1f - Mathf.Clamp01(elapsed / Mathf.Max(0.05f, screenFade));
        b = b * b;
        s = s * s * s;
        level = startLevel * b;
        border.color = new Color(1f, 1f, 1f, startLevel * b);
        wash.color = new Color(1f, 1f, 1f, startLevel * s * screenFlash);
        border.enabled = b > 0.001f;
        wash.enabled = s > 0.001f;

        // The strokes start reaching a little further in and draw back to the edge as it fades
        float z = 0.04f * b;
        border.uvRect = new Rect(z, z * 0.8f, 1f - 2f * z, 1f - 1.6f * z);
    }

    void OnDestroy() { if (instance == this) instance = null; }

    // White, with fewer and broader strokes than the poison border
    static Texture2D BorderTexture()
    {
        if (borderTexture != null) return borderTexture;
        return borderTexture = PoisonBorder.Painted("FX Heal Border", 41,
            new[] { 5, 9, 17, 29 }, new[] { 0.35f, 0.3f, 0.2f, 0.1f },
            0.34f, 140f, 0.1f,
            new Color(1f, 1f, 1f), new Color(0.97f, 1f, 0.97f), new Color(0.9f, 0.93f, 0.9f));
    }
}
