using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A subtle air trail behind something flying fast (a thrown spear, an arrow), so the eye can follow it:
///   a faint pale streak, two fine wind threads that twist around it, and now and then a little wisp of
///   disturbed air left hanging behind. It fades in a fraction of a second and is soft near the camera,
///   so a spear thrown from your hand doesn't smear across the screen.
///
/// Nothing to set up. One line, once per projectile (calling it again just returns the same trail):
///   ProjectileTrailFX.Attach(spearTransform, () => spear.IsFlying);   // trail only while this is true
///   ProjectileTrailFX.Attach(arrowTransform, 0.8f);                   // trail whenever it moves fast
/// It shows only above <see cref="minSpeed"/>, stops when the thing lands, and a pooled arrow that gets
/// moved back to its hole (or switched off) never draws a line across the room. If the projectile is
/// destroyed, the trail finishes fading and removes itself.
/// To see it: Play mode, Tools > Particles > Test Projectile Trail (throws a stand-in spear from the camera).
/// </summary>
[DefaultExecutionOrder(10000)] // after the things that move projectiles
public class ProjectileTrailFX : MonoBehaviour
{
    public static bool Enabled = true;

    [Tooltip("Below this speed (m/s) there's no trail.")]
    public float minSpeed = 5f;
    [Tooltip("Size of the trail (1 = a spear).")]
    public float size = 1f;
    [Tooltip("How long the streak stays visible behind it (seconds).")]
    public float trailTime = 0.9f;

    Transform target;
    Func<bool> isFlying;
    TrailRenderer streak;
    TrailRenderer[] threads;
    // Wind threads twisting around the flight line: radius (m), turn speed (deg/s), start angle, width (m)
    static readonly Vector4[] ThreadLayout =
    {
        new Vector4(0.055f,  1300f,   0f, 0.016f),
        new Vector4(0.055f,  1300f, 180f, 0.016f),
        new Vector4(0.11f,   -700f,  90f, 0.01f),
        new Vector4(0.11f,   -700f, 270f, 0.01f),
    };
    Vector3 lastPos;
    bool hadTarget, wasEmitting;
    float twist, wispDistance;

    static Material streakMat, threadMat;
    static Texture2D ribbonTexture;
    static ParticleSystem wisps;
    static bool loggedOnce;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetLog() { loggedOnce = false; }
    static readonly Dictionary<Transform, ProjectileTrailFX> trails = new Dictionary<Transform, ProjectileTrailFX>();

    // ------------------------------------------------------------------ Attaching

    /// <summary>An air trail for <paramref name="projectile"/>, shown while it flies fast (and <paramref name="whileTrue"/> says so, if given).</summary>
    public static ProjectileTrailFX Attach(Transform projectile, Func<bool> whileTrue = null) => Attach(projectile, 1f, whileTrue);

    /// <summary>Same, with a size: 1 for a spear, about 0.8 for an arrow.</summary>
    public static ProjectileTrailFX Attach(Transform projectile, float size, Func<bool> whileTrue = null)
    {
        if (projectile == null) return null;
        if (trails.TryGetValue(projectile, out ProjectileTrailFX existing) && existing != null)
        {
            existing.size = size;
            if (whileTrue != null) existing.isFlying = whileTrue;
            return existing;
        }

        // Its own object at the scene root: held items are drawn on their own layer by an overlay camera,
        // and the trail mustn't take the projectile's scale either.
        var go = new GameObject("Air Trail (" + projectile.name + ")");
        var fx = go.AddComponent<ProjectileTrailFX>();
        fx.target = projectile;
        fx.size = size;
        fx.isFlying = whileTrue;
        fx.hadTarget = true;
        fx.lastPos = projectile.position;
        fx.Build();
        if (trails.Count > 64) Forget();
        trails[projectile] = fx;
        return fx;
    }

