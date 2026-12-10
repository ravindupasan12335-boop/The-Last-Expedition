using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Foam and spray along the line where the ocean meets the beach.
///
/// How it works:
///   1. Traces the shoreline from the ocean's shore map (where the seabed rises above sea level).
///   2. Near the camera, keeps spawning particles exactly at the water's edge. The edge moves up and down
///      the sand with the beach wash, so it is searched for every time (it matches the water you see).
///   3. Three layers:
///        Foam line    long thin streaks right on the edge, pushed up the beach by each wave
///        Foam patches bubbly froth on the shallow water behind the edge
///        Spray        droplets thrown up while a wave runs up the beach
///      Foam lies on the surface: flat on the water, tilted to match the slope on the sand, and fades
///      softly where it meets the ground (soft particles), so it never looks cut off.
///      When the water pulls back, foam left on the dry sand pops away quickly.
///
/// Put it on any GameObject in a scene with an OceanSurface (shore effects on). Works in Play mode.
/// Select it to see the traced shoreline (cyan lines point out to sea).
/// Soft edges need "Depth Texture" turned on in the URP asset (it is on in PC_RPAsset).
/// </summary>
[DisallowMultipleComponent]
public class ShorelineFoam : MonoBehaviour
{
    [Header("Ocean")]
    [Tooltip("Leave empty to use the ocean in the scene.")]
    public OceanSurface ocean;

    [Header("Shoreline")]
    [Tooltip("How finely the shoreline is traced (m). Smaller = more exact, more points.")]
    [Range(0.5f, 5f)] public float scanSpacing = 1.5f;
    [Tooltip("Particles only spawn on shoreline this close to the camera (m).")]
    [Min(5f)] public float activeRadius = 70f;
    [Tooltip("How far up/down the beach to look for the moving water edge (m). Raise it for very flat beaches.")]
    [Min(0.5f)] public float edgeSearchDistance = 8f;

    [Header("Foam line (streaks right on the edge)")]
    public bool foamLine = true;
    [Tooltip("Streaks per second, per metre of shoreline, while a wave runs up the beach.")]
    [Range(0f, 5f)] public float linePerMetre = 0.8f;
    public Vector2 lineSize = new Vector2(1.6f, 3.2f);
    public Vector2 lineLifetime = new Vector2(1.8f, 3.5f);

    [Header("Foam patches (froth on the shallow water)")]
    public bool foam = true;
    [Tooltip("Patches per second, per metre of shoreline (calm moments).")]
    [Range(0f, 5f)] public float foamPerMetre = 0.35f;
    [Tooltip("Extra patches while a wave is running up the beach (multiplier on top).")]
    [Range(0f, 6f)] public float foamOnRunUp = 2.5f;
    [Tooltip("How far out into the water new patches can appear behind the edge (m).")]
    [Range(0f, 4f)] public float foamBandWidth = 1.5f;
    public Vector2 foamSize = new Vector2(0.9f, 2f);
    public Vector2 foamLifetime = new Vector2(2.5f, 5f);

    [Header("Foam look")]
    [Tooltip("Colour of all foam. Changes show up right away, also on foam that is already there.")]
    public Color foamColor = new Color(1f, 1f, 1f, 0.9f);
    [Tooltip("Darken foam and spray with the scene's light (so it doesn't glow white at night). Off = exactly Foam Color.")]
    public bool matchSceneLight = true;
    [Tooltip("How closely foam rides the water up and down the beach (0 = stays where it spawned).")]
    [Range(0f, 1f)] public float followWater = 0.85f;
    [Tooltip("How quickly foam left on dry sand pops away (extra seconds of age per second).")]
    [Range(0f, 6f)] public float dryFadeSpeed = 2f;
    [Tooltip("Foam fades out over this distance where it meets the sand (m). Needs the depth texture.")]
    [Range(0.01f, 1f)] public float softEdge = 0.35f;
    [Tooltip("Most foam pieces alive at once, per layer. Lower this if it costs too much.")]
    [Range(100, 4000)] public int maxFoam = 1000;
    [Tooltip("Your own foam material (URP Particles shader, 4x2 texture sheet: row 1 patches, row 2 streaks). Empty = made for you.")]
    public Material foamMaterial;

