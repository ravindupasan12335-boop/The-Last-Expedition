using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// After rain, the trees and buildings keep dripping.
///
///   While it rains everything soaks up (about 30 s of rain = fully wet). When the rain stops, the leaves of the
///   trees and the roof edges and corners of buildings (built structures and the temple roofs) drip for a few
///   minutes, slower and slower as they dry. Each drop swells, lets go, falls and lands with a tiny splash
///   (a ripple if it lands in water), and you HEAR it land: the drip sound plays at the same spot at the same
///   moment (WaterAudio.Drip).
///
/// Works by itself in Play mode, near the camera only (22 m). Rain comes from the RainController, so storms from
/// the WeatherDirector make things wet too. Tools > Audio > Soak Trees And Roofs Now (Play mode) wets everything
/// at once to see and hear it without waiting for rain.
/// </summary>
public class AfterRainDrips : MonoBehaviour
{
    public static bool Enabled = true;
    /// <summary>How long things keep dripping after the rain stops (minutes).</summary>
    public static float DryMinutes = 4f;
    /// <summary>0 = dry, 1 = soaked.</summary>
    public static float Wetness { get; private set; }
    public static int SpotCount => instance != null ? instance.spots.Count : 0;

    const float Range = 22f;
    const int MaxSpots = 70;

    struct Spot { public Vector3 from, to; public bool water; public float every, next; }
    struct Pending { public float time, fall; public Vector3 at; public bool water; public byte kind; }   // 0 = let go, 1 = lands

    static AfterRainDrips instance;
    static bool hooked;

    readonly List<Spot> spots = new List<Spot>();
    readonly List<Pending> pending = new List<Pending>();
    readonly List<Vector4> crowns = new List<Vector4>();
    readonly List<Bounds> structures = new List<Bounds>();
    ParticleSystem beads, drops, splash;
    RainController rain;
    float nextFind, nextScan, nextStructures, light = 0.7f;
    Vector3 scannedAt = new Vector3(1e9f, 0f, 0f);

    // ------------------------------------------------------------------ API

    /// <summary>Make everything soaked right now (as if it just stopped raining).</summary>
    public static void Soak()
    {
        Ensure();
        if (instance == null) return;
        Wetness = 1f;
        instance.nextScan = 0f;
        instance.scannedAt = new Vector3(1e9f, 0f, 0f);
    }