    static void Forget()
    {
        var gone = new List<Transform>();
        foreach (var kv in trails) if (kv.Key == null || kv.Value == null) gone.Add(kv.Key);
        foreach (var t in gone) trails.Remove(t);
    }

    // ------------------------------------------------------------------ Every frame

    void LateUpdate()
    {
        if (target == null)
        {
            // The projectile is gone: let what's left fade, then tidy up
            SetEmitting(false);
            if (hadTarget) { hadTarget = false; Destroy(gameObject, trailTime + 0.2f); }
            return;
        }

        Vector3 pos = target.position;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        Vector3 step = pos - lastPos;
        float dist = step.magnitude;
        lastPos = pos;

        bool active = target.gameObject.activeInHierarchy;
        if (!active || dist > Mathf.Max(2f, 90f * dt))
        {
            // Switched off, or jumped (a pooled arrow sent back to its hole): no line across the gap
            SetEmitting(false);
            Clear();
            transform.position = pos;
            return;
        }

        float speed = dist / dt;
        bool emit = Enabled && speed >= minSpeed && (isFlying == null || isFlying());
        if (emit && !wasEmitting)
        {
            if (!loggedOnce) { loggedOnce = true; Debug.Log("Air trail: started on \"" + target.name + "\" at " + speed.ToString("0.0") + " m/s (shown once per Play session)."); }
            Clear();
            Colour();                                   // match the light of the moment
        }
        Vector3 dir = dist > 1e-5f ? step / dist : target.forward;

        // The threads twist around the flight line
        twist += dt * 1300f;
        Vector3 side = Vector3.Cross(dir, Vector3.up);
        if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(dir, Vector3.right);
        side.Normalize();
        transform.position = pos;
        streak.transform.position = pos;
        for (int i = 0; i < threads.Length; i++)
        {
            Vector4 k = ThreadLayout[i];
            float angle = k.z + twist * (k.y / 1300f);
            threads[i].transform.position = pos + Quaternion.AngleAxis(angle, dir) * side * (k.x * size);
        }
        SetEmitting(emit);

        // Now and then a small wisp of air is left hanging behind
        if (emit && wisps != null)
        {
            wispDistance += dist;
            while (wispDistance > 0.18f)
            {
                wispDistance -= 0.18f;
                Wisp(pos - dir * (0.15f + wispDistance), dir * speed, side, dir);
            }
        }
    }

    void SetEmitting(bool on)
    {
        if (on == wasEmitting) return;
        wasEmitting = on;
        streak.emitting = on;
        foreach (var t in threads) t.emitting = on;
    }

    void Clear() { streak.Clear(); foreach (var t in threads) t.Clear(); }

    void OnDestroy()
    {
        if (target != null && trails.TryGetValue(target, out ProjectileTrailFX t) && t == this) trails.Remove(target);
    }

    static void Wisp(Vector3 at, Vector3 velocity, Vector3 side, Vector3 dir)
    {
        float light = ParticleFX.SceneBrightness();
        var p = new ParticleSystem.EmitParams
        {
            position = at + UnityEngine.Random.insideUnitSphere * 0.04f,
            // dragged along a little, and pushed out sideways like a wake
            velocity = velocity * 0.05f + (Quaternion.AngleAxis(UnityEngine.Random.value * 360f, dir) * side) * UnityEngine.Random.Range(0.15f, 0.4f),
            startSize = UnityEngine.Random.Range(0.09f, 0.16f),
            startLifetime = UnityEngine.Random.Range(0.9f, 1.5f),
            rotation = UnityEngine.Random.value * 360f,
            startColor = ParticleFX.Lit(new Color(0.92f, 0.94f, 0.96f, UnityEngine.Random.Range(0.14f, 0.22f)), Mathf.Max(light, 0.6f)),
        };
        wisps.Emit(p, 1);
    }

    // ------------------------------------------------------------------ Building it

