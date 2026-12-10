using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Taking damage, on the screen:
///   Hits            glossy drops of blood, like little bubbles on the lens, pop onto the screen at random spots
///                   (never over the middle), small or a bit bigger, then fade within a couple of seconds.
///                   2-3 drops a hit; 3-4 once health is under 50%.
///                   Only real hits splash (1 health or more): slow starving / burning ticks don't.
///   Under 20%       a red border painted round the screen edge (like the poison and heal ones, with even fewer,
///                   broader strokes) stays on until health goes back above 20%, throbbing like a heartbeat:
///                   lub-dub ... lub-dub, slow and heavy, a little faster the closer you are to dying.
///
/// Already hooked in: SurvivalStats.Damage calls DamageFX.Hit, and the border follows SurvivalStats' health by
/// itself. To see it: Play mode, Tools > Particles > Test Damage Hit / Test Low Health Border.
/// </summary>
public class DamageFX : MonoBehaviour
{
    public static bool Enabled = true;

    [Tooltip("Health share below which the drops get a little more frequent.")]
    [Range(0f, 1f)] public float hurtBelow = 0.5f;
    [Tooltip("Health share below which the heartbeat border shows.")]
    [Range(0f, 1f)] public float criticalBelow = 0.2f;
    [Tooltip("Seconds a splash of blood stays on the screen.")]
    public Vector2 dropLife = new Vector2(1.8f, 2.8f);

    const int MaxDrops = 24;
    const int Variants = 4;

    static DamageFX instance;
    static Texture2D dropAtlas, borderTexture;
    /// <summary>For testing: show the border as if health were this low (-1 = use the real health).</summary>
    public static float TestHealth = -1f;
    /// <summary>Each beat of the low-health border (the moment of the "lub"). PlayerAudio plays the heartbeat on it.</summary>
    public static event System.Action Beat;

    struct Drop { public RawImage img; public float born, life, slide, size; public Vector2 pos; }
    readonly Drop[] drops = new Drop[MaxDrops];
    RawImage border;
    RectTransform area;
    float borderAlpha, beatPhase, lastHit;

    // ------------------------------------------------------------------ Calls

