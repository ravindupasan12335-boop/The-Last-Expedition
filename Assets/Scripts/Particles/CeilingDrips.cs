using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Damp old stone ceiling: water drips and the odd trickle of dust and pebbles.
///   Drips     water gathers into a bead on the ceiling, lets go and falls. Where it lands there's a dark wet
///             puddle: a tiny splash and a ripple ring every time (a real ripple if it falls into water).
///             Some spots drip slowly, a few drip fast.
///   Dust      now and then a thin trickle of stone dust sifts down from a crack, sometimes with a few small
///             pebbles that bounce and knock up a little puff. Stone coloured, from the ceiling's material.
///
/// Nothing to set up for the temple: in Play mode it puts itself on every temple roof (round, square and
/// stairs roofs) and finds the drip spots under them by itself. For anything else with a ceiling (a cave later),
/// add this component to the object with the ceiling's collider.
/// It only runs near the camera. Tools > Particles > Test Ceiling Dust (Play mode) drops a trickle right now.
/// </summary>
[DisallowMultipleComponent]
public class CeilingDrips : MonoBehaviour
{
    public static bool Enabled = true;
    /// <summary>Put drips on temple roofs automatically in Play mode.</summary>
    public static bool AutoTemple = true;

    [Tooltip("Drip spots per 100 m² of ceiling.")]
    [Range(0.5f, 10f)] public float dripsPer100m2 = 3f;
    [Tooltip("Most drip spots in total.")]
    [Range(1, 200)] public int maxSpots = 60;
    [Tooltip("Seconds between dust trickles (random between these).")]
    public Vector2 dustEvery = new Vector2(10f, 25f);
    [Tooltip("Drips and dust only within this distance of the camera (metres).")]
    public float activeDistance = 30f;

    struct Spot { public Vector3 ceiling, floor; public float every, next; public bool water; public float waterY; }
    struct Pending { public float time; public int spot; public Vector3 at; public byte kind; }   // kind 0 = drip lands, 1 = pebble lands

    readonly List<Spot> spots = new List<Spot>();
    readonly List<Pending> pending = new List<Pending>();
    readonly List<Vector3> ceilingPoints = new List<Vector3>();       // for dust: any ceiling spot, not only drips
    Collider ceilingCollider;
    Color stone = new Color(0.55f, 0.52f, 0.47f);
    float nextDust;
    Transform puddleRoot;

    static GameObject root;
    static ParticleSystem beads, drops, splash, rings, dust, pebbles, puffs;
    static Material puddleMat;
    static Texture2D ringTexture, puddleTexture;
    static Mesh quad;