    [Header("Spray (droplets as a wave hits the beach)")]
    public bool spray = true;
    [Tooltip("Droplets per second, per metre of shoreline, at the strongest moment of a wave.")]
    [Range(0f, 10f)] public float sprayPerMetre = 1.5f;
    public Vector2 spraySize = new Vector2(0.03f, 0.1f);
    public Vector2 sprayLifetime = new Vector2(0.5f, 1.1f);
    [Tooltip("How fast droplets jump up (m/s).")]
    public Vector2 sprayUpSpeed = new Vector2(1f, 2.8f);
    public Color sprayColor = new Color(0.92f, 0.97f, 1f, 0.8f);
    [Range(100, 4000)] public int maxSpray = 800;
    [Tooltip("Your own spray material (URP Particles shader). Empty = one is made for you.")]
    public Material sprayMaterial;

    [Header("Debug")]
    public bool showShorelineGizmos = true;

    struct ShorePoint
    {
        public Vector3 position;  // on the shoreline at sea level
        public Vector3 seaward;   // flat direction out to deeper water
        public float search;      // how far up/down the beach the water edge can be (m), from the slope here
    }

    class FoamLayer
    {
        public ParticleSystem system;
        public ParticleSystem.Particle[] buffer;
        public float budget;
    }

    const float Unknown = 9000f;    // GetSeabedDepth returns 10000 off the shore map
    const float Lift = 0.05f;       // keeps foam just above the surface
    const float MaxEdgeSpeed = 4f;  // m/s, foam never slides faster than this
    const float TiltDepth = 0.3f;   // water shallower than this: foam tilts to match the sand under it
    const int MaxShorePoints = 60000;
    const int MaxEmitsPerFrame = 48;   // per layer; was 120 (the long wreck beach hit it every frame: ~4 ms)
    // Performance: every particle is laid on the surface again only every RideSlices frames (round-robin; its velocity keeps
    // it moving in between), a shore point's water edge is reused for EdgeCacheSeconds, and at most this many new edge
    // searches run per frame. Each ocean height query costs several wave evaluations, so this was ~50 ms/frame before.
    const int RideSlices = 4;
    const int ShoreIterations = 2;   // wave search steps for water heights at the shore (exact = 4; waves are small here)
    const float EdgeCacheSeconds = 0.2f;
    const int MaxEdgeSearchesPerFrame = 40;

    /// <summary>How much foam the graphics preset allows: Low 35%, Medium 50%, High 60%, Ultra / Custom 85%.</summary>
    static float Detail => GameSettings.Preset == 0 ? 0.35f : GameSettings.Preset == 1 ? 0.5f : GameSettings.Preset == 2 ? 0.6f : 0.85f;

    readonly List<ShorePoint> shore = new List<ShorePoint>();
    readonly List<int> nearby = new List<int>();
    Vector3[] edgeCache = new Vector3[0];
    float[] edgeCacheTime = new float[0];   // when the edge was found (negative = never / not found)
    bool[] edgeCacheFound = new bool[0];
    int edgeSearchesThisFrame;
    int rideFrame;
    int scannedBake = -1;
    float scannedSpacing;
    Vector3 scannedCentre = new Vector3(float.MaxValue, 0f, 0f);
    bool scanHitLimit;
    float nearbyTimer;
    float sprayBudget;
    int edgeTries, edgeHits;
    float noOceanTime;
    bool warned;

    // For Tools > Particles > Shore Foam Status
    public int ShorePointCount => shore.Count;
    public int NearbyPointCount => nearby.Count;
    public int LiveFoam => (patches.system != null ? patches.system.particleCount : 0) + (lines.system != null ? lines.system.particleCount : 0);
    public int LiveSpray => spraySystem != null ? spraySystem.particleCount : 0;
    public float EdgeFoundRate => edgeTries > 0 ? (float)edgeHits / edgeTries : 0f;
    public Vector3 Centre => ViewCentre();

    // Where the player is looking from. Camera.main needs the "MainCamera" tag: if the player camera does not have it,
    // use any camera that is rendering, never this object (it can be far from the player).
    Vector3 ViewCentre()
    {
        Camera cam = Camera.main;
        if (cam == null && Camera.allCamerasCount > 0) cam = Camera.allCameras[0];
        return cam != null ? cam.transform.position : transform.position;
    }

    readonly FoamLayer patches = new FoamLayer();
    readonly FoamLayer lines = new FoamLayer();
    ParticleSystem spraySystem;

    // ------------------------------------------------------------------ Unity

    void OnEnable()
    {
        if (!Application.isPlaying) return;
        Material foamMat = foamMaterial != null ? foamMaterial : AutoFoamMaterial();
        Material sprayMat = sprayMaterial != null ? sprayMaterial : AutoSprayMaterial();
        patches.system = MakeFoamSystem("Shore Foam Patches", foamMat, 0);
        lines.system = MakeFoamSystem("Shore Foam Line", foamMat, 1);
        spraySystem = MakeSpraySystem("Shore Spray", sprayMat);
        ApplySettings();
        GameSettings.Changed += ApplySettings;
    }

