using UnityEngine;

/// <summary>
/// Makes the ocean's foam texture once (in memory, nothing saved to disk):
///   R = a web of bubbles (cellular "Worley" noise, three sizes mixed), looks like real sea foam
///   G = soft large blotches, so foam isn't the same density everywhere
/// It tiles seamlessly and has mipmaps, so it stays crisp up close and smooth far away (no shimmering).
/// </summary>
public static class OceanFoamTexture
{
    public const int Size = 512;
    static Texture2D cached;

    public static Texture2D Get()
    {
        if (cached != null) return cached;

        var pixels = new Color32[Size * Size];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            float u = (x + 0.5f) / Size, v = (y + 0.5f) / Size;

            // Bubble web: bright on the thin walls between cells, at three bubble sizes
            float web = BubbleWeb(u, v, 6, 1, 0.16f) * 0.5f
                      + BubbleWeb(u, v, 13, 2, 0.14f) * 0.32f
                      + BubbleWeb(u, v, 27, 3, 0.12f) * 0.18f;
            // Break it up a little so the walls vary in brightness
            float breakup = PeriodicValueNoise(u, v, 24, 7) * 0.5f + PeriodicValueNoise(u, v, 48, 8) * 0.5f;
            web = Mathf.Clamp01(web * Mathf.Lerp(0.7f, 1.25f, breakup));

            // Soft blotches
            float blotch = PeriodicValueNoise(u, v, 4, 11) * 0.55f
                         + PeriodicValueNoise(u, v, 8, 12) * 0.3f
                         + PeriodicValueNoise(u, v, 16, 13) * 0.15f;

            pixels[y * Size + x] = new Color32((byte)(web * 255f), (byte)(Mathf.Clamp01(blotch) * 255f), 0, 255);
        }

        cached = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
        {
            name = "Ocean Foam (generated)",
            hideFlags = HideFlags.DontSave,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 8,
        };
        cached.SetPixels32(pixels);
        cached.Apply(true, false);
        return cached;
    }

    // 1 on the walls between cells, fading to 0 inside a bubble. Tiles every 'cells' cells.
    static float BubbleWeb(float u, float v, int cells, int seed, float wallWidth)
    {
        float px = u * cells, py = v * cells;
        int cx = Mathf.FloorToInt(px), cy = Mathf.FloorToInt(py);
        float f1 = 10f, f2 = 10f;
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int nx = cx + dx, ny = cy + dy;
            int wx = ((nx % cells) + cells) % cells, wy = ((ny % cells) + cells) % cells; // wrap = seamless tiling
            float fx = nx + Hash(wx, wy, seed) * 0.85f + 0.075f;
            float fy = ny + Hash(wx, wy, seed + 101) * 0.85f + 0.075f;
            float d = (fx - px) * (fx - px) + (fy - py) * (fy - py);
            if (d < f1) { f2 = f1; f1 = d; }
            else if (d < f2) f2 = d;
        }
        float edge = Mathf.Sqrt(f2) - Mathf.Sqrt(f1); // 0 exactly on a wall
        float wall = 1f - Mathf.Clamp01(edge / wallWidth);
        wall = wall * wall * (3f - 2f * wall);
        // a little foam inside bubbles too, more towards the walls
        float inside = Mathf.Clamp01(1f - Mathf.Sqrt(f1) * 1.4f) * 0.15f;
        return Mathf.Clamp01(wall + inside);
    }

    static float PeriodicValueNoise(float u, float v, int cells, int seed)
    {
        float px = u * cells, py = v * cells;
        int ix = Mathf.FloorToInt(px), iy = Mathf.FloorToInt(py);
        float fx = px - ix, fy = py - iy;
        float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
        int x0 = ((ix % cells) + cells) % cells, y0 = ((iy % cells) + cells) % cells;
        int x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells;
        float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
    }

    // Integer hash -> 0..1
    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }
}