    // ------------------------------------------------------------------ Setup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; Wetness = 0f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Ensure(); };
    }

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("After Rain Drips");
        instance = go.AddComponent<AfterRainDrips>();
        instance.Build();
    }

    void Build()
    {
        var waterMat = ParticleFX.GetMaterial("FX Rain Drip Water", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(waterMat, 0.05f, 0.15f);

        // The bead swelling on the leaf tip / roof edge before it lets go
        beads = ParticleFX.NewSystem("Beads", transform, waterMat, 120);
        var sz = beads.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.25f, 0.8f, 0.9f, 1f, 1.15f);

        // The falling drop: a thin streak. Its lifetime is set so it ends exactly where it lands.
        drops = ParticleFX.NewSystem("Drops", transform, waterMat, 160);
        var main = drops.main;
        main.gravityModifier = 1f;
        var r = drops.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.025f;
        r.lengthScale = 2f;

        // A tiny crown of droplets where it lands
        splash = ParticleFX.NewSystem("Splash", transform, waterMat, 300);
        main = splash.main;
        main.gravityModifier = 1f;
        r = splash.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.02f;
        r.lengthScale = 1.2f;
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        float now = Time.time;

        // ---- How wet is everything?
        if ((rain == null || !rain.isActiveAndEnabled) && now >= nextFind)
        {
            nextFind = now + 2f;
            rain = FindFirstObjectByType<RainController>();
        }
        float raining = rain != null && rain.isActiveAndEnabled ? rain.VisibleIntensity : 0f;
        if (raining > 0.15f) Wetness = Mathf.MoveTowards(Wetness, 1f, dt / 30f);
        else Wetness = Mathf.MoveTowards(Wetness, 0f, dt / Mathf.Max(1f, DryMinutes * 60f));

        if (!Enabled || Wetness < 0.01f) { pending.Clear(); return; }
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;

        // ---- Where it drips (rescanned as you move)
        if (now >= nextScan && (eye - scannedAt).sqrMagnitude > 9f)
        {
            nextScan = now + 2f;
            scannedAt = eye;
            light = Mathf.Max(ParticleFX.SceneBrightness(), 0.2f);
            FindSpots(eye, now);
        }

        // Drying out: the drips come slower and slower (the last minute only now and then)
        float rate = Mathf.Lerp(0.12f, 1f, Mathf.Pow(Wetness, 0.7f));
        var p = new ParticleSystem.EmitParams();
        float range2 = Range * Range;
        for (int i = 0; i < spots.Count; i++)
        {
            Spot s = spots[i];
            if (now < s.next) continue;
            s.next = now + s.every / rate * Random.Range(0.75f, 1.3f);
            spots[i] = s;
            if ((s.from - eye).sqrMagnitude > range2) continue;

            float form = Random.Range(0.25f, 0.5f);
            p.position = s.from;
            p.velocity = Vector3.zero;
            p.startSize = 0.014f;
            p.startLifetime = form;
            p.startColor = ParticleFX.Lit(new Color(0.85f, 0.9f, 0.95f, 0.85f), light);
            beads.Emit(p, 1);
            float fall = Mathf.Max(0.05f, s.from.y - s.to.y);
            pending.Add(new Pending { time = now + form, at = s.from, fall = fall, kind = 0 });
            pending.Add(new Pending { time = now + form + FallTime(fall), at = s.to, water = s.water, kind = 1 });
        }

        for (int i = pending.Count - 1; i >= 0; i--)
        {
            Pending e = pending[i];
            if (now < e.time) continue;
            pending.RemoveAt(i);
            if (e.kind == 0) LetGo(e.at, e.fall);
            else Land(e.at, e.water);
        }
    }

    const float StartSpeed = 0.3f;

    static float FallTime(float h) => (-StartSpeed + Mathf.Sqrt(StartSpeed * StartSpeed + 2f * 9.81f * h)) / 9.81f;

    void LetGo(Vector3 at, float fall)
    {
        var p = new ParticleSystem.EmitParams
        {
            position = at + Vector3.down * 0.01f,
            velocity = Vector3.down * StartSpeed,
            startSize = 0.011f,
            startLifetime = Mathf.Max(0.05f, FallTime(Mathf.Max(0.05f, fall))),   // gone the moment it lands
            startColor = ParticleFX.Lit(new Color(0.85f, 0.9f, 0.95f, 0.75f), light),
        };
        drops.Emit(p, 1);
    }

    void Land(Vector3 at, bool water)
    {
        if (water) ParticleFX.Ripple(at, 0.15f);
        var p = new ParticleSystem.EmitParams();
        int n = Random.Range(3, 7);
        for (int i = 0; i < n; i++)
        {
            Vector2 d = Random.insideUnitCircle.normalized;
            p.position = at + Vector3.up * 0.01f;
            p.velocity = new Vector3(d.x, 0f, d.y) * Random.Range(0.25f, 0.6f) + Vector3.up * Random.Range(0.5f, 1.2f);
            p.startSize = Random.Range(0.004f, 0.008f);
            p.startLifetime = Random.Range(0.22f, 0.4f);
            p.startColor = ParticleFX.Lit(new Color(0.85f, 0.9f, 0.95f, 0.8f), light);
            splash.Emit(p, 1);
        }
        WaterAudio.Drip(at, water, 1f);
    }

    // ------------------------------------------------------------------ Finding the drip spots

    void FindSpots(Vector3 eye, float now)
    {
        // Keep the timing of spots that are still here, so drips don't all restart at once
        var old = new Dictionary<Vector3Int, Spot>();
        foreach (var s in spots) old[Key(s.from)] = s;
        spots.Clear();

        // Tree crowns: drips from the leaf tips all around the crown
        LeafFall.Ensure();
        LeafFall.GetCrowns(crowns);
        foreach (var c in crowns)
        {
            Vector3 centre = new Vector3(c.x, c.y, c.z);
            if (Flat(centre - eye) > Range) continue;
            var rng = new System.Random(Mathf.RoundToInt(c.x * 31f + c.z * 17f));
            int n = Mathf.Clamp(Mathf.RoundToInt(c.w * 1.6f), 2, 7);
            for (int i = 0; i < n; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = c.w * Mathf.Lerp(0.55f, 1f, (float)rng.NextDouble());
                Vector3 from = centre + new Vector3(Mathf.Cos(a) * r, -(float)rng.NextDouble() * 0.4f, Mathf.Sin(a) * r);
                AddSpot(from, rng, old, 0.8f, 3.5f);
            }
        }

        // Buildings: the roof edges and corners
        if (now >= nextStructures)
        {
            nextStructures = now + 10f;
            FindStructures();
        }
        foreach (var b in structures)
        {
            if (Flat(b.center - eye) > Range + b.extents.magnitude) continue;
            var rng = new System.Random(Mathf.RoundToInt(b.center.x * 13f + b.center.z * 29f));
            Vector3 mn = b.min, mx = b.max;
            // The four corners always drip; the rest spread along the edges
            Vector3[] corners = { new Vector3(mn.x, 0f, mn.z), new Vector3(mx.x, 0f, mn.z), new Vector3(mx.x, 0f, mx.z), new Vector3(mn.x, 0f, mx.z) };
            foreach (var corner in corners) EdgeSpot(corner, b, rng, old, 0.7f, 2f);
            float perimeter = 2f * (b.size.x + b.size.z);
            int n = Mathf.Clamp(Mathf.RoundToInt(perimeter / 1.6f), 2, 14);
            for (int i = 0; i < n; i++)
            {
                float t = (float)rng.NextDouble() * perimeter;
                Vector3 e;
                if (t < b.size.x) e = new Vector3(mn.x + t, 0f, mn.z);
                else if ((t -= b.size.x) < b.size.z) e = new Vector3(mx.x, 0f, mn.z + t);
                else if ((t -= b.size.z) < b.size.x) e = new Vector3(mx.x - t, 0f, mx.z);
                else e = new Vector3(mn.x, 0f, mx.z - (t - b.size.x));
                EdgeSpot(e, b, rng, old, 1.2f, 4f);
            }
        }

        // Too many: keep the nearest
        if (spots.Count > MaxSpots)
        {
            spots.Sort((x, y) => (x.from - eye).sqrMagnitude.CompareTo((y.from - eye).sqrMagnitude));
            spots.RemoveRange(MaxSpots, spots.Count - MaxSpots);
        }
    }

    // A roof edge: find the roof's height just inside the edge, then drip from just outside it
    void EdgeSpot(Vector3 edge, Bounds b, System.Random rng, Dictionary<Vector3Int, Spot> old, float everyMin, float everyMax)
    {
        Vector3 inward = new Vector3(b.center.x - edge.x, 0f, b.center.z - edge.z);
        if (inward.sqrMagnitude < 0.01f) return;
        inward.Normalize();
        Vector3 inside = edge + inward * 0.12f;
        inside.y = b.max.y + 0.5f;
        if (!Physics.Raycast(inside, Vector3.down, out RaycastHit roof, b.size.y + 1f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return;
        if (roof.point.y < b.min.y + b.size.y * 0.3f) return;     // no roof here (open side)
        Vector3 from = new Vector3(edge.x - inward.x * 0.06f, roof.point.y - 0.03f, edge.z - inward.z * 0.06f);
        AddSpot(from, rng, old, everyMin, everyMax);
    }

    void AddSpot(Vector3 from, System.Random rng, Dictionary<Vector3Int, Spot> old, float everyMin, float everyMax)
    {
        if (old.TryGetValue(Key(from), out Spot kept)) { spots.Add(kept); return; }
        // Straight down to whatever it lands on; skip spots inside a solid (the ray starts in something)
        if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return;
        if (hit.distance < 0.35f) return;
        var s = new Spot { from = from, to = hit.point };
        if (ParticleFX.InWater(hit.point + Vector3.up * 0.02f, out float surface) && surface < from.y - 0.1f)
        {
            s.water = true;
            s.to = new Vector3(hit.point.x, surface, hit.point.z);
        }
        s.every = Mathf.Lerp(everyMin, everyMax, (float)rng.NextDouble());
        s.next = Time.time + (float)rng.NextDouble() * s.every;
        spots.Add(s);
    }

    void FindStructures()
    {
        structures.Clear();
        foreach (var bf in FindObjectsByType<BuiltFrom>(FindObjectsSortMode.None)) AddBounds(bf);
        foreach (var r in FindObjectsByType<TempleRoundRoof>(FindObjectsSortMode.None)) AddBounds(r);
        foreach (var r in FindObjectsByType<TempleSquareRoof>(FindObjectsSortMode.None)) AddBounds(r);
        foreach (var r in FindObjectsByType<TempleStairsRoof>(FindObjectsSortMode.None)) AddBounds(r);
    }

    void AddBounds(Component c)
    {
        if (c == null || !c.gameObject.activeInHierarchy) return;
        bool any = false;
        Bounds b = default;
        foreach (var r in c.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (any && b.size.y > 0.8f && b.size.x > 0.8f && b.size.z > 0.8f) structures.Add(b);
    }

    static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 20f), Mathf.RoundToInt(p.y * 20f), Mathf.RoundToInt(p.z * 20f));
}
