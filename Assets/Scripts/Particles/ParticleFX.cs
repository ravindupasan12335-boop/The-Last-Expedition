using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Shared pieces for the game's particle effects (shore foam, rock splashes, ...):
///   - textures made once in memory (foam, droplets, spray puffs), all pure white so the colour you pick is the colour you get
///   - URP particle materials (unlit, transparent, soft edges where they touch the ground)
///   - scene brightness, so white effects don't glow at night
///   - an empty, hand-emitted particle system to build effects on
/// Nothing is saved to disk.
/// </summary>
public static class ParticleFX
{
    public const int FoamCols = 4, FoamRows = 2;   // foam atlas: row 0 patches, row 1 long streaks
    public const int PuffCols = 2, PuffRows = 2;   // spray puff atlas: 4 looks
    public const int ChunkCols = 2, ChunkRows = 2; // little lumps (sand clumps, soil, pebbles): 4 shapes
    const int Cell = 256;

    public const int SplinterCols = 2, SplinterRows = 2; // wood bits: splinter, wedge chip, chunk, bark flake
    public const int LeafCols = 2, LeafRows = 2;         // leaves: palm leaflet, broad, small oval, dry curled
    public const int FlameCols = 4, FlameRows = 4;       // flame flipbook: 16 frames of one flame tongue
    static Texture2D foamAtlas, dropTexture, puffAtlas, chunkAtlas, bladeTexture, splinterAtlas, leafAtlas, flameAtlas, glowTexture, glintTexture;
    static readonly Dictionary<Texture, Color> averageColors = new Dictionary<Texture, Color>();
    static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

    // ------------------------------------------------------------------ Materials

    /// <summary>A transparent URP particle material for this texture. Cached by name.</summary>
    /// <param name="softEdge">Fade out over this distance (m) where it touches the ground. 0 = off. Needs the URP depth texture.</param>
    public static Material GetMaterial(string name, Texture2D texture, float softEdge)
    {
        if (materials.TryGetValue(name, out Material m) && m != null)
        {
            // The material outlives Play mode but a texture made during Play may not: without this, the second Play
            // got a material with no texture and every particle drew as a plain square.
            if (m.GetTexture("_BaseMap") != texture) m.SetTexture("_BaseMap", texture);
            SetSoftEdge(m, softEdge);
            return m;
        }

        // Unlit: the colour you pick is the colour you get (scene light is applied as a tint by the effects)
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Simple Lit");
        if (shader == null)
        {
            Debug.LogWarning("ParticleFX: could not find a URP particle shader. Assign materials by hand.");
            return null;
        }

        m = new Material(shader) { name = name, hideFlags = HideFlags.DontSave };
        m.SetTexture("_BaseMap", texture);
        m.SetColor("_BaseColor", Color.white);
        // Transparent, alpha blended, no depth write, both sides
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", (float)CullMode.Off);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        SetSoftEdge(m, softEdge);
        materials[name] = m;
        return m;
    }

    /// <summary>Fade out where the particle meets the ground instead of a hard cut (URP soft particles).</summary>
    public static void SetSoftEdge(Material m, float distance)
    {
        if (m == null) return;
        if (distance <= 0f)
        {
            m.SetFloat("_SoftParticlesEnabled", 0f);
            m.DisableKeyword("_SOFTPARTICLES_ON");
            return;
        }
        const float near = 0f;
        float far = Mathf.Max(0.01f, distance);
        m.SetFloat("_SoftParticlesEnabled", 1f);
        m.SetFloat("_SoftParticlesNearFadeDistance", near);
        m.SetFloat("_SoftParticlesFarFadeDistance", far);
        m.SetVector("_SoftParticleFadeParams", new Vector4(near, 1f / (far - near), 0f, 0f));
        m.EnableKeyword("_SOFTPARTICLES_ON");
    }

    /// <summary>
    /// Fade particles out when they are very close to the camera (so a puff right in front of a first-person
    /// camera never covers the screen). Fully gone at <paramref name="near"/>, fully visible from <paramref name="far"/> (m).
    /// </summary>
    public static void SetCameraFade(Material m, float near, float far)
    {
        if (m == null) return;
        far = Mathf.Max(near + 0.01f, far);
        m.SetFloat("_CameraFadingEnabled", 1f);
        m.SetFloat("_CameraNearFadeDistance", near);
        m.SetFloat("_CameraFarFadeDistance", far);
        m.SetVector("_CameraFadeParams", new Vector4(near, 1f / (far - near), 0f, 0f));
        m.EnableKeyword("_FADING_ON");
    }

    // ------------------------------------------------------------------ Water