    void OnDisable()
    {
        GameSettings.Changed -= ApplySettings;
        if (patches.system != null) Destroy(patches.system.gameObject);
        if (lines.system != null) Destroy(lines.system.gameObject);
        if (spraySystem != null) Destroy(spraySystem.gameObject);
        patches.system = lines.system = spraySystem = null;
    }

    void OnValidate()
    {
        FixRange(ref lineSize); FixRange(ref lineLifetime);
        FixRange(ref foamSize); FixRange(ref foamLifetime);
        FixRange(ref spraySize); FixRange(ref sprayLifetime); FixRange(ref sprayUpSpeed);
        if (Application.isPlaying && patches.system != null) ApplySettings();
    }

    static void FixRange(ref Vector2 r) { if (r.y < r.x) r.y = r.x; }

    void Update()
    {
        UpdateTints();
        if (!FindOcean())
        {
            noOceanTime += Time.deltaTime;
            if (!warned && noOceanTime > 3f)
            {
                warned = true;
                Debug.LogWarning(ocean == null ? "ShorelineFoam: no OceanSurface in the scene, so no shore foam."
                    : !ocean.isActiveAndEnabled ? "ShorelineFoam: the ocean is turned off, so no shore foam."
                    : "ShorelineFoam: the ocean has no shore map (turn its shore effects on), so no shore foam.");
            }
            return;
        }
        noOceanTime = 0f;
        if (ShoreOutOfDate()) ScanShoreline();

        nearbyTimer -= Time.deltaTime;
        if (nearbyTimer <= 0f)
        {
            nearbyTimer = 0.4f;
            FindNearbyShore();
        }
        if (nearby.Count == 0) return;

        float dt = Time.deltaTime;
        edgeSearchesThisFrame = 0;
        if (foamLine && lines.system != null) EmitLines(dt);
        if (foam && patches.system != null) EmitPatches(dt);
        if (spray && spraySystem != null) EmitSpray(dt);
    }

    void LateUpdate()
    {
        if (ocean == null || !ocean.HasShoreMap) return;
        float dt = Time.deltaTime;
        rideFrame++;
        RideTheWater(patches, dt);
        RideTheWater(lines, dt);
    }

    // ------------------------------------------------------------------ Colour

    Color foamTint = Color.white, sprayTint = Color.white;

    void UpdateTints()
    {
        float light = matchSceneLight ? ParticleFX.SceneBrightness() : 1f;
        foamTint = ParticleFX.Lit(foamColor, light);
        sprayTint = ParticleFX.Lit(sprayColor, light);
    }

    // ------------------------------------------------------------------ Shoreline

    bool FindOcean()
    {
        if (ocean == null) ocean = OceanSurface.Instance;
        return ocean != null && ocean.isActiveAndEnabled && ocean.HasShoreMap;
    }

    // Rescan when the shore map changes, the spacing changes, or the player has walked a fair way from the last scan.
    bool ShoreOutOfDate()
    {
        if (scannedBake != ocean.ShoreBakeCount || !Mathf.Approximately(scannedSpacing, scanSpacing)) return true;
        Vector3 c = ViewCentre();
        float dx = c.x - scannedCentre.x, dz = c.z - scannedCentre.z;
        float move = ScanMargin * 0.5f;
        return dx * dx + dz * dz > move * move;
    }

    const float ScanMargin = 30f;   // the traced square reaches this far past the active radius
    public bool ScanHitLimit => scanHitLimit;