    /// <summary>The player lost <paramref name="amount"/> health and has <paramref name="healthShare"/> (0..1) left.</summary>
    public static void Hit(float amount, float healthShare)
    {
        if (!Enabled || !Application.isPlaying || amount < 1f) return;
        Ensure();
        if (Time.time - instance.lastHit < 0.12f) return;          // a burst of tiny hits in one moment = one splash
        instance.lastHit = Time.time;
        int n = healthShare <= instance.hurtBelow ? Random.Range(3, 5) : Random.Range(2, 4);   // 3-4 under 50%, else 2-3
        for (int i = 0; i < n; i++) instance.Splash();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { TestHealth = -1f; Ensure(); SceneBoot.Every(Ensure); }   // watching health from the start (starving can bring it low too)

    static void Ensure()
    {
        if (instance != null) return;
        var go = new GameObject("Damage FX");
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 59;                                      // under the poison / heal borders
        instance = go.AddComponent<DamageFX>();
        instance.area = go.GetComponent<RectTransform>();

        instance.border = NewImage(go.transform, "Heartbeat Border", BorderTexture());
        instance.border.rectTransform.anchorMin = Vector2.zero;
        instance.border.rectTransform.anchorMax = Vector2.one;
        instance.border.rectTransform.offsetMin = instance.border.rectTransform.offsetMax = Vector2.zero;

        for (int i = 0; i < MaxDrops; i++)
        {
            var img = NewImage(go.transform, "Blood Drop", DropAtlas());
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = Vector2.zero;
            img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            instance.drops[i] = new Drop { img = img, born = -99f, life = 1f };
        }
    }

    static RawImage NewImage(Transform parent, string name, Texture tex)
    {
        var o = new GameObject(name);
        o.transform.SetParent(parent, false);
        var img = o.AddComponent<RawImage>();
        img.raycastTarget = false;
        img.texture = tex;
        img.color = new Color(1f, 1f, 1f, 0f);
        img.enabled = false;
        return img;
    }

    // ------------------------------------------------------------------ Blood drops

    void Splash()
    {
        // Reuse the oldest drop
        int k = 0;
        for (int i = 1; i < MaxDrops; i++) if (drops[i].born < drops[k].born) k = i;

        // Anywhere on the screen, but not over the middle (where you aim)
        Vector2 pos;
        int guard = 0;
        do
        {
            pos = new Vector2(Random.Range(0.04f, 0.96f), Random.Range(0.06f, 0.94f));
            Vector2 d = (pos - new Vector2(0.5f, 0.5f)) / new Vector2(0.5f, 0.5f);
            if (d.sqrMagnitude > 0.3f) break;
        } while (++guard < 20);

        var dr = drops[k];
        dr.pos = pos;
        dr.born = Time.time;
        dr.life = Random.Range(dropLife.x, dropLife.y);
        dr.slide = Random.Range(0f, 0.012f);                           // barely runs
        int v = Random.Range(0, Variants);
        dr.img.uvRect = new Rect((v % 2) * 0.5f, (v / 2) * 0.5f, 0.5f, 0.5f);
        // Two sizes only: small, and a bit bigger
        dr.size = Screen.height * (Random.value < 0.55f ? Random.Range(0.045f, 0.065f) : Random.Range(0.075f, 0.1f));
        dr.img.rectTransform.sizeDelta = new Vector2(dr.size, dr.size);
        dr.img.rectTransform.localEulerAngles = new Vector3(0f, 0f, Random.Range(0f, 360f));
        dr.img.enabled = true;
        drops[k] = dr;
    }

    void Update()
    {
        float now = Time.time;
        Vector2 size = area != null ? area.rect.size : new Vector2(Screen.width, Screen.height);

        for (int i = 0; i < MaxDrops; i++)
        {
            var dr = drops[i];
            if (!dr.img.enabled) continue;
            float t = (now - dr.born) / dr.life;
            if (t >= 1f) { dr.img.enabled = false; continue; }
            float a = 1f - ParticleFX.Smooth(0.15f, 1f, t);                          // instantly there, then fading
            dr.img.color = new Color(1f, 1f, 1f, a * 0.92f);
            float pop = 0.85f + 0.15f * ParticleFX.Smooth(0f, 0.04f, t);             // a quick splat-in
            dr.img.rectTransform.sizeDelta = new Vector2(dr.size, dr.size) * pop;
            float run = dr.slide * ParticleFX.Smooth(0.1f, 1f, t);                   // slowly runs down
            dr.img.rectTransform.anchoredPosition = new Vector2(dr.pos.x * size.x, (dr.pos.y - run) * size.y);
        }

        // ---- The heartbeat border under 20% health
        float share = TestHealth >= 0f ? TestHealth : HealthShare();
        bool critical = share >= 0f && share < criticalBelow;
        borderAlpha = Mathf.MoveTowards(borderAlpha, critical ? 1f : 0f, Time.unscaledDeltaTime * (critical ? 2f : 0.8f));
        border.enabled = borderAlpha > 0.001f;
        if (!border.enabled) return;

        // Slow and heavy, a bit faster as it gets worse: about 46 beats a minute at 20%, 72 near death
        float danger = critical ? 1f - Mathf.Clamp01(share / Mathf.Max(0.01f, criticalBelow)) : 0f;
        float bpm = Mathf.Lerp(46f, 72f, danger);
        float phase = beatPhase + Time.unscaledDeltaTime * bpm / 60f;
        beatPhase = Mathf.Repeat(phase, 1f);
        if (phase >= 1f && critical) Beat?.Invoke();                              // a new beat starts: the heartbeat sound
        float lub = Mathf.Exp(-Mathf.Pow((beatPhase - 0.04f) / 0.05f, 2f));
        float dubAt = 0.04f + 0.34f * bpm / 60f;                                  // the "dub" 0.34 s after the "lub", like the sound
        float dub = 0.65f * Mathf.Exp(-Mathf.Pow((beatPhase - dubAt) / 0.06f, 2f));
        float beat = Mathf.Clamp01(lub + dub);
        border.color = new Color(1f, 1f, 1f, borderAlpha * (0.4f + 0.6f * beat));
        float z = 0.035f * beat;                                                  // the strokes push in on each beat
        border.uvRect = new Rect(z, z * 0.8f, 1f - 2f * z, 1f - 1.6f * z);
    }

    static float HealthShare()
    {
        var s = SurvivalStats.Instance;
        if (s == null || s.IsDead || s.maxHealth <= 0f) return -1f;
        return s.health / s.maxHealth;
    }

    /// <summary>Make sure the low-health border is watching (it also starts with the first hit).</summary>
    public static void Watch() { if (Application.isPlaying) Ensure(); }

    void OnDestroy() { if (instance == this) instance = null; }

    // ------------------------------------------------------------------ Textures

    // Red, with even fewer and broader strokes than the heal border
    static Texture2D BorderTexture()
    {
        if (borderTexture != null) return borderTexture;
        return borderTexture = PoisonBorder.Painted("FX Heartbeat Border", 73,
            new[] { 3, 7, 12 }, new[] { 0.45f, 0.35f, 0.2f },
            0.3f, 110f, 0.16f,
            new Color(0.78f, 0.07f, 0.05f), new Color(0.52f, 0.02f, 0.02f), new Color(0.2f, 0f, 0f));
    }

    /// <summary>
    /// Four drops of blood, 2x2: a single round drop each (some with a tiny droplet beside it), each glossy like a bubble of liquid on the lens: darker rim, lighter middle, a white glint top-left
    /// and a faint bright edge bottom-right, all a little out of focus, in a thin red haze.
    /// </summary>
    static Texture2D DropAtlas()
    {
        if (dropAtlas != null) return dropAtlas;
        const int C = 256, W = C * 2;
        var px = new Color32[W * W];
        var rng = new System.Random(11);
        var bubbles = new System.Collections.Generic.List<Vector3>();
        for (int v = 0; v < Variants; v++)
        {
            int ox = (v % 2) * C, oy = (v / 2) * C;
            bubbles.Clear();
            // One drop each (a few with a tiny droplet beside it): round, slightly oval, with a speck, and a drop with a smaller one
            switch (v)
            {
                case 0: bubbles.Add(new Vector3(0f, 0f, 0.62f)); break;
                case 1: bubbles.Add(new Vector3(-0.04f, 0.04f, 0.58f)); bubbles.Add(new Vector3(0.58f, -0.5f, 0.11f)); break;
                case 2: bubbles.Add(new Vector3(0.03f, -0.03f, 0.56f)); bubbles.Add(new Vector3(-0.55f, 0.55f, 0.08f)); break;
                default: bubbles.Add(new Vector3(0f, 0.12f, 0.5f)); bubbles.Add(new Vector3(0.05f, -0.52f, 0.25f)); break;
            }
            for (int y = 0; y < C; y++)
            for (int x = 0; x < C; x++)
            {
                float u = (x + 0.5f) / C * 2f - 1f, w = (y + 0.5f) / C * 2f - 1f;
                // A thin red haze round the whole splash
                float haze = 0f;
                foreach (var b in bubbles) { float dx = u - b.x, dy = w - b.y; haze += Mathf.Exp(-(dx * dx + dy * dy) / (b.z * b.z * 2.2f)); }
                Color col = new Color(0.4f, 0.01f, 0.01f);
                float alpha = Mathf.Clamp01(haze * 0.18f) * (1f - ParticleFX.Smooth(0.7f, 0.98f, Mathf.Sqrt(u * u + w * w)));   // round, never reaching the square edge

                // Bubbles laid over it, big ones first, so the small ones sit on top with their own shine
                foreach (var b in bubbles)
                {
                    float dx = u - b.x, dy = w - b.y;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / b.z;                     // 0 centre .. 1 edge
                    if (r > 1.15f) continue;
                    float body = 1f - ParticleFX.Smooth(0.82f, 1.12f, r);               // soft, out-of-focus edge
                    if (body <= 0f) continue;
                    Color c = Color.Lerp(new Color(0.66f, 0.05f, 0.04f), new Color(0.28f, 0f, 0f), ParticleFX.Smooth(0.35f, 1f, r));
                    // Glint top-left, a faint bright edge bottom-right
                    float gx = dx / b.z + 0.38f, gy = dy / b.z - 0.38f;
                    float glint = Mathf.Exp(-(gx * gx + gy * gy) / 0.035f);
                    float edgeLight = Mathf.Exp(-Mathf.Pow((r - 0.8f) / 0.08f, 2f)) * Mathf.Clamp01((dx - dy) / b.z * 0.9f);
                    c = Color.Lerp(c, new Color(1f, 0.6f, 0.55f), edgeLight * 0.5f);
                    c = Color.Lerp(c, Color.white, glint * 0.75f);
                    float ba = body * 0.9f;
                    col = Color.Lerp(col, c, ba / Mathf.Max(0.001f, alpha + ba * (1f - alpha)));
                    alpha = alpha + ba * (1f - alpha);
                }
                if (alpha <= 0.002f) continue;
                int i2 = (oy + y) * W + ox + x;
                px[i2] = new Color32((byte)(Mathf.Clamp01(col.r) * 255f), (byte)(Mathf.Clamp01(col.g) * 255f), (byte)(Mathf.Clamp01(col.b) * 255f), (byte)(Mathf.Clamp01(alpha) * 255f));
            }
        }
        dropAtlas = new Texture2D(W, W, TextureFormat.RGBA32, true) { name = "FX Blood Bubbles", wrapMode = TextureWrapMode.Clamp };
        dropAtlas.SetPixels32(px);
        dropAtlas.Apply(true, true);
        return dropAtlas;
    }
}
