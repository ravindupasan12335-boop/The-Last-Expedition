using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tall, heavy spray bursts where the surf slams into this rock or cliff.
///
/// Put it on a boulder or cliff that stands in the ocean (it uses the colliders on this object and its children).
/// It finds where the waterline wraps around the rock, watches the water at each of those spots, and the moment
/// a wave surges up the rock face hardest it fires a splash: the faster the water rises, the bigger the splash.
/// Sides that face the incoming waves / open water get the big hits; sheltered sides only small ones.
///
/// Select the rock to see the impact spots (red = fully exposed, yellow = sheltered).
/// Right-click the component > "Splash Now" in Play mode to test the look.
/// </summary>
[DisallowMultipleComponent]
public class RockSplash : MonoBehaviour
{
    [Header("Ocean")]
    [Tooltip("Leave empty to use the ocean in the scene.")]
    public OceanSurface ocean;

    [Header("Where the waves hit")]
    [Tooltip("Distance between impact spots around the rock (m).")]
    [Range(0.5f, 5f)] public float pointSpacing = 1.5f;
    [Tooltip("Big splashes only on the sides facing the waves and open water.")]
    public bool faceTheWaves = true;
    [Tooltip("How big splashes are on the sheltered sides (0 = none).")]
    [Range(0f, 1f)] public float shelteredSplash = 0.25f;
    [Tooltip("No splashes when the camera is further away than this (m).")]
    [Min(10f)] public float activeDistance = 150f;

    [Header("Splash")]
    [Tooltip("Overall size of every splash.")]
    [Range(0f, 3f)] public float power = 1f;
    [Tooltip("How high the spray flies.")]
    [Range(0.3f, 3f)] public float height = 1f;
    [Tooltip("How fast the water has to rise up the rock (m/s) for a full-size splash. Lower = calmer seas still splash big.")]
    [Min(0.05f)] public float fullSplashRiseSpeed = 1.2f;
    [Tooltip("Hits weaker than this make no splash at all (0 - 1 of a full splash).")]
    [Range(0f, 1f)] public float minimumSplash = 0.15f;
    [Tooltip("Seconds before the same spot can splash again (random between the two).")]
    public Vector2 cooldown = new Vector2(1.5f, 3.5f);
    public Color color = Color.white;
    [Tooltip("Darken the spray with the scene's light (so it doesn't glow white at night).")]
    public bool matchSceneLight = true;
    [Tooltip("Which way the mist drifts (x, z) in m/s. Zero = with the waves.")]
    public Vector2 wind = Vector2.zero;

    [Header("Layers")]
    public bool column = true;
    public bool jets = true;
    public bool droplets = true;
    public bool mist = true;
    public bool baseFoam = true;
    public bool ripples = true;

    [Header("Debug")]
    public bool showGizmos = true;

    class ImpactPoint
    {
        public Vector3 position;   // on the rock face at sea level
        public Vector3 outward;    // flat, away from the rock
        public float exposure;     // 0..1, how open to the waves this side is
        public float lastHeight, lastRise, cooldown;
        public bool speedingUp, primed;
    }

    const int MaxBurstsPerFrame = 8;

    readonly List<ImpactPoint> points = new List<ImpactPoint>();
    bool scanned;
    float scannedSeaLevel;
    Vector3 scannedPosition;
    Bounds rockBounds;

    // ------------------------------------------------------------------ Unity

    void OnValidate()
    {
        if (cooldown.y < cooldown.x) cooldown.y = cooldown.x;
        scanned = false;
    }

    void Update()
    {
        if (!FindOcean()) return;
        if (NeedsRescan()) FindImpactPoints();
        if (points.Count == 0) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // Far from the camera: do nothing (and forget the water history so it doesn't splash when we come back)
        Camera cam = Camera.main;
        if (cam != null && (rockBounds.ClosestPoint(cam.transform.position) - cam.transform.position).sqrMagnitude > activeDistance * activeDistance)
        {
            foreach (var p in points) p.primed = false;
            return;
        }

        int bursts = 0;
        foreach (var p in points)
        {
            float h = ocean.GetWaterHeight(p.position + p.outward * 0.5f);
            float rise = (h - p.lastHeight) / dt;   // how fast the water climbs the rock (m/s)
            p.cooldown -= dt;

            // The surge hits hardest the moment the water stops speeding up its climb
            if (p.primed && p.speedingUp && rise < p.lastRise && p.lastRise > 0f && p.cooldown <= 0f && bursts < MaxBurstsPerFrame)
            {
                float strength = p.lastRise / fullSplashRiseSpeed * p.exposure;
                if (strength >= minimumSplash)
                {
                    Splash(p, p.lastHeight, Mathf.Min(strength, 2.5f) * power);
                    p.cooldown = Random.Range(cooldown.x, cooldown.y);
                    bursts++;
                }
            }

            if (p.primed) p.speedingUp = rise > p.lastRise;
            p.lastRise = p.primed ? rise : 0f;
            p.lastHeight = h;
            p.primed = true;
        }
    }

    /// <summary>Fire a full splash on every exposed side right now (for testing the look).</summary>
    [ContextMenu("Splash Now")]
    public void SplashNow()
    {
        if (!Application.isPlaying || !FindOcean()) return;
        if (NeedsRescan()) FindImpactPoints();
        foreach (var p in points)
            if (p.exposure > 0.5f)
                Splash(p, ocean.GetWaterHeight(p.position + p.outward * 0.5f), 1.3f * power * p.exposure);
    }