    /// <summary>Trace the shoreline again (e.g. after pressing Rebake Shore on the ocean).</summary>
    [ContextMenu("Rescan Shoreline")]
    public void ScanShoreline()
    {
        shore.Clear();
        nearby.Clear();
        nearbyTimer = 0f;
        if (!FindOcean()) return;
        scannedBake = ocean.ShoreBakeCount;
        scannedSpacing = scanSpacing;
        edgeCacheTime = new float[0];

        // Only the square around the player (the whole ocean is far too much shoreline: tracing it used to stop at the
        // point limit part way across the map, and shore beyond that line never got any foam).
        float step = scanSpacing;
        Vector3 centre = ViewCentre();
        scannedCentre = centre;
        float half = activeRadius + ScanMargin;
        float minX = Mathf.Max(centre.x - half, ocean.transform.position.x - ocean.WorldSizeX * 0.5f);
        float maxX = Mathf.Min(centre.x + half, ocean.transform.position.x + ocean.WorldSizeX * 0.5f);
        float minZ = Mathf.Max(centre.z - half, ocean.transform.position.z - ocean.WorldSizeZ * 0.5f);
        float maxZ = Mathf.Min(centre.z + half, ocean.transform.position.z + ocean.WorldSizeZ * 0.5f);
        scanHitLimit = false;
        if (maxX - minX < step * 2f || maxZ - minZ < step * 2f) return;   // the player is nowhere near the ocean
        centre = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
        int nx = Mathf.Max(2, Mathf.FloorToInt((maxX - minX) / step));
        int nz = Mathf.Max(2, Mathf.FloorToInt((maxZ - minZ) / step));
        float x0 = centre.x - (nx - 1) * step * 0.5f;
        float z0 = centre.z - (nz - 1) * step * 0.5f;

        var depth = new float[nx * nz];
        for (int z = 0; z < nz; z++)
        for (int x = 0; x < nx; x++)
            depth[z * nx + x] = ocean.GetSeabedDepth(new Vector3(x0 + x * step, 0f, z0 + z * step));

        // The shoreline is where the depth crosses zero between two neighbouring samples.
        for (int z = 0; z < nz && shore.Count < MaxShorePoints; z++)
        for (int x = 0; x < nx; x++)
        {
            int i = z * nx + x;
            Vector3 p = new Vector3(x0 + x * step, 0f, z0 + z * step);
            if (x + 1 < nx) TryAddCrossing(depth[i], depth[i + 1], p, p + new Vector3(step, 0f, 0f));
            if (z + 1 < nz) TryAddCrossing(depth[i], depth[i + nx], p, p + new Vector3(0f, 0f, step));
        }
        scanHitLimit = shore.Count >= MaxShorePoints;
        ResetEdgeCache();
    }

    void ResetEdgeCache()
    {
        int n = shore.Count;
        edgeCache = new Vector3[n];
        edgeCacheFound = new bool[n];
        edgeCacheTime = new float[n];
        for (int i = 0; i < n; i++) edgeCacheTime[i] = -1f;
    }

    /// <summary>FindWaterEdge for shore point <paramref name="index"/>, reused for EdgeCacheSeconds and capped per frame.</summary>
    bool FindWaterEdgeCached(int index, out Vector3 edge)
    {
        if (edgeCacheTime.Length != shore.Count) ResetEdgeCache();
        float now = Time.time;
        float t = edgeCacheTime[index];
        if (t >= 0f && now - t < EdgeCacheSeconds) { edge = edgeCache[index]; return edgeCacheFound[index]; }
        if (edgeSearchesThisFrame >= Mathf.CeilToInt(MaxEdgeSearchesPerFrame * Detail)) { edge = shore[index].position; return false; }
        edgeSearchesThisFrame++;
        bool found = FindWaterEdge(shore[index], out edge);
        edgeCache[index] = edge;
        edgeCacheFound[index] = found;
        edgeCacheTime[index] = now;
        return found;
    }

    void TryAddCrossing(float a, float b, Vector3 pa, Vector3 pb)
    {
        if (a > Unknown || b > Unknown) return;
        if ((a > 0f) == (b > 0f)) return;
        Vector3 p = Vector3.Lerp(pa, pb, a / (a - b));
        if (!DepthSlope(p, out Vector3 seaward, out float slope)) return;
        p.y = ocean.SeaLevel;
        // On a gentle beach the wash runs a long way up the sand: search far enough to find it (swash height / slope).
        float reach = (ocean.swashHeight + 0.6f) / Mathf.Max(slope, 0.01f) + 1f;
        shore.Add(new ShorePoint { position = p, seaward = seaward, search = Mathf.Clamp(reach, edgeSearchDistance, 40f) });
    }

    // Flat direction towards deeper water, and how steep the seabed is there (m down per m out).
    bool DepthSlope(Vector3 p, out Vector3 seaward, out float slope)
    {
        float h = Mathf.Max(0.5f, scanSpacing * 0.5f);
        float r = ocean.GetSeabedDepth(p + new Vector3(h, 0f, 0f));
        float l = ocean.GetSeabedDepth(p - new Vector3(h, 0f, 0f));
        float f = ocean.GetSeabedDepth(p + new Vector3(0f, 0f, h));
        float b = ocean.GetSeabedDepth(p - new Vector3(0f, 0f, h));
        seaward = Vector3.zero;
        slope = 0f;
        if (r > Unknown || l > Unknown || f > Unknown || b > Unknown) return false;
        Vector3 g = new Vector3(r - l, 0f, f - b) / (2f * h);
        slope = g.magnitude;
        if (slope < 0.0005f) return false;
        seaward = g / slope;
        return true;
    }