    /// <summary>
    /// Is this point under any water: the sea (with its waves) or still water (ponds, puddles, bowls: Water Body)?
    /// Gives the height of that water's surface.
    /// </summary>
    public static bool InWater(Vector3 p, out float surfaceY)
    {
        surfaceY = 0f;
        OceanSurface ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p))
        {
            float h = ocean.GetWaterHeight(p);
            if (p.y < h) { surfaceY = h; return true; }
        }
        WaterBody body = WaterBody.FindAt(p);
        if (body != null) { surfaceY = body.SurfaceHeight; return true; }
        return false;
    }

    /// <summary>A ripple on whatever water is at this spot (sea or still water). Strength 0.2 drip .. 1.5 big splash.</summary>
    public static void Ripple(Vector3 p, float strength)
    {
        OceanSurface ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p) && p.y < ocean.GetWaterHeight(p) + 0.2f)
        {
            ocean.AddRipple(p, strength);
            return;
        }
        WaterBody body = WaterBody.FindAt(p, 0.2f);
        if (body != null) body.AddRipple(p, strength);
    }

    // ------------------------------------------------------------------ Light

    static readonly Vector3[] upDirection = { Vector3.up };
    static readonly Color[] lightResult = new Color[1];

    /// <summary>How bright a flat white surface would be right now: sky light from above plus the sun (0.12 - 1).</summary>
    public static float SceneBrightness()
    {
        RenderSettings.ambientProbe.Evaluate(upDirection, lightResult);
        float sky = lightResult[0].grayscale;
        float sun = 0f;
        Light s = RenderSettings.sun;
        if (s != null && s.isActiveAndEnabled)
            sun = s.intensity * s.color.grayscale * Mathf.Clamp01(-s.transform.forward.y * 1.5f);
        return Mathf.Clamp(sky + sun, 0.12f, 1f);
    }

    /// <summary>The colour darkened by the scene light (alpha kept).</summary>
    public static Color Lit(Color c, float brightness) => new Color(c.r * brightness, c.g * brightness, c.b * brightness, c.a);

    // ------------------------------------------------------------------ Particle systems

    /// <summary>
    /// A particle system that emits nothing on its own (the script calls Emit), world space, no shadows.
    /// Turn on the modules you need after this.
    /// </summary>
    public static ParticleSystem NewSystem(string name, Transform parent, Material material, int maxParticles)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSpeed = 0f;
        main.maxParticles = maxParticles;
        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sharedMaterial = material;
        return ps;
    }

    /// <summary>Alpha over the particle's life: fade in until <paramref name="fadeIn"/>, then out from <paramref name="holdUntil"/> to 0.</summary>
    public static Gradient AlphaFade(float fadeIn, float holdUntil, float holdAlpha = 1f, float startAlpha = 0f)
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(startAlpha, 0f), new GradientAlphaKey(1f, Mathf.Max(0.001f, fadeIn)),
                    new GradientAlphaKey(holdAlpha, Mathf.Max(fadeIn + 0.001f, holdUntil)), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    public static ParticleSystem.MinMaxCurve Curve(params float[] timeValuePairs)
    {
        var keys = new Keyframe[timeValuePairs.Length / 2];
        for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe(timeValuePairs[i * 2], timeValuePairs[i * 2 + 1]);
        return new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(keys));
    }

    /// <summary>Use a texture atlas: pick one random tile from a row for each particle and keep it for its whole life.</summary>
    public static void UseAtlas(ParticleSystem ps, int cols, int rows, int row)
    {
        var sheet = ps.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = cols;
        sheet.numTilesY = rows;
        if (row >= 0)
        {
            sheet.animation = ParticleSystemAnimationType.SingleRow;
            sheet.rowMode = ParticleSystemAnimationRowMode.Custom;
            sheet.rowIndex = rows - 1 - row;   // Unity counts rows from the TOP of the texture; our atlases count from the bottom
        }
        else sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
        sheet.cycleCount = 1;
    }

    // ------------------------------------------------------------------ Textures

    /// <summary>
    /// 4x2 atlas of 256 px tiles. Row 0: round-ish patches of froth. Row 1: long thin streaks.
    /// Creamy in the middle with round bubble holes, thinning into soft lace at the edges; streaks have a bright rolled band. White.
    /// </summary>
    public static Texture2D FoamAtlas()
    {
        if (foamAtlas != null) return foamAtlas;
        int w = FoamCols * Cell, h = FoamRows * Cell;
        var px = new Color32[w * h];
        for (int row = 0; row < FoamRows; row++)
        for (int col = 0; col < FoamCols; col++)
            FillFoamTile(px, w, col * Cell, row * Cell, 11 + row * 7 + col * 3, row == 1);
        return foamAtlas = Finish(px, w, h, "FX Foam Atlas");
    }

    /// <summary>A soft round droplet. Pure white.</summary>
    public static Texture2D DropTexture()
    {
        if (dropTexture != null) return dropTexture;
        const int S = 32;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float r = new Vector2((x + 0.5f) / S * 2f - 1f, (y + 0.5f) / S * 2f - 1f).magnitude;
            float a = Mathf.Clamp01(1f - r);
            px[y * S + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
        }
        return dropTexture = Finish(px, S, S, "FX Drop");
    }

    /// <summary>
    /// 2x2 atlas of billowy spray puffs (thick white water mist). Slightly lit from the top so they read as 3D
    /// even with an unlit shader; otherwise white, so the effect's colour decides the final colour.
    /// </summary>
    public static Texture2D PuffAtlas()
    {
        if (puffAtlas != null) return puffAtlas;
        int w = PuffCols * Cell, h = PuffRows * Cell;
        var px = new Color32[w * h];
        for (int row = 0; row < PuffRows; row++)
        for (int col = 0; col < PuffCols; col++)
            FillPuffTile(px, w, col * Cell, row * Cell, 40 + row * 5 + col * 2);
        return puffAtlas = Finish(px, w, h, "FX Spray Puff Atlas");
    }

    // Sea foam the way it really looks from a few metres: creamy and milky where it's thick, with round bubble holes
    // of all sizes showing the water through it, thinning at the edge into a soft lace (thick, soft bubble walls,
    // never thin crisp lines, so it doesn't look like cracked ice). Slightly brighter where it's dense.
    // Streak tiles (row 1) are the wave's leading edge: a bright, nearly solid rolled band along the middle, wobbling
    // and frayed, with lace trailing off on both sides.
    static void FillFoamTile(Color32[] px, int stride, int ox, int oy, int seed, bool streak)
    {
        float aspect = streak ? 0.24f : 0.62f;         // height of the shape compared with its length
        float nx = seed * 13.17f, ny = seed * 7.31f;   // noise offsets, so every tile looks different
        for (int y = 0; y < Cell; y++)
        for (int x = 0; x < Cell; x++)
        {
            float u = (x + 0.5f) / Cell * 2f - 1f;
            float v = (y + 0.5f) / Cell * 2f - 1f;

            // Ragged outline: an ellipse whose edge is pushed in and out by noise
            float warp = (Fbm(u * 2.3f + nx, v * 2.3f + ny, 3) - 0.5f) * 0.5f;
            float d = Mathf.Sqrt(u * u + (v / aspect) * (v / aspect)) * (1f + warp);
            float shape = 1f - Smooth(0.2f, 0.85f, d);
            shape *= 1f - Smooth(0.75f, 0.97f, Mathf.Sqrt(u * u + v * v)); // round fade: never a square edge

            // Bubbles: big soft holes, smaller ones, and fine fizz
            float big = BubbleWalls(u * 4.5f + nx, v * 4.5f + ny, seed, 0.55f);
            float mid = BubbleWalls(u * 9f + ny, v * 9f + nx, seed + 101, 0.5f);
            float fizz = Fbm(u * 26f + nx, v * 26f + ny, 2);
            float lace = Mathf.Min(1f, big * 0.65f + mid * 0.55f) * (0.8f + 0.4f * fizz);

            float density = Fbm(u * 3f + ny, v * 3f + nx, 3);
            float core = Smooth(0.3f, 0.85f, shape * (0.45f + 0.85f * density));
            // Thick foam: milky film with a few holes. Thin foam (the edges): just the lace.
            float film = Mathf.Lerp(lace * 0.7f, 0.62f + 0.3f * lace, core);
            float a = shape * film;
            float shade = 0.86f + 0.14f * core;

            if (streak)
            {
                // The rolled leading edge of the wave: a soft, bright band that wobbles along its length
                float vn = v / aspect;
                float wob = (Fbm(u * 3.2f + nx, 0.5f + ny, 3) - 0.5f) * 0.55f;
                float thick = 0.22f + 0.12f * Fbm(u * 5f + ny, nx, 2);
                float band = 1f - Smooth(thick * 0.35f, thick, Mathf.Abs(vn - wob));
                float ends = 1f - Smooth(0.55f, 0.95f, Mathf.Abs(u) * (1f + warp * 0.4f));
                band *= ends * (0.85f + 0.15f * fizz);
                a = Mathf.Max(a, band * 0.95f);
                shade = Mathf.Max(shade, 0.9f + 0.1f * band);
            }
            byte c = (byte)(Mathf.Clamp01(shade) * 255f);
            px[(oy + y) * stride + ox + x] = new Color32(c, c, c, (byte)(Mathf.Clamp01(a) * 255f));
        }
    }

    static void FillPuffTile(Color32[] px, int stride, int ox, int oy, int seed)
    {
        float nx = seed * 5.71f, ny = seed * 3.13f;

        // A puff of spray is a clump of soft round lumps melted together (cauliflower), with wispy edges
        const int Lumps = 9;
        var lx = new float[Lumps]; var ly = new float[Lumps]; var lr = new float[Lumps];
        lx[0] = 0f; ly[0] = 0f; lr[0] = 0.42f;
        for (int i = 1; i < Lumps; i++)
        {
            float ang = (i - 1) / (float)(Lumps - 1) * Mathf.PI * 2f + Hash01(i, 1, seed) * 0.8f;
            float dist = 0.16f + 0.24f * Hash01(i, 2, seed);
            lx[i] = Mathf.Cos(ang) * dist;
            ly[i] = Mathf.Sin(ang) * dist;
            lr[i] = 0.2f + 0.16f * Hash01(i, 3, seed);
        }

        float Field(float u, float v)
        {
            float wobble = 1f + (Fbm(u * 3f + nx, v * 3f + ny, 4) - 0.5f) * 0.6f;
            float sum = 0f;
            for (int i = 0; i < Lumps; i++)
            {
                float dx = u - lx[i], dy = v - ly[i];
                float t = (dx * dx + dy * dy) / (lr[i] * lr[i]) * wobble;
                sum += Mathf.Exp(-1.3f * t);
            }
            return sum;
        }

        const float e = 0.03f;
        for (int y = 0; y < Cell; y++)
        for (int x = 0; x < Cell; x++)
        {
            float u = (x + 0.5f) / Cell * 2f - 1f;
            float v = (y + 0.5f) / Cell * 2f - 1f;
            float r = Mathf.Sqrt(u * u + v * v);

            float f = Field(u, v);
            float body = 1f - Mathf.Exp(-0.9f * f); // soft, see-through edges, thick in the middle
            body *= 1f - Smooth(0.8f, 0.97f, r); // round fade inside the tile

            // Wisps: the thin parts break up, the thick middle stays solid
            float fine = Fbm(u * 9f + ny, v * 9f + nx, 4);
            float a = body * Mathf.Lerp(Smooth(0.2f, 0.75f, fine), 1f, Smooth(0.55f, 0.95f, body)) * 0.9f;

            // Soft light from above: brighter where the cloud's surface faces up, gentle shadow underneath
            float facingUp = (f - Field(u, v + e)) / e;
            float shade = 0.9f + 0.08f * facingUp / (Mathf.Abs(facingUp) + 6f) + (fine - 0.5f) * 0.08f;
            byte c = (byte)(Mathf.Clamp(shade, 0.74f, 1f) * 255f);
            px[(oy + y) * stride + ox + x] = new Color32(c, c, c, (byte)(Mathf.Clamp01(a) * 255f));
        }
    }

    static Texture2D Finish(Color32[] px, int w, int h, string name)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
        {
            name = name,
            hideFlags = HideFlags.DontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4,
        };
        tex.SetPixels32(px);
        tex.Apply(true, true);
        return tex;
    }

    /// <summary>
    /// 2x2 atlas of small irregular lumps (a clump of wet sand, a fleck of soil, a pebble).
    /// Lit from the top-left so they read as solid bits. White: the effect's colour decides the final colour.
    /// </summary>
    public static Texture2D ChunkAtlas()
    {
        if (chunkAtlas != null) return chunkAtlas;
        const int C = 64;
        int w = ChunkCols * C, h = ChunkRows * C;
        var px = new Color32[w * h];
        for (int row = 0; row < ChunkRows; row++)
        for (int col = 0; col < ChunkCols; col++)
        {
            int seed = 70 + row * 2 + col;
            for (int y = 0; y < C; y++)
            for (int x = 0; x < C; x++)
            {
                float u = (x + 0.5f) / C * 2f - 1f, v = (y + 0.5f) / C * 2f - 1f;
                float ang = Mathf.Atan2(v, u);
                // Lumpy outline: radius changes with the angle (a few bumps, different per shape)
                float edge = 0.6f * (1f + 0.1f * Mathf.Sin(2f * ang + seed) + 0.07f * Mathf.Sin(3f * ang + seed * 1.7f)
                                        + 0.05f * Mathf.Sin(5f * ang + seed * 2.3f)
                                        + 0.3f * (Fbm(Mathf.Cos(ang) * 1.5f + seed, Mathf.Sin(ang) * 1.5f + seed, 3) - 0.5f));
                float r = Mathf.Sqrt(u * u + v * v);
                float a = 1f - Smooth(edge - 0.08f, edge + 0.02f, r);
                // Rounded: brighter towards the top-left, a dark rim
                float light = 0.78f + 0.22f * Mathf.Clamp(-u * 0.6f + v * 0.8f, -1f, 1f) * (1f - r / Mathf.Max(edge, 0.01f) * 0.4f);
                light *= 1f - 0.35f * Smooth(edge * 0.6f, edge, r);
                light *= 0.85f + 0.3f * (Fbm(u * 8f + seed, v * 8f, 2) - 0.5f);
                byte c = (byte)(Mathf.Clamp01(light) * 255f);
                px[(row * C + y) * w + col * C + x] = new Color32(c, c, c, (byte)(Mathf.Clamp01(a) * 255f));
            }
        }
        return chunkAtlas = Finish(px, w, h, "FX Chunk Atlas");
    }

    /// <summary>A thin, tapered, slightly curved blade of grass, pointing up the texture. White with a darker middle vein.</summary>
    public static Texture2D BladeTexture()
    {
        if (bladeTexture != null) return bladeTexture;
        const int S = 64;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S;   // v: 0 base .. 1 tip
            float centre = 0.25f * v * v;                              // bends to one side towards the tip
            float halfWidth = Mathf.Lerp(0.13f, 0.005f, Mathf.Pow(v, 0.8f));
            float d = Mathf.Abs(u - centre);
            float a = (1f - Smooth(halfWidth * 0.6f, halfWidth + 0.03f, d)) * Smooth(0f, 0.06f, v) * (1f - Smooth(0.94f, 1f, v));
            float shade = Mathf.Lerp(0.78f, 1f, Smooth(0f, halfWidth, d)) * Mathf.Lerp(0.85f, 1f, v); // vein and darker base
            byte c = (byte)(shade * 255f);
            px[y * S + x] = new Color32(c, c, c, (byte)(Mathf.Clamp01(a) * 255f));
        }
        return bladeTexture = Finish(px, S, S, "FX Grass Blade");
    }

    /// <summary>
    /// 2x2 atlas of wood bits, pointing up the texture: a long thin splinter, a wedge-shaped chip,
    /// a short blocky chunk and a ragged flake of bark. Streaks of grain along the length. White.
    /// </summary>
    public static Texture2D SplinterAtlas()
    {
        if (splinterAtlas != null) return splinterAtlas;
        const int C = 128;
        int w = SplinterCols * C, h = SplinterRows * C;
        var px = new Color32[w * h];
        float[] halfLength = { 0.94f, 0.78f, 0.52f, 0.66f };
        float[] halfWidth = { 0.075f, 0.22f, 0.26f, 0.34f };
        float[] jag = { 0.35f, 0.3f, 0.2f, 0.7f };
        for (int i = 0; i < 4; i++)
        {
            int ox = (i % 2) * C, oy = (i / 2) * C, seed = 40 + i * 13;
            for (int y = 0; y < C; y++)
            for (int x = 0; x < C; x++)
            {
                float u = (x + 0.5f) / C * 2f - 1f, v = (y + 0.5f) / C * 2f - 1f;
                float t = v / halfLength[i];                       // -1 .. 1 along the length
                float s = u - 0.12f * t * t * (i == 0 ? 1f : 0.4f); // a slight bend
                float at = Mathf.Abs(t);
                float profile;
                switch (i)
                {
                    case 0: profile = 1f - Mathf.Pow(at, 1.6f); break;                      // pointed at both ends
                    case 1: profile = Mathf.Lerp(1f, 0.12f, (t + 1f) * 0.5f) * (1f - Mathf.Pow(at, 6f)); break; // wedge
                    case 2: profile = 1f - Mathf.Pow(at, 5f); break;                        // blocky
                    default: profile = 1f - t * t; break;                                   // flake
                }
                // Torn edges: each side gets its own wobble
                float side = s < 0f ? 0f : 7f;
                float edge = halfWidth[i] * Mathf.Max(0f, profile) * (1f + jag[i] * (Fbm(t * 5f + seed, side + seed, 3) - 0.5f) * 2f);
                float aa = 1.6f / C * 2f;
                float a = (1f - Smooth(edge - aa, edge + aa * 0.5f, Mathf.Abs(s))) * (1f - Smooth(0.97f, 1.02f, at));
                // Grain: fine streaks running along the length; bark is mottled and darker in cracks
                float grain = i == 3
                    ? 0.7f + 0.45f * (Fbm(u * 9f + seed, v * 5f, 3) - 0.5f) * 2f - 0.25f * Smooth(0.55f, 0.7f, Fbm(u * 14f + seed, v * 3f, 2))
                    : 0.86f + 0.14f * Mathf.Sin(s * 60f + 6f * Fbm(s * 4f + seed, t * 1.5f, 2)) * (0.6f + 0.4f * Fbm(s * 20f, t * 4f + seed, 2));
                float light = Mathf.Lerp(0.8f, 1f, Smooth(-edge, edge, s)) * grain;   // one long edge in shade
                byte c = (byte)(Mathf.Clamp01(light) * 255f);
                px[(oy + y) * w + ox + x] = new Color32(c, c, c, (byte)(Mathf.Clamp01(a) * 255f));
            }
        }
        return splinterAtlas = Finish(px, w, h, "FX Splinter Atlas");
    }

    /// <summary>
    /// 2x2 atlas of leaves, stalk at the bottom, tip at the top: a long narrow palm leaflet, a broad pointed leaf,
    /// a small oval leaf and a dry, curled, ragged one. Midrib and side veins slightly darker. White.
    /// </summary>
    public static Texture2D LeafAtlas()
    {
        if (leafAtlas != null) return leafAtlas;
        const int C = 128;
        int w = LeafCols * C, h = LeafRows * C;
        var px = new Color32[w * h];
        for (int i = 0; i < 4; i++)
        {
            int ox = (i % 2) * C, oy = (i / 2) * C, seed = 90 + i * 17;
            float halfLength = i == 0 ? 0.96f : i == 2 ? 0.66f : 0.86f;
            for (int y = 0; y < C; y++)
            for (int x = 0; x < C; x++)
            {
                float u = (x + 0.5f) / C * 2f - 1f, v = (y + 0.5f) / C * 2f - 1f;
                float t = v / halfLength;                                   // -1 stalk .. 1 tip
                float bend = i == 0 ? 0.18f : i == 3 ? 0.1f : 0.05f;
                float s = u - bend * (t + 1f) * (t + 1f) * 0.25f;
                float k = Mathf.Clamp01((t + 1f) * 0.5f);                   // 0 .. 1 along the leaf
                float width;
                switch (i)
                {
                    case 0: width = 0.12f * Mathf.Pow(Mathf.Sin(Mathf.PI * k), 0.6f) * (1f - 0.35f * k); break;
                    case 2: width = 0.4f * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t)); break;
                    default: width = 0.46f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.8f)), 0.85f); break;
                }
                if (i == 3) width *= 1f + 0.45f * (Fbm(t * 6f + seed, s < 0f ? 0f : 5f, 3) - 0.5f) * 2f; // ragged dry edge
                float aa = 1.6f / C * 2f;
                float a = (1f - Smooth(width - aa, width + aa * 0.5f, Mathf.Abs(s))) * (1f - Smooth(0.97f, 1.02f, Mathf.Abs(t)));
                // A little stalk below the blade (not on the palm leaflet)
                if (i != 0 && t < -0.85f && t > -1.15f)
                    a = Mathf.Max(a, (1f - Smooth(0.015f, 0.03f, Mathf.Abs(s))) * (1f - Smooth(1.08f, 1.15f, -t)));

                float d = Mathf.Abs(s);
                float midrib = 1f - 0.22f * (1f - Smooth(0.006f, 0.022f, d));
                float veins = i == 0 ? 1f : 1f - 0.1f * Smooth(0.82f, 0.96f, Mathf.Abs(Mathf.Repeat(t * 4.5f - d * 3.2f, 1f) - 0.5f) * 2f);
                float rim = Mathf.Lerp(1f, 0.82f, Smooth(width * 0.55f, width, d));
                float fold = i == 3 ? (s < 0f ? 0.78f : 1f) : Mathf.Lerp(0.9f, 1f, Smooth(-width, width, s));
                float mottle = 0.92f + 0.16f * (Fbm(u * 7f + seed, v * 7f, 3) - 0.5f) * 2f;
                float light = midrib * veins * rim * fold * mottle;
                byte c = (byte)(Mathf.Clamp01(light) * 255f);
                px[(oy + y) * w + ox + x] = new Color32(c, c, c, (byte)(Mathf.Clamp01(a) * 255f));
            }
        }
        return leafAtlas = Finish(px, w, h, "FX Leaf Atlas");
    }

    /// <summary>
    /// Make a particle material solid with a cut-out edge (writes depth, no sorting problems). For solid bits like
    /// splinters and leaves. Fading the particle's alpha then eats away at its edges instead of making it see-through.
    /// </summary>
    public static void MakeCutout(Material m, float cutoff) => SetCutout(m, cutoff);

    /// <summary>
    /// 4x4 flipbook of one flame tongue licking upwards (play frames 0..15 over the particle's life):
    /// a rounded base and a flickering, pointed tip that wobbles, stretches thinner and breaks up at the top
    /// as the frames go on. Brighter in the middle. White: the effect's colour over lifetime makes it yellow / orange.
    /// </summary>
    public static Texture2D FlameAtlas()
    {
        if (flameAtlas != null) return flameAtlas;
        const int C = 128;
        int w = FlameCols * C, h = FlameRows * C;
        var px = new Color32[w * h];
        int frames = FlameCols * FlameRows;
        for (int f = 0; f < frames; f++)
        {
            float t = f / (frames - 1f);               // 0 = just born .. 1 = burning out
            int ox = (f % FlameCols) * C, oy = (FlameRows - 1 - f / FlameCols) * C; // frame 0 at the top-left
            float scroll = t * 2.2f;                    // the noise rises through the flame
            for (int y = 0; y < C; y++)
            for (int x = 0; x < C; x++)
            {
                float u = (x + 0.5f) / C * 2f - 1f, v = (y + 0.5f) / C; // u -1..1, v 0 bottom .. 1 top
                // Wobble: more at the top than at the base, like a real flame
                float wob = (Fbm(v * 2.6f - scroll, 3.7f, 3) - 0.5f) * 0.95f * v * v;
                float uu = u - wob;
                float vv = v + (Fbm(u * 2.5f + 9f, v * 3f - scroll * 1.3f, 2) - 0.5f) * 0.14f;
                // Teardrop: round bottom, pointed tip; gets taller and thinner as it burns out
                float stretch = Mathf.Lerp(0.82f, 1.05f, t);
                float k = Mathf.Clamp01(vv / stretch);
                float width = 0.5f * Mathf.Pow(1f - k, 0.85f) * Mathf.Sqrt(Smooth(0f, 0.3f, k)) * Mathf.Lerp(1f, 0.62f, t);
                float d = Mathf.Abs(uu) / Mathf.Max(width, 0.001f);
                float a = 1f - Smooth(0.45f, 1f, d);
                a *= Smooth(0f, 0.06f, v) * (1f - Smooth(0.9f, 1f, v));
                // Breaks into licks and holes near the top, more so later in its life
                float tear = Fbm(uu * 4f + 4f, vv * 5.5f - scroll * 2f, 4);
                a *= Smooth(0.28f, 0.52f, tear + 0.72f - vv * (0.7f + 0.55f * t));
                a *= 1f - 0.45f * t * t;                // fades as it burns out
                float core = (1f - Smooth(0f, 0.75f, d)) * (1f - Smooth(0.2f, 0.75f, v));
                byte c = (byte)(Mathf.Clamp01(0.62f + 0.38f * core) * 255f);
                px[(oy + y) * w + ox + x] = new Color32(c, c, c, (byte)(Mathf.Clamp01(a) * 255f));
            }
        }
        return flameAtlas = Finish(px, w, h, "FX Flame Atlas");
    }

    /// <summary>A soft round glow with a small hot centre (embers, sparks, the glow of the coals). White.</summary>
    /// <summary>A small four-pointed star of light: a bright centre with thin rays (a glint on something new). White.</summary>
    public static Texture2D GlintTexture()
    {
        if (glintTexture != null) return glintTexture;
        const int S = 128;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
            float au = Mathf.Abs(u), av = Mathf.Abs(v);
            float r2 = u * u + v * v;
            // Long rays along the axes, shorter faint ones on the diagonals, a soft core
            float rays = Mathf.Exp(-au * 40f) * Mathf.Pow(Mathf.Max(0f, 1f - av), 2.5f)
                       + Mathf.Exp(-av * 40f) * Mathf.Pow(Mathf.Max(0f, 1f - au), 2.5f);
            float du = Mathf.Abs(u - v) * 0.7071f, dv = Mathf.Abs(u + v) * 0.7071f;
            float diag = 0.35f * (Mathf.Exp(-du * 60f) * Mathf.Pow(Mathf.Max(0f, 1f - dv * 2f), 2f)
                                + Mathf.Exp(-dv * 60f) * Mathf.Pow(Mathf.Max(0f, 1f - du * 2f), 2f));
            float a = rays + diag + Mathf.Exp(-r2 * 30f) + 0.35f * Mathf.Exp(-r2 * 6f);
            px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
        }
        return glintTexture = Finish(px, S, S, "FX Glint");
    }

    public static Texture2D GlowTexture()
    {
        if (glowTexture != null) return glowTexture;
        const int S = 64;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
            float r2 = u * u + v * v;
            float a = Mathf.Exp(-r2 * 5f) * (1f - Smooth(0.7f, 1f, Mathf.Sqrt(r2))) + 0.6f * Mathf.Exp(-r2 * 40f);
            px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
        }
        return glowTexture = Finish(px, S, S, "FX Glow");
    }

    /// <summary>
    /// Make a particle material add light instead of covering what's behind (fire, embers, glows): black = invisible,
    /// overlapping flames get brighter. <paramref name="brightness"/> above 1 makes it glow with bloom.
    /// </summary>
    public static void MakeAdditive(Material m, float brightness)
    {
        if (m == null) return;
        m.SetFloat("_Blend", 2f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.Zero);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
        m.SetColor("_BaseColor", new Color(brightness, brightness, brightness, 1f));
    }

    static void SetCutout(Material m, float cutoff)
    {
        if (m == null) return;
        m.SetFloat("_Surface", 0f);
        m.SetFloat("_AlphaClip", 1f);
        m.SetFloat("_Cutoff", cutoff);
        m.SetFloat("_SrcBlend", (float)BlendMode.One);
        m.SetFloat("_DstBlend", (float)BlendMode.Zero);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.Zero);
        m.SetFloat("_ZWrite", 1f);
        m.SetOverrideTag("RenderType", "TransparentCutout");
        m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.EnableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)RenderQueue.AlphaTest;
    }

    /// <summary>
    /// The average colour of any texture (even ones that aren't readable), done once per texture on the GPU.
    /// Used to make dust and grains the same colour as the ground they come from.
    /// </summary>
    public static Color AverageColor(Texture texture)
    {
        if (texture == null) return Color.white;
        if (averageColors.TryGetValue(texture, out Color cached)) return cached;

        const int S = 8;
        var rt = RenderTexture.GetTemporary(S, S, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var previous = RenderTexture.active;
        Graphics.Blit(texture, rt); // the GPU shrinks it (mipmaps do the averaging)
        RenderTexture.active = rt;
        var read = new Texture2D(S, S, TextureFormat.RGBA32, false, false);
        read.ReadPixels(new Rect(0, 0, S, S), 0, 0, false);
        read.Apply(false);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);

        // Weighted by alpha, so the see-through parts of a leaf or grass texture don't count
        Color sum = Color.clear;
        float weight = 0f;
        foreach (Color c in read.GetPixels()) { sum += c * c.a; weight += c.a; }
        Object.Destroy(read);
        Color avg = weight > 0.01f ? sum / weight : Color.white;
        avg.a = 1f;
        averageColors[texture] = avg;
        return avg;
    }

    // ------------------------------------------------------------------ Noise

    public static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    static uint Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }

    static float Hash01(int x, int y, int seed) => (Hash(x, y, seed) & 0xFFFFFF) / 16777215f;

    static float ValueNoise(float x, float y)
    {
        int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = Hash01(ix, iy, 7), b = Hash01(ix + 1, iy, 7);
        float c = Hash01(ix, iy + 1, 7), d = Hash01(ix + 1, iy + 1, 7);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    // Layered noise, 0..1
    static float Fbm(float x, float y, int octaves)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += ValueNoise(x, y) * amp;
            norm += amp;
            x = x * 2.03f + 5.2f;
            y = y * 2.03f + 1.3f;
            amp *= 0.5f;
        }
        return sum / norm;
    }

    // Cellular noise: 1 on the walls between neighbouring bubbles, 0 in the middle of a bubble.
    static float BubbleWalls(float x, float y, int seed, float width = 0.16f)
    {
        int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
        float f1 = 9f, f2 = 9f;
        for (int j = -1; j <= 1; j++)
        for (int i = -1; i <= 1; i++)
        {
            int cx = ix + i, cy = iy + j;
            float px = cx + 0.1f + 0.8f * Hash01(cx, cy, seed);
            float py = cy + 0.1f + 0.8f * Hash01(cx, cy, seed + 31);
            float dx = px - x, dy = py - y;
            float dd = dx * dx + dy * dy;
            if (dd < f1) { f2 = f1; f1 = dd; }
            else if (dd < f2) f2 = dd;
        }
        float gap = Mathf.Sqrt(f2) - Mathf.Sqrt(f1);
        return 1f - Smooth(0f, width, gap);   // width: how thick and soft the walls between bubbles are
    }
}