    // ------------------------------------------------------------------ Auto-attach to temple roofs

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachToTemples();
    }

    static void OnSceneLoaded(Scene s, LoadSceneMode m) => AttachToTemples();

    static void AttachToTemples()
    {
        if (!AutoTemple) return;
        foreach (var r in Object.FindObjectsByType<TempleRoundRoof>(FindObjectsSortMode.None)) Add(r.gameObject);
        foreach (var r in Object.FindObjectsByType<TempleSquareRoof>(FindObjectsSortMode.None)) Add(r.gameObject);
        foreach (var r in Object.FindObjectsByType<TempleStairsRoof>(FindObjectsSortMode.None)) Add(r.gameObject);
    }

    static void Add(GameObject go)
    {
        if (go.GetComponent<CeilingDrips>() == null) go.AddComponent<CeilingDrips>();
    }

    // ------------------------------------------------------------------ Finding the drip spots

    void Start()
    {
        ceilingCollider = GetComponent<Collider>();
        if (ceilingCollider == null) ceilingCollider = GetComponentInChildren<Collider>();
        var rend = GetComponent<Renderer>();
        if (rend != null && rend.sharedMaterial != null) stone = BuildFX.ColorOf(rend.sharedMaterial, BuildFX.Stuff.Stone);
        nextDust = Time.time + Random.Range(dustEvery.x, dustEvery.y) * 0.5f;
        FindSpots();
    }

    void FindSpots()
    {
        spots.Clear();
        ceilingPoints.Clear();
        if (ceilingCollider == null) return;
        Bounds b = ceilingCollider.bounds;
        float area = b.size.x * b.size.z;
        int want = Mathf.Clamp(Mathf.RoundToInt(area / 100f * dripsPer100m2), 1, maxSpots);
        var rng = new System.Random(Mathf.RoundToInt(b.center.x * 13f + b.center.z * 7f));   // the same spots every time

        int tries = want * 12;
        for (int i = 0; i < tries && (spots.Count < want || ceilingPoints.Count < 40); i++)
        {
            float x = Mathf.Lerp(b.min.x, b.max.x, (float)rng.NextDouble());
            float z = Mathf.Lerp(b.min.z, b.max.z, (float)rng.NextDouble());
            // Up from below everything: the first hit is the underside of the ceiling here (if there's ceiling here)
            var up = new Ray(new Vector3(x, b.min.y - 0.1f, z), Vector3.up);
            if (!ceilingCollider.Raycast(up, out RaycastHit c, b.size.y + 0.3f)) continue;
            if (c.normal.y > -0.5f) continue;                                   // only the underside, not a slope's top
            Vector3 ceiling = c.point + Vector3.down * 0.01f;
            if (ceilingPoints.Count < 80) ceilingPoints.Add(ceiling);
            if (spots.Count >= want) continue;
            if (!FloorBelow(ceiling, out RaycastHit floor)) continue;
            if (ceiling.y - floor.point.y < 1.2f) continue;

            var s = new Spot { ceiling = ceiling, floor = floor.point };
            double r = rng.NextDouble();
            s.every = r < 0.2 ? Mathf.Lerp(0.8f, 1.6f, (float)rng.NextDouble()) : Mathf.Lerp(2.5f, 7f, (float)rng.NextDouble());
            s.next = Time.time + (float)rng.NextDouble() * s.every;
            s.water = ParticleFX.InWater(floor.point + Vector3.up * 0.05f, out s.waterY);
            if (!s.water) MakePuddle(floor, rng);
            spots.Add(s);
        }
    }

    bool FloorBelow(Vector3 from, out RaycastHit best)
    {
        best = default;
        float bestDist = float.MaxValue;
        foreach (var h in Physics.RaycastAll(from, Vector3.down, 30f, ~(1 << 2), QueryTriggerInteraction.Ignore))
        {
            if (h.collider == ceilingCollider || (h.rigidbody != null && !h.rigidbody.isKinematic)) continue;
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            if (h.distance < bestDist) { bestDist = h.distance; best = h; }
        }
        // A water surface (a pool) counts as the floor too
        if (ParticleFX.InWater(from + Vector3.down * Mathf.Min(bestDist, 30f), out float wy) && wy < from.y && from.y - wy < bestDist)
        {
            best.point = new Vector3(from.x, wy, from.z);
            best.normal = Vector3.up;
            bestDist = from.y - wy;
        }
        return bestDist < float.MaxValue;
    }

    // A dark wet patch where it drips
    void MakePuddle(RaycastHit floor, System.Random rng)
    {
        Ready();
        if (puddleRoot == null)
        {
            puddleRoot = new GameObject("Drip Puddles").transform;   // at the scene root: not scaled by the roof
        }
        var go = new GameObject("Puddle");
        go.transform.SetParent(puddleRoot, false);
        go.transform.position = floor.point + floor.normal * 0.006f;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.forward, -floor.normal) * Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
        float size = Mathf.Lerp(0.25f, 0.6f, (float)rng.NextDouble());
        go.transform.localScale = new Vector3(size * Mathf.Lerp(0.8f, 1.3f, (float)rng.NextDouble()), size, 1f);
        go.AddComponent<MeshFilter>().sharedMesh = quad;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = puddleMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    void OnDestroy()
    {
        if (puddleRoot != null) Destroy(puddleRoot.gameObject);
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        if (!Enabled || spots.Count == 0 && ceilingPoints.Count == 0) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;
        if (ceilingCollider != null && ceilingCollider.bounds.SqrDistance(eye) > activeDistance * activeDistance) return;
        Ready();
        float now = Time.time;
        float light = Mathf.Clamp(ParticleFX.SceneBrightness() * 0.75f, 0.12f, 0.8f);   // it's darker under a roof
        float near2 = activeDistance * activeDistance;
        var p = new ParticleSystem.EmitParams();

        // ---- New drips
        for (int i = 0; i < spots.Count; i++)
        {
            Spot s = spots[i];
            if (now < s.next) continue;
            s.next = now + s.every * Random.Range(0.8f, 1.25f);
            spots[i] = s;
            if ((s.ceiling - eye).sqrMagnitude > near2) continue;

            // The bead swells on the ceiling, then lets go
            float form = Mathf.Min(0.7f, s.every * 0.5f);
            p.position = s.ceiling;
            p.velocity = Vector3.zero;
            p.startSize = 0.016f;
            p.startLifetime = form;
            p.startColor = ParticleFX.Lit(new Color(0.85f, 0.9f, 0.95f, 0.85f), light);
            beads.Emit(p, 1);

            float fall = (s.water ? s.ceiling.y - s.waterY : s.ceiling.y - s.floor.y);
            float t = Mathf.Sqrt(2f * Mathf.Max(0.05f, fall) / 9.81f);
            pending.Add(new Pending { time = now + form, spot = i, kind = 2, at = s.ceiling });          // let go
            pending.Add(new Pending { time = now + form + t, spot = i, kind = 0, at = s.water ? new Vector3(s.floor.x, s.waterY, s.floor.z) : s.floor });
        }

        // ---- Now and then a trickle of dust (and maybe pebbles), from a crack near the camera
        if (now >= nextDust)
        {
            nextDust = now + Random.Range(dustEvery.x, dustEvery.y);
            Vector3 crack = NearestCeilingPoint(eye);
            if ((crack - eye).sqrMagnitude < near2) Trickle(crack);
        }

        // ---- Things that happen a moment later
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            var e = pending[i];
            if (now < e.time) continue;
            pending.RemoveAt(i);
            if (e.kind == 2) Fall(e.at, light);
            else if (e.kind == 0) Land(e.at, spots[Mathf.Clamp(e.spot, 0, spots.Count - 1)].water, light);
            else PebbleLands(e.at, light);
        }
    }

    void Fall(Vector3 at, float light)
    {
        var p = new ParticleSystem.EmitParams
        {
            position = at + Vector3.down * 0.01f,
            velocity = Vector3.down * 0.2f,
            startSize = 0.012f,
            startLifetime = 6f,                      // it's killed when it reaches the floor (collision)
            startColor = ParticleFX.Lit(new Color(0.85f, 0.9f, 0.95f, 0.75f), light),
        };
        drops.Emit(p, 1);
    }

    void Land(Vector3 at, bool water, float light)
    {
        WaterAudio.Drip(at, water, 0.7f);
        if (water)
        {
            ParticleFX.Ripple(at, 0.15f);
        }
        var p = new ParticleSystem.EmitParams();
        // A tiny crown of droplets
        int n = Random.Range(4, 8);
        for (int i = 0; i < n; i++)
        {
            Vector2 d = Random.insideUnitCircle.normalized;
            p.position = at + Vector3.up * 0.01f;
            p.velocity = new Vector3(d.x, 0f, d.y) * Random.Range(0.3f, 0.7f) + Vector3.up * Random.Range(0.6f, 1.3f);
            p.startSize = Random.Range(0.004f, 0.009f);
            p.startLifetime = Random.Range(0.25f, 0.45f);
            p.startColor = ParticleFX.Lit(new Color(0.85f, 0.9f, 0.95f, 0.8f), light);
            splash.Emit(p, 1);
        }
        // A ripple ring on the puddle
        if (!water)
        {
            int rcount = Random.value < 0.4f ? 2 : 1;
            for (int i = 0; i < rcount; i++)
            {
                p.position = at + Vector3.up * 0.01f;
                p.velocity = Vector3.zero;
                p.startSize = Random.Range(0.22f, 0.32f) * (i == 0 ? 1f : 0.6f);
                p.startLifetime = Random.Range(0.7f, 0.9f);
                p.rotation3D = new Vector3(90f, Random.value * 360f, 0f);
                p.startColor = ParticleFX.Lit(new Color(0.9f, 0.93f, 1f, 0.5f), Mathf.Max(light, 0.35f));
                rings.Emit(p, 1);
            }
            p.rotation3D = Vector3.zero;
        }
    }

    Vector3 NearestCeilingPoint(Vector3 eye)
    {
        Vector3 best = ceilingPoints.Count > 0 ? ceilingPoints[0] : transform.position;
        float bestD = float.MaxValue;
        // Not right on top of the player: somewhere they can see it, 2 to 12 m away
        foreach (var c in ceilingPoints)
        {
            float d = new Vector2(c.x - eye.x, c.z - eye.z).magnitude;
            float score = Mathf.Abs(d - 5f) + Random.value * 4f;
            if (d < 1.5f || d > 14f) score += 50f;
            if (score < bestD) { bestD = score; best = c; }
        }
        return best;
    }

    /// <summary>A trickle of dust (and maybe a few pebbles) from the ceiling at <paramref name="crack"/>.</summary>
    public void Trickle(Vector3 crack)
    {
        if (!Enabled) return;
        Ready();
        float light = Mathf.Clamp(ParticleFX.SceneBrightness() * 0.75f, 0.12f, 0.8f);
        var p = new ParticleSystem.EmitParams();
        Color d = Color.Lerp(stone, Color.white, 0.25f);

        // The dust: sifts down in a thin stream, slowed by the air, spreading as it goes
        int n = Random.Range(40, 70);
        for (int i = 0; i < n; i++)
        {
            float delay = Random.value * 1.4f;                                      // a stream, not one burst
            p.position = crack + Random.insideUnitSphere * 0.04f + Vector3.down * (delay * 0.9f);
            p.velocity = Vector3.down * Random.Range(0.5f, 1.1f) + Random.insideUnitSphere * 0.08f;
            p.startSize = Random.Range(0.008f, 0.02f);
            p.startLifetime = Random.Range(2.5f, 4f) - delay;
            p.rotation = Random.value * 360f;
            Color c = d;
            c.a = Random.Range(0.5f, 0.9f);
            p.startColor = ParticleFX.Lit(c, light);
            dust.Emit(p, 1);
        }
        // A faint haze of finer dust round the stream
        for (int i = 0; i < 4; i++)
        {
            p.position = crack + Vector3.down * Random.Range(0.1f, 1.2f) + Random.insideUnitSphere * 0.1f;
            p.velocity = Vector3.down * Random.Range(0.1f, 0.3f);
            p.startSize = Random.Range(0.2f, 0.35f);
            p.startLifetime = Random.Range(2.5f, 3.5f);
            p.rotation = Random.value * 360f;
            Color c = d;
            c.a = Random.Range(0.1f, 0.18f);
            p.startColor = ParticleFX.Lit(c, light);
            puffs.Emit(p, 1);
        }
        // Sometimes pebbles come down with it
        if (Random.value < 0.6f && FloorBelow(crack, out RaycastHit floor))
        {
            int k = Random.Range(1, 4);
            float fall = crack.y - floor.point.y;
            for (int i = 0; i < k; i++)
            {
                p.position = crack + Random.insideUnitSphere * 0.05f;
                p.velocity = Random.insideUnitSphere * 0.15f;
                p.startSize = Random.Range(0.025f, 0.05f);
                p.startLifetime = Random.Range(4f, 6f);
                p.rotation = Random.value * 360f;
                p.startColor = ParticleFX.Lit(Color.Lerp(stone, Color.black, Random.value * 0.25f), light);
                pebbles.Emit(p, 1);
            }
            float t = Mathf.Sqrt(2f * Mathf.Max(0.1f, fall) / 9.81f);
            pending.Add(new Pending { time = Time.time + t, kind = 1, at = floor.point });
        }
    }

    void PebbleLands(Vector3 at, float light)
    {
        var p = new ParticleSystem.EmitParams();
        Color d = Color.Lerp(stone, Color.white, 0.3f);
        for (int i = 0; i < 3; i++)
        {
            p.position = at + Vector3.up * 0.05f + Random.insideUnitSphere * 0.05f;
            p.velocity = Random.insideUnitSphere * 0.25f + Vector3.up * 0.1f;
            p.startSize = Random.Range(0.12f, 0.2f);
            p.startLifetime = Random.Range(1.2f, 1.8f);
            p.rotation = Random.value * 360f;
            Color c = d;
            c.a = Random.Range(0.18f, 0.28f);
            p.startColor = ParticleFX.Lit(c, light);
            puffs.Emit(p, 1);
        }
    }

    /// <summary>Test: a dust trickle from the nearest temple ceiling (Tools > Particles > Test Ceiling Dust).</summary>
    public static bool TestNearest()
    {
        Camera cam = Camera.main;
        if (cam == null) return false;
        CeilingDrips best = null;
        float bestD = float.MaxValue;
        foreach (var c in Object.FindObjectsByType<CeilingDrips>(FindObjectsSortMode.None))
        {
            if (c.ceilingPoints.Count == 0) continue;
            float d = c.ceilingCollider != null ? c.ceilingCollider.bounds.SqrDistance(cam.transform.position) : float.MaxValue;
            if (d < bestD) { bestD = d; best = c; }
        }
        if (best == null) return false;
        best.Trickle(best.NearestCeilingPoint(cam.transform.position));
        return true;
    }

    // ------------------------------------------------------------------ Shared systems

    static void Ready()
    {
        if (root != null) return;
        root = new GameObject("Ceiling Drip FX");
        quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // Beads: water swelling on the ceiling before it drops
        var waterMat = ParticleFX.GetMaterial("FX Drip Water", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(waterMat, 0.05f, 0.15f);
        beads = ParticleFX.NewSystem("Beads", root.transform, waterMat, 100);
        var sz = beads.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.2f, 0.8f, 0.9f, 1f, 1.2f);

        // Falling drops: stretched streaks, killed when they hit the floor
        drops = ParticleFX.NewSystem("Drops", root.transform, waterMat, 100);
        var main = drops.main;
        main.gravityModifier = 1f;
        var r = drops.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.02f;
        r.lengthScale = 2f;
        var col = drops.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D;
        col.quality = ParticleSystemCollisionQuality.High;
        col.enableDynamicColliders = false;
        col.lifetimeLoss = 1f;                                         // gone the moment it lands
        col.radiusScale = 0.5f;
        col.collidesWith = ~(1 << 2);

        splash = ParticleFX.NewSystem("Splash", root.transform, waterMat, 200);
        main = splash.main;
        main.gravityModifier = 1f;
        r = splash.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.02f;
        r.lengthScale = 1.2f;

        // Ripple rings: flat rings spreading on the puddle
        var ringMat = ParticleFX.GetMaterial("FX Drip Ring", RingTexture(), 0f);
        ringMat.SetFloat("_Cull", 0f);
        rings = ParticleFX.NewSystem("Rings", root.transform, ringMat, 100);
        main = rings.main;
        main.startRotation3D = true;
        r = rings.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = quad;
        r.alignment = ParticleSystemRenderSpace.World;
        sz = rings.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.1f, 1f, 1f);
        var c = rings.colorOverLifetime;
        c.enabled = true;
        c.color = ParticleFX.AlphaFade(0.05f, 0.15f);

        // Dust: fine specks sifting down
        var dustMat = ParticleFX.GetMaterial("FX Ceiling Dust", ParticleFX.DropTexture(), 0f);
        ParticleFX.SetCameraFade(dustMat, 0.05f, 0.2f);
        dust = ParticleFX.NewSystem("Dust", root.transform, dustMat, 400);
        main = dust.main;
        main.gravityModifier = 0.25f;
        CampfireFX.Drag(dust, 1.5f);
        c = dust.colorOverLifetime;
        c.enabled = true;
        c.color = ParticleFX.AlphaFade(0.05f, 0.6f);
        var noise = dust.noise;
        noise.enabled = true;
        noise.strength = 0.06f;
        noise.frequency = 1.5f;
        noise.damping = true;

        var puffMat = ParticleFX.GetMaterial("FX Ceiling Dust Puff", ParticleFX.PuffAtlas(), 0.3f);
        ParticleFX.SetCameraFade(puffMat, 0.1f, 0.4f);
        puffs = ParticleFX.NewSystem("Dust Puffs", root.transform, puffMat, 100);
        ParticleFX.UseAtlas(puffs, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(puffs, 2f);
        sz = puffs.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 1f, 2f);
        c = puffs.colorOverLifetime;
        c.enabled = true;
        c.color = ParticleFX.AlphaFade(0.15f, 0.3f);

        // Pebbles: little stones that bounce and lie still
        var pebbleMat = ParticleFX.GetMaterial("FX Ceiling Pebbles", ParticleFX.ChunkAtlas(), 0f);
        ParticleFX.MakeCutout(pebbleMat, 0.5f);
        pebbles = ParticleFX.NewSystem("Pebbles", root.transform, pebbleMat, 60);
        main = pebbles.main;
        main.gravityModifier = 1f;
        ParticleFX.UseAtlas(pebbles, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        var rot = pebbles.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
        BuildFX.Collide(pebbles, 0.35f, 0.45f, 0.5f, ParticleSystemCollisionQuality.High);
        BuildFX.Shrink(pebbles);

        // Puddles: a dark, damp patch on the stone
        puddleMat = new Material(ParticleFX.GetMaterial("FX Drip Puddle", PuddleTexture(), 0f)) { name = "FX Drip Puddle (dark)" };
        puddleMat.SetColor("_BaseColor", new Color(0.05f, 0.06f, 0.07f, 0.55f));
        puddleMat.SetFloat("_Cull", 0f);
    }

    static Texture2D RingTexture()
    {
        if (ringTexture != null) return ringTexture;
        const int S = 64;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
            float r = Mathf.Sqrt(u * u + v * v);
            float a = Mathf.Exp(-Mathf.Pow((r - 0.85f) / 0.06f, 2f)) + 0.35f * Mathf.Exp(-Mathf.Pow((r - 0.65f) / 0.05f, 2f));
            px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
        }
        ringTexture = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "FX Drip Ring", wrapMode = TextureWrapMode.Clamp };
        ringTexture.SetPixels32(px);
        ringTexture.Apply(true, true);
        return ringTexture;
    }

    // A soft blob with an uneven edge: a wet patch, darker where it's deepest
    static Texture2D PuddleTexture()
    {
        if (puddleTexture != null) return puddleTexture;
        const int S = 128;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        for (int x = 0; x < S; x++)
        {
            float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
            float r = Mathf.Sqrt(u * u + v * v);
            float ang = Mathf.Atan2(v, u);
            float edge = 0.78f + 0.08f * Mathf.Sin(ang * 3f + 1.1f) + 0.05f * Mathf.Sin(ang * 7f + 2.3f) + 0.03f * Mathf.Sin(ang * 13f);
            float a = 1f - ParticleFX.Smooth(edge - 0.25f, edge, r);
            a *= 0.75f + 0.25f * (1f - r);
            px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
        }
        puddleTexture = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "FX Drip Puddle", wrapMode = TextureWrapMode.Clamp };
        puddleTexture.SetPixels32(px);
        puddleTexture.Apply(true, true);
        return puddleTexture;
    }
}