    void FindNearbyShore()
    {
        nearby.Clear();
        Vector3 c = ViewCentre();
        float r2 = activeRadius * activeRadius;
        for (int i = 0; i < shore.Count; i++)
        {
            Vector3 p = shore[i].position;
            float dx = p.x - c.x, dz = p.z - c.z;
            if (dx * dx + dz * dz < r2) nearby.Add(i);
        }
    }

    float GroundY(Vector3 p) => ocean.SeaLevel - ocean.GetSeabedDepth(p);

    // How far the water surface is above the ground here (negative = dry sand).
    float WaterAboveGround(Vector3 p) => ocean.GetWaterHeight(p, ShoreIterations) - GroundY(p);

    // Water above the ground at a point on this shore point's line, or null where the shore map has no data
    // (past the end of the ocean: there is no water there at all).
    float? WetnessAt(ShorePoint s, float along)
    {
        Vector3 p = s.position + s.seaward * along;
        if (ocean.GetSeabedDepth(p) > Unknown) return null;
        return WaterAboveGround(p);
    }

    // Where the water touches the sand right now, along this shore point's up/down-the-beach line.
    // Walks out from the shore point (up the beach if it is under water, out to sea if it is dry) until the
    // wet/dry state flips, then narrows it down. It only looks as far as the wash can reach here, and stops at the
    // end of the ocean's area, so the next beach over, a lagoon or the map edge can't confuse it.
    bool FindWaterEdge(ShorePoint s, out Vector3 edge)
    {
        edge = s.position;
        edgeTries++;
        float? start = WetnessAt(s, 0f);
        if (start == null) return false;
        bool wet = start.Value > 0f;
        float dir = wet ? -1f : 1f;                          // wet: walk up the beach; dry: walk out to sea
        float step = Mathf.Clamp(s.search / 12f, 0.25f, 3f);   // coarse walk, then one more halving below (same precision)
        float a = 0f, b = 0f;
        bool found = false;
        for (float d = step; d <= s.search + 0.001f; d += step)
        {
            float? w = WetnessAt(s, dir * d);
            if (w == null) break;                            // left the ocean's area
            if ((w.Value > 0f) != wet) { a = dir * (d - step); b = dir * d; found = true; break; }
        }
        if (!found) return false;
        // a is on the starting side, b on the other: narrow it down
        for (int i = 0; i < 7; i++)
        {
            float mid = (a + b) * 0.5f;
            float? w = WetnessAt(s, mid);
            if (w == null) break;
            if ((w.Value > 0f) == wet) a = mid; else b = mid;
        }
        edge = s.position + s.seaward * ((a + b) * 0.5f);
        edgeHits++;
        return true;
    }

    // 0 = water still or pulling back, 1 = running up the beach as fast as it gets.
    float RunUp(Vector3 p)
    {
        ocean.GetSwashCycle(p, out float rising);
        float fastest = 1.6f * 2f * Mathf.PI / Mathf.Max(0.1f, ocean.swashPeriod) * Mathf.Max(0.01f, ocean.timeScale);
        return Mathf.Clamp01(rising / fastest);
    }

    // ------------------------------------------------------------------ Lying on the surface

    // Height, and the 3D rotation that lays a flat piece of foam on the surface here:
    // flat on the water, tilted to the slope of the sand where the water is very thin or gone.
    // The long side of the foam runs along the shoreline (with a little random twist).
    void PlaceOnSurface(Vector3 p, float twistDegrees, out float y, out Vector3 rotation, out bool wet)
        => PlaceOnSurface(p, twistDegrees, out y, out rotation, out wet, out _, out _, out _);