    void Build()
    {
        Materials();
        streak = NewTrail("Streak", streakMat, 0.12f, trailTime);
        threads = new TrailRenderer[ThreadLayout.Length];
        for (int i = 0; i < threads.Length; i++)
            threads[i] = NewTrail("Thread " + i, threadMat, ThreadLayout[i].w, trailTime * (i < 2 ? 0.85f : 0.65f));
        Colour();
        wasEmitting = false;
        streak.emitting = false;
        foreach (var t in threads) t.emitting = false;
        if (wisps == null) MakeWisps();
    }

    TrailRenderer NewTrail(string name, Material m, float width, float time)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var t = go.AddComponent<TrailRenderer>();
        t.sharedMaterial = m;
        t.time = time;
        t.minVertexDistance = 0.04f;
        t.widthMultiplier = width * size;
        t.widthCurve = new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.1f, 1f), new Keyframe(0.55f, 0.75f), new Keyframe(1f, 0f)); // tapers away behind
        t.alignment = LineAlignment.View;
        t.textureMode = LineTextureMode.Stretch;
        t.numCapVertices = 2;
        t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        t.receiveShadows = false;
        t.generateLightingData = false;
        t.autodestruct = false;
        t.emitting = false;
        return t;
    }

    // Pale air, dimmed in the dark like the other effects
    void Colour()
    {
        float light = ParticleFX.SceneBrightness();
        streak.colorGradient = Fade(light, 0.38f);
        for (int i = 0; i < threads.Length; i++) threads[i].colorGradient = Fade(light, i < 2 ? 0.65f : 0.4f);
    }

    static Gradient Fade(float light, float alpha)
    {
        Color c = ParticleFX.Lit(new Color(0.93f, 0.95f, 0.98f), Mathf.Max(light, 0.6f));   // air is pale: never darker than this, or it vanishes at dusk
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, 0.08f), new GradientAlphaKey(alpha * 0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    static void Materials()
    {
        if (streakMat != null) return;
        // Soft across the ribbon, with faint streaks along it so it reads as moving air, not a solid line
        streakMat = ParticleFX.GetMaterial("FX Air Streak", RibbonTexture(), 0f);
        ParticleFX.SetCameraFade(streakMat, 0.15f, 0.6f);
        threadMat = ParticleFX.GetMaterial("FX Air Thread", RibbonTexture(), 0f);
        ParticleFX.SetCameraFade(threadMat, 0.15f, 0.6f);
    }

    static Texture2D RibbonTexture()
    {
        if (ribbonTexture != null) return ribbonTexture;
        const int W = 128, H = 32;
        var px = new Color32[W * H];
        var rng = new System.Random(7);
        var lanes = new float[H];
        for (int y = 0; y < H; y++) lanes[y] = 0.75f + 0.25f * (float)rng.NextDouble();
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float v = (y + 0.5f) / H * 2f - 1f;
            float across = Mathf.Exp(-v * v * 4f) * (1f - ParticleFX.Smooth(0.75f, 1f, Mathf.Abs(v)));
            float u = (x + 0.5f) / W;
            float along = lanes[y] * (0.85f + 0.15f * Mathf.Sin(u * 40f + y * 1.7f));   // streaky
            byte a = (byte)(Mathf.Clamp01(across * along) * 255f);
            px[y * W + x] = new Color32(255, 255, 255, a);
        }
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "FX Air Ribbon", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        t.SetPixels32(px);
        t.Apply(false, true);
        return ribbonTexture = t;
    }

    static void MakeWisps()
    {
        var root = new GameObject("Air Trail Wisps");
        var m = ParticleFX.GetMaterial("FX Air Wisp", ParticleFX.PuffAtlas(), 0.2f);
        ParticleFX.SetCameraFade(m, 0.15f, 0.5f);
        wisps = ParticleFX.NewSystem("Wisps", root.transform, m, 400);
        ParticleFX.UseAtlas(wisps, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(wisps, 3f);
        var sz = wisps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 1f, 2f);
        var col = wisps.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.1f, 0.3f);
        var rot = wisps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
    }
}
