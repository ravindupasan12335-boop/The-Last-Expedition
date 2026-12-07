using UnityEngine;

/// <summary>
/// Textures for SwimFX, all pure white (colour and light come from the particles):
///   Froth  2x2 atlas of lacy foam patches: a web of bubble walls with dark holes, thinning out at a lumpy edge
///   Wake   a soft, gently bowed crest line beaded with little bubbles, fading at both ends (long side = U)
/// </summary>
static class SwimFXTextures
{
    public const int FrothCols = 2, FrothRows = 2;
    const int Cell = 128;
    public const int WakeW = 256, WakeH = 64;

#if !SWIM_PREVIEW   // (the offline texture preview builds without Unity)
    static Texture2D froth, wake;

    public static Texture2D Froth()
    {
        if (froth == null) froth = Make(FrothPixels(), Cell * FrothCols, Cell * FrothRows, "FX Swim Froth");
        return froth;
    }

    public static Texture2D Wake()
    {
        if (wake == null) wake = Make(WakePixels(), WakeW, WakeH, "FX Swim Wake");
        return wake;
    }

    static Texture2D Make(Color32[] px, int w, int h, string name)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };   // lives as long as the cached material that uses it
        t.SetPixels32(px);
        t.Apply(true, true);
        return t;
    }
#endif

    public static Color32[] FrothPixels()
    {
        int w = Cell * FrothCols, h = Cell * FrothRows;
        var px = new Color32[w * h];
        for (int t = 0; t < FrothCols * FrothRows; t++)
            FillFroth(px, w, (t % FrothCols) * Cell, (t / FrothCols) * Cell, 31 + t * 17);
        return px;
    }

    static void FillFroth(Color32[] px, int stride, int ox, int oy, int seed)
    {
        var rng = new System.Random(seed);
        var ph = new float[6];
        for (int i = 0; i < ph.Length; i++) ph[i] = (float)(rng.NextDouble() * 6.2832);

        // Bubbles: lots of small ones, a few bigger, packed towards the middle
        const int N = 380;
        var bx = new float[N]; var by = new float[N]; var br = new float[N];
        for (int i = 0; i < N; i++)
        {
            float x, y;
            do { x = (float)rng.NextDouble() * 2f - 1f; y = (float)rng.NextDouble() * 2f - 1f; } while (x * x + y * y > 0.85f);
            bx[i] = x; by[i] = y;
            br[i] = 0.012f + 0.05f * Mathf.Pow((float)rng.NextDouble(), 2.6f);
        }

        for (int y = 0; y < Cell; y++)
        for (int x = 0; x < Cell; x++)
        {
            float u = (x + 0.5f) / Cell * 2f - 1f, v = (y + 0.5f) / Cell * 2f - 1f;
            float r = Mathf.Sqrt(u * u + v * v);
            float ang = Mathf.Atan2(v, u);
            float edge = 0.7f + 0.1f * Mathf.Sin(2f * ang + ph[0]) + 0.07f * Mathf.Sin(3f * ang + ph[1])
                       + 0.05f * Mathf.Sin(5f * ang + ph[2]) + 0.03f * Mathf.Sin(9f * ang + ph[3]);
            float mask = 1f - ParticleFX.Smooth(edge * 0.35f, edge, r);
            if (mask <= 0f) continue;

            float lace = 0f, hole = 0f;
            for (int i = 0; i < N; i++)
            {
                float dx = u - bx[i], dy = v - by[i];
                float lim = br[i] * 1.6f;
                if (dx > lim || dx < -lim || dy > lim || dy < -lim) continue;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float rim = Mathf.Exp(-Mathf.Pow((d - br[i]) / (0.16f * br[i] + 0.004f), 2f));
                if (rim > lace) lace = rim;
                if (d < br[i]) { float hh = 1f - d / br[i]; if (hh > hole) hole = hh; }
            }
            // A thin milky film between the bubbles, see-through holes inside them, bright walls
            float film = 0.34f * (1f - 0.7f * Mathf.Clamp01(hole * 1.3f));
            float breakup = 0.65f + 0.35f * Mathf.Sin(u * 6.3f + ph[4]) * Mathf.Sin(v * 5.1f + ph[5]);
            float a = mask * Mathf.Clamp01(film + lace * 0.7f) * breakup;
            px[(oy + y) * stride + ox + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
        }
    }

    public static Color32[] WakePixels()
    {
        var px = new Color32[WakeW * WakeH];
        var rng = new System.Random(77);
        float aspect = (float)WakeH / WakeW;                               // v runs -aspect..aspect, same units as u

        const int N = 90;
        var bx = new float[N]; var by = new float[N]; var br = new float[N];
        for (int i = 0; i < N; i++)
        {
            bx[i] = (float)rng.NextDouble() * 1.8f - 0.9f;
            float g = (float)(rng.NextDouble() + rng.NextDouble() - 1.0);     // most beads right on the crest
            by[i] = 0.08f * bx[i] * bx[i] - 0.04f + g * 0.03f;
            br[i] = 0.008f + 0.02f * Mathf.Pow((float)rng.NextDouble(), 2f);
        }

        for (int y = 0; y < WakeH; y++)
        for (int x = 0; x < WakeW; x++)
        {
            float u = (x + 0.5f) / WakeW * 2f - 1f;
            float v = ((y + 0.5f) / WakeH * 2f - 1f) * aspect;
            float au = Mathf.Abs(u);
            float env = 1f - ParticleFX.Smooth(0.45f, 0.98f, au);
            if (env <= 0f) continue;

            float center = 0.08f * u * u - 0.04f;                          // gently bowed, like a wave front
            float thick = 0.018f * (0.5f + 0.5f * (1f - au));
            float d = v - center;
            float line = Mathf.Exp(-Mathf.Pow(d / thick, 2f));
            float glow = 0.35f * Mathf.Exp(-Mathf.Pow(d / (thick * 3.5f), 2f));   // the smoother water just around it

            float lace = 0f;
            for (int i = 0; i < N; i++)
            {
                float dx = u - bx[i], dy = v - by[i];
                float lim = br[i] * 1.8f;
                if (dx > lim || dx < -lim || dy > lim || dy < -lim) continue;
                float dd = Mathf.Sqrt(dx * dx + dy * dy);
                float rim = Mathf.Exp(-Mathf.Pow((dd - br[i]) / (0.3f * br[i] + 0.004f), 2f));
                if (rim > lace) lace = rim;
            }
            float broken = 0.55f + 0.45f * Mathf.Sin(u * 21f + 1.3f) * Mathf.Sin(u * 9f + 0.4f);
            float a = env * Mathf.Clamp01((line * 0.55f + glow * 0.4f) * broken + lace * 0.8f);
            px[y * WakeW + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
        }
        return px;
    }
}