    void PlaceOnSurface(Vector3 p, float twistDegrees, out float y, out Vector3 rotation, out bool wet,
                        out bool hasSlope, out Vector3 seaward, out float slope)
    {
        float ground = GroundY(p);
        float water = ocean.GetWaterHeight(p, ShoreIterations);
        wet = water > ground;
        // Sit on whichever is higher: the true water or the water as the coarse mesh draws it (else the water hides it).
        y = Mathf.Max(Mathf.Max(water, ocean.GetDrawnWaterHeight(p)), ground) + Lift;

        Vector3 normal = Vector3.up;
        Vector3 along = Vector3.right;
        hasSlope = DepthSlope(p, out seaward, out slope);
        if (hasSlope)
        {
            along = Vector3.Cross(Vector3.up, seaward);
            Vector3 groundNormal = (seaward * slope + Vector3.up).normalized; // the sand drops away towards the sea
            float tilt = 1f - Mathf.Clamp01((water - ground) / TiltDepth);
            normal = Vector3.Slerp(Vector3.up, groundNormal, tilt);
        }
        along = Quaternion.AngleAxis(twistDegrees, normal) * Vector3.ProjectOnPlane(along, normal).normalized;

        // A world-aligned particle quad faces -Z with its long (texture X) side on +X:
        // turn -Z onto the normal and +X onto the shoreline direction.
        Vector3 forward = -normal;
        rotation = Quaternion.LookRotation(forward, Vector3.Cross(forward, along)).eulerAngles;
    }

    static float Twist(uint seed, float maxDegrees) => ((seed % 1000u) / 999f * 2f - 1f) * maxDegrees;

    // ------------------------------------------------------------------ Emitting

    void EmitLines(float dt)
    {
        // Streaks are born on the leading edge of a wave running up the sand.
        float best = linePerMetre * scanSpacing * Detail;
        lines.budget = Mathf.Min(lines.budget + best * nearby.Count * dt, MaxEmitsPerFrame);
        var ep = new ParticleSystem.EmitParams();
        while (lines.budget >= 1f)
        {
            lines.budget -= 1f;
            int si = nearby[Random.Range(0, nearby.Count)];
            ShorePoint s = shore[si];
            float runUp = RunUp(s.position);
            if (Random.value > 0.15f + 0.85f * runUp) continue;
            if (!FindWaterEdgeCached(si, out Vector3 edge)) continue;

            Vector3 along = Vector3.Cross(Vector3.up, s.seaward);
            Vector3 p = edge + along * Random.Range(-0.6f, 0.6f) * scanSpacing + s.seaward * Random.Range(0.05f, 0.35f);
            uint seed = (uint)Random.Range(0, int.MaxValue);
            PlaceOnSurface(p, Twist(seed, 12f), out p.y, out Vector3 rot, out _);

            ep.position = p;
            ep.velocity = Vector3.zero;
            ep.rotation3D = rot;
            ep.randomSeed = seed;
            ep.startSize = Random.Range(lineSize.x, lineSize.y);
            ep.startLifetime = Random.Range(lineLifetime.x, lineLifetime.y);
            ep.startColor = foamTint;
            lines.system.Emit(ep, 1);
        }
    }

    void EmitPatches(float dt)
    {
        // Pick random nearby shore points at the busiest possible rate, keep each with the chance it really has.
        float best = foamPerMetre * scanSpacing * (1f + foamOnRunUp) * Detail;
        patches.budget = Mathf.Min(patches.budget + best * nearby.Count * dt, MaxEmitsPerFrame);
        var ep = new ParticleSystem.EmitParams();
        while (patches.budget >= 1f)
        {
            patches.budget -= 1f;
            int si = nearby[Random.Range(0, nearby.Count)];
            ShorePoint s = shore[si];
            float chance = (1f + foamOnRunUp * RunUp(s.position)) / (1f + foamOnRunUp);
            if (Random.value > chance) continue;
            if (!FindWaterEdgeCached(si, out Vector3 edge)) continue;

            Vector3 along = Vector3.Cross(Vector3.up, s.seaward);
            Vector3 p = edge + along * Random.Range(-0.6f, 0.6f) * scanSpacing
                             + s.seaward * (0.3f + foamBandWidth * Random.value * Random.value); // most foam hugs the edge
            uint seed = (uint)Random.Range(0, int.MaxValue);
            PlaceOnSurface(p, Twist(seed, 40f), out p.y, out Vector3 rot, out _);

            ep.position = p;
            ep.velocity = Vector3.zero;
            ep.rotation3D = rot;
            ep.randomSeed = seed;
            ep.startSize = Random.Range(foamSize.x, foamSize.y);
            ep.startLifetime = Random.Range(foamLifetime.x, foamLifetime.y);
            ep.startColor = foamTint;
            patches.system.Emit(ep, 1);
        }
    }