    void Splash(ImpactPoint p, float waterHeight, float strength)
    {
        Vector3 pos = p.position;
        pos.y = waterHeight;

        Vector3 drift = new Vector3(wind.x, 0f, wind.y);
        if (drift.sqrMagnitude < 0.0001f)
        {
            Vector2 f = ocean.FlowVector;
            drift = new Vector3(f.x, 0f, f.y).normalized * 1.2f;
        }

        Color tint = matchSceneLight ? ParticleFX.Lit(color, ParticleFX.SceneBrightness()) : color;
        var layers = new RockSplashFX.Layers { column = column, jets = jets, droplets = droplets, mist = mist, foam = baseFoam, ripples = ripples };
        RockSplashFX.Get().Burst(pos, p.outward, strength, height, pointSpacing, tint, drift, layers, ocean);
    }

    // ------------------------------------------------------------------ Finding the waterline

    bool FindOcean()
    {
        if (ocean == null) ocean = OceanSurface.Instance;
        return ocean != null && ocean.isActiveAndEnabled;
    }

    bool NeedsRescan() =>
        !scanned || Mathf.Abs(scannedSeaLevel - ocean.SeaLevel) > 0.01f || (scannedPosition - transform.position).sqrMagnitude > 0.0001f;

    /// <summary>Find the impact spots again (e.g. after moving or reshaping the rock).</summary>
    [ContextMenu("Rescan Waterline")]
    public void FindImpactPoints()
    {
        points.Clear();
        scanned = true;
        if (!FindOcean()) return;
        scannedSeaLevel = ocean.SeaLevel;
        scannedPosition = transform.position;

        var colliders = new List<Collider>();
        foreach (var c in GetComponentsInChildren<Collider>())
            if (c.enabled && !c.isTrigger) colliders.Add(c);
        if (colliders.Count == 0) return;

        Bounds b = colliders[0].bounds;
        for (int i = 1; i < colliders.Count; i++) b.Encapsulate(colliders[i].bounds);
        rockBounds = b;

        float sea = ocean.SeaLevel;
        if (b.min.y > sea + 0.5f || b.max.y < sea) return; // the rock doesn't reach the waterline

        // Shoot flat rays in from a circle around the rock, just above the calm sea level
        Vector3 centre = new Vector3(b.center.x, sea + 0.15f, b.center.z);
        float reach = new Vector2(b.extents.x, b.extents.z).magnitude + 2f;
        float perimeter = 2f * Mathf.PI * Mathf.Max(b.extents.x, b.extents.z) * 1.2f;
        int count = Mathf.Clamp(Mathf.CeilToInt(perimeter / pointSpacing), 8, 256);

        Vector2 flow = ocean.FlowVector;
        Vector3 waveTravel = new Vector3(flow.x, 0f, flow.y).normalized;

        for (int i = 0; i < count; i++)
        {
            float angle = (i + 0.5f) / count * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var ray = new Ray(centre + dir * reach, -dir);

            bool hitAny = false;
            RaycastHit best = default;
            foreach (var c in colliders)
                if (c.Raycast(ray, out RaycastHit hit, reach * 2f) && (!hitAny || hit.distance < best.distance))
                {
                    best = hit;
                    hitAny = true;
                }
            if (!hitAny) continue;

            Vector3 outward = best.normal;
            outward.y = 0f;
            if (outward.sqrMagnitude < 0.04f) continue; // almost flat top, not a face the water hits
            outward.Normalize();

            Vector3 front = best.point + outward * 1f;
            if (!ocean.ContainsXZ(front)) continue;
            float depth = ocean.GetSeabedDepth(front);
            if (depth < 0.2f) continue; // dry or too shallow in front: no surf here

            // How open is this side: facing the incoming waves, or facing deeper water?
            float facing = Vector3.Dot(outward, -waveTravel);
            if (SeawardAt(front, out Vector3 seaward)) facing = Mathf.Max(facing, Vector3.Dot(outward, seaward));
            float exposure = faceTheWaves ? Mathf.Lerp(shelteredSplash, 1f, ParticleFX.Smooth(-0.3f, 0.7f, facing)) : 1f;
            if (exposure <= 0.01f) continue;

            points.Add(new ImpactPoint
            {
                position = new Vector3(best.point.x, sea, best.point.z),
                outward = outward,
                exposure = exposure,
                cooldown = Random.Range(0f, cooldown.x), // so the spots don't all start in step
            });
        }
    }

    // Flat direction towards deeper water here (from the ocean's shore map), if it knows.
    bool SeawardAt(Vector3 p, out Vector3 seaward)
    {
        seaward = Vector3.zero;
        if (!ocean.HasShoreMap) return false;
        const float h = 2f;
        float r = ocean.GetSeabedDepth(p + new Vector3(h, 0f, 0f)), l = ocean.GetSeabedDepth(p - new Vector3(h, 0f, 0f));
        float f = ocean.GetSeabedDepth(p + new Vector3(0f, 0f, h)), b = ocean.GetSeabedDepth(p - new Vector3(0f, 0f, h));
        if (r > 9000f || l > 9000f || f > 9000f || b > 9000f) return false;
        Vector3 g = new Vector3(r - l, 0f, f - b);
        if (g.sqrMagnitude < 0.0004f) return false; // flat seabed: no "seaward" here
        seaward = g.normalized;
        return true;
    }

    // ------------------------------------------------------------------ Gizmos

    void OnDrawGizmosSelected()
    {
        if (!showGizmos || !FindOcean()) return;
        if (!Application.isPlaying || NeedsRescan()) FindImpactPoints(); // live while you move the rock in the editor
        foreach (var p in points)
        {
            Gizmos.color = Color.Lerp(Color.yellow, Color.red, p.exposure);
            Gizmos.DrawSphere(p.position, 0.15f);
            Gizmos.DrawLine(p.position, p.position + p.outward * (0.5f + 1.5f * p.exposure) + Vector3.up * 1.5f * p.exposure);
        }
    }
}