    void EmitSpray(float dt)
    {
        float best = sprayPerMetre * scanSpacing * Detail;
        sprayBudget = Mathf.Min(sprayBudget + best * nearby.Count * dt, MaxEmitsPerFrame);
        var ep = new ParticleSystem.EmitParams();
        while (sprayBudget >= 1f)
        {
            sprayBudget -= 1f;
            int si = nearby[Random.Range(0, nearby.Count)];
            ShorePoint s = shore[si];
            float runUp = RunUp(s.position);
            if (Random.value > runUp * runUp) continue; // only the strong push of a wave throws spray
            if (!FindWaterEdgeCached(si, out Vector3 edge)) continue;

            Vector3 along = Vector3.Cross(Vector3.up, s.seaward);
            Vector3 p = edge + along * Random.Range(-0.6f, 0.6f) * scanSpacing + s.seaward * Random.Range(0.2f, 1.5f);
            p.y = Mathf.Max(ocean.GetDrawnWaterHeight(p), GroundY(p)) + Lift;

            float burst = Mathf.Lerp(0.6f, 1f, runUp);
            ep.position = p;
            ep.velocity = Vector3.up * Random.Range(sprayUpSpeed.x, sprayUpSpeed.y) * burst
                        - s.seaward * Random.Range(0.4f, 1.8f) * burst
                        + along * Random.Range(-0.5f, 0.5f);
            ep.startSize = Random.Range(spraySize.x, spraySize.y);
            ep.startLifetime = Random.Range(sprayLifetime.x, sprayLifetime.y);
            ep.startColor = sprayTint;
            spraySystem.Emit(ep, Random.Range(1, 4));
        }
    }

    // Every frame: keep foam lying on the water / sand, let the beach wash carry it up and back down,
    // and make foam that ends up on dry sand pop away quickly.
    void RideTheWater(FoamLayer layer, float dt)
    {
        if (layer.system == null) return;
        int max = layer.system.main.maxParticles;
        if (layer.buffer == null || layer.buffer.Length < max) layer.buffer = new ParticleSystem.Particle[max];
        int total = layer.system.particleCount;
        if (total == 0) return;

        float twistRange = layer == lines ? 12f : 40f;
        // Round-robin: this frame only one block of 1/RideSlices of the particles is copied out, placed again and copied
        // back (time steps scaled to match). Copying just that block, not all of them, is most of the saving.
        float sliceDt = dt * RideSlices;
        float blend = 1f - Mathf.Exp(-5f * sliceDt);
        int slice = (rideFrame + (layer == lines ? 1 : 0)) % RideSlices;
        int block = (total + RideSlices - 1) / RideSlices;
        int offset = slice * block;
        if (offset >= total) return;
        int count = layer.system.GetParticles(layer.buffer, Mathf.Min(block, total - offset), offset);
        if (count == 0) return;
        var buf = layer.buffer;
        for (int i = 0; i < count; i++)
        {
            Vector3 p = buf[i].position;
            PlaceOnSurface(p, Twist(buf[i].randomSeed, twistRange), out float y, out Vector3 rot, out bool wet,
                           out bool hasSlope, out Vector3 seaward, out float slope);

            Vector3 target = Vector3.zero; // on dry sand: stays put
            if (wet && followWater > 0f && hasSlope)
            {
                // The edge moves up the beach at (how fast the water rises) / (how steep the sand is).
                ocean.GetSwashCycle(p, out float rising);
                float seabed = Mathf.Max(0f, ocean.GetSeabedDepth(p));
                float zone = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(seabed / Mathf.Max(0.1f, ocean.swashZone)));
                float edgeSpeed = Mathf.Clamp(ocean.swashHeight * zone * rising / Mathf.Max(slope, 0.02f), -MaxEdgeSpeed, MaxEdgeSpeed);
                target = -seaward * edgeSpeed * followWater;
            }
            else if (!wet && dryFadeSpeed > 0f)
            {
                buf[i].remainingLifetime -= dryFadeSpeed * sliceDt;
                if (buf[i].remainingLifetime < 0f) buf[i].remainingLifetime = 0f;
            }

            Vector3 v = buf[i].velocity;
            buf[i].velocity = Vector3.Lerp(new Vector3(v.x, 0f, v.z), target, blend);
            p.y = y;
            buf[i].position = p;
            buf[i].rotation3D = rot;
            buf[i].startColor = foamTint; // colour changes in the Inspector show up right away
        }
        layer.system.SetParticles(buf, count, offset);
    }

    /// <summary>
    /// Test: drop a few foam pieces (patches and streaks) on the surface around a point, skipping the shoreline
    /// search. If these show up but the normal foam does not, the problem is finding the shore, not drawing it.
    /// Returns a short report.
    /// </summary>
    public string DebugSpawnAt(Vector3 centre)
    {
        if (patches.system == null || lines.system == null) return "the foam particle systems were never made (is it Play mode?)";
        bool haveOcean = FindOcean();
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < 24; i++)
        {
            Vector3 p = centre + new Vector3(Random.Range(-3f, 3f), 0f, Random.Range(-3f, 3f));
            Vector3 rot = new Vector3(90f, Random.Range(0f, 360f), 0f);
            if (haveOcean) PlaceOnSurface(p, Random.Range(-40f, 40f), out p.y, out rot, out _);
            else p.y = centre.y + Lift;
            uint seed = (uint)Random.Range(0, int.MaxValue);
            ep.position = p;
            ep.velocity = Vector3.zero;
            ep.rotation3D = rot;
            ep.randomSeed = seed;
            ep.startSize = Random.Range(foamSize.x, foamSize.y) * 1.5f;
            ep.startLifetime = 8f;
            ep.startColor = foamTint;
            (i % 3 == 0 ? lines : patches).system.Emit(ep, 1);
        }
        var mat = patches.system.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        return "spawned 24 test pieces at " + centre + (haveOcean ? " (on the water surface)" : " (NO ocean shore map: at that height)")
             + ", material " + (mat == null ? "MISSING" : mat.name + " / " + mat.shader.name)
             + ", alive now " + LiveFoam;
    }

    // ------------------------------------------------------------------ Particle systems

    // row 0 = bubbly patches, row 1 = long thin streaks (4 random looks each)
    ParticleSystem MakeFoamSystem(string name, Material mat, int atlasRow)
    {
        var ps = ParticleFX.NewSystem(name, transform, mat, maxFoam);
        var main = ps.main;
        main.startRotation3D = true;
        main.gravityModifier = 0f;
        ParticleFX.UseAtlas(ps, ParticleFX.FoamCols, ParticleFX.FoamRows, atlasRow);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.1f, 0.55f, 0.7f);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = atlasRow == 0
            ? ParticleFX.Curve(0f, 0.6f, 0.35f, 1f, 1f, 1.35f)   // froth spreads out
            : ParticleFX.Curve(0f, 0.8f, 0.25f, 1f, 1f, 1.1f);

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.alignment = ParticleSystemRenderSpace.World; // the 3D rotation lays it on the surface
        r.sortMode = ParticleSystemSortMode.YoungestInFront;
        r.sortingFudge = atlasRow == 1 ? -1f : 0f;      // the edge line draws over the patches

        ps.Play();
        return ps;
    }

    ParticleSystem MakeSpraySystem(string name, Material mat)
    {
        var ps = ParticleFX.NewSystem(name, transform, mat, maxSpray);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0f, 0.6f, 0.8f, 1f);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = ParticleFX.Curve(0f, 1f, 1f, 0.6f);

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; // droplets streak as they fly
        r.velocityScale = 0.06f;
        r.lengthScale = 1.5f;

        ps.Play();
        return ps;
    }

    public void ApplySettings()
    {
        foreach (var layer in new[] { patches, lines })
        {
            if (layer.system == null) continue;
            var m = layer.system.main;
            m.maxParticles = Mathf.Max(50, Mathf.RoundToInt(maxFoam * Detail));
            if (foamMaterial != null) layer.system.GetComponent<ParticleSystemRenderer>().sharedMaterial = foamMaterial;
        }
        if (spraySystem != null)
        {
            var sm = spraySystem.main;
            sm.maxParticles = Mathf.Max(50, Mathf.RoundToInt(maxSpray * Detail));
            sm.gravityModifier = 1f;
            if (sprayMaterial != null) spraySystem.GetComponent<ParticleSystemRenderer>().sharedMaterial = sprayMaterial;
        }
        if (foamMaterial == null) AutoFoamMaterial();
    }

    Material AutoFoamMaterial() => ParticleFX.GetMaterial("FX Shore Foam", ParticleFX.FoamAtlas(), softEdge);
    Material AutoSprayMaterial() => ParticleFX.GetMaterial("FX Droplets", ParticleFX.DropTexture(), 0f);

    // ------------------------------------------------------------------ Gizmos

    void OnDrawGizmosSelected()
    {
        if (!showShorelineGizmos || !FindOcean()) return;
        if (ShoreOutOfDate()) ScanShoreline(); // also works outside Play mode, the ocean bakes its shore in the editor
        Gizmos.color = Color.cyan;
        int stride = Mathf.Max(1, shore.Count / 6000);
        for (int i = 0; i < shore.Count; i += stride)
        {
            Vector3 p = shore[i].position + Vector3.up * 0.1f;
            Gizmos.DrawLine(p, p + shore[i].seaward * 1.5f);
        }
    }
}
