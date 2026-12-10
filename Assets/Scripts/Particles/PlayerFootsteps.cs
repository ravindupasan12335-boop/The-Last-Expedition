using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Footstep particles that match the ground under each foot.
///
///   Sand       fine grains and pale puffs of dust kicked back from the heel; a real spray when sprinting
///   Wet sand   (just above the sea) dark clumps instead of dust
///   Dirt       dark flecks of soil and a little dust
///   Mud        (dirt near water, or when the player is soaked) dark mud droplets
///   Grass      tiny blades flicked up and spinning (terrain grass details too)
///   Stone      a few small pebbles and the faintest dust
///
/// Steps come from the real feet: the moment a foot is set down (step) and the moment the heel lifts (kick-up,
/// thrown backwards, bigger the faster you go). Jumping puffs dust from the push-off; landing sends a ring of dust
/// rushing out along the ground, bigger the higher the fall (a cloud rises in the middle after big falls). The colour comes from the
/// actual ground texture, and mixed terrain (70% sand, 30% dirt) mixes the particles too.
///
/// Put it on the player (the object with the Humanoid Animator). Without a Humanoid it steps by distance walked.
/// </summary>
[DisallowMultipleComponent]
public class PlayerFootsteps : MonoBehaviour
{
    [Header("Amount")]
    [Tooltip("Multiplies every particle count.")]
    [Range(0f, 3f)] public float amount = 1f;
    [Tooltip("Speed of a normal walk (m/s).")]
    [Min(0.1f)] public float walkSpeed = 3.5f;
    [Tooltip("Speed of a full sprint (m/s). Between walk and sprint the kick-up keeps growing.")]
    [Min(0.2f)] public float sprintSpeed = 7.5f;
    [Tooltip("How much more is kicked up at full sprint than at a walk.")]
    [Range(1f, 6f)] public float sprintBoost = 3f;
    [Header("Jump & landing")]
    [Tooltip("A ring of dust bursting out along the ground when landing from a jump or fall.")]
    public bool landingBursts = true;
    [Tooltip("A puff and a kick of grains when pushing off for a jump.")]
    public bool takeoffBursts = true;
    [Tooltip("Falls lower than this (m) make no landing ring, just normal steps.")]
    [Min(0f)] public float minFallHeight = 0.35f;
    [Tooltip("A fall from this high (m) or more gives the biggest ring.")]
    [Min(0.5f)] public float biggestRingFallHeight = 6f;
    [Tooltip("Multiplies the size and amount of the landing ring.")]
    [Range(0f, 3f)] public float ringSize = 1f;

    [Header("Ground")]
    [Tooltip("Names to look for in terrain layers / materials / textures, first match wins.")]
    public GroundSurface.Rule[] keywordRules = GroundSurface.DefaultRules;
    [Tooltip("Pick the surface for a terrain layer by hand (beats the keyword rules).")]
    public List<GroundSurface.LayerOverride> layerOverrides = new List<GroundSurface.LayerOverride>();
    [Tooltip("Sand lower than this above the sea is wet: dark clumps instead of dust (m).")]
    [Min(0f)] public float wetSandHeight = 0.6f;
    [Tooltip("Dirt lower than this above the sea is mud (m). A soaked player also makes mud.")]
    [Min(0f)] public float mudHeight = 0.4f;
    [Tooltip("What counts as ground for the feet (the ocean's layer, Ignore Raycast, is left out).")]
    public LayerMask groundLayers = ~(1 << 2);

    [Header("Look")]
    [Tooltip("Dust is paler than the ground it comes from.")]
    [Range(0f, 1f)] public float dustPaleness = 0.3f;
    [Tooltip("Colour of grass blades.")]
    public Color grassColor = new Color(0.36f, 0.52f, 0.2f);
    [Tooltip("Darken with the scene's light (so it doesn't glow at night).")]
    public bool matchSceneLight = true;

    [Header("Debug")]
    [Tooltip("Show what the ground under the player is, top-left of the Game view.")]
    public bool showSurfaceLabel = false;

    /// <summary>The main kind of ground under the player right now.</summary>
    public SurfaceType CurrentSurface { get; private set; } = SurfaceType.Unknown;

    /// <summary>
    /// A foot was set down (or the player landed) on dry ground: (point, ground collider, ground kind, speed,
    /// landing?, fall height). Used for the footstep sounds (PlayerAudio).
    /// </summary>
    public static event System.Action<Vector3, Collider, SurfaceType, float, bool, float> Stepped;

    enum Kind { Step, Kick, Land }

    class Foot
    {
        public Transform bone;
        public float floor = float.MaxValue; // lowest the foot bone gets above the ground (its height when planted)
        public bool planted = true;
        public float lastEvent;
        public float sideSign;
    }

    const float LiftAbove = 0.07f, PlantAbove = 0.035f, MinGapBetweenEvents = 0.12f;

    readonly List<Foot> feet = new List<Foot>();
    readonly GroundSurface.Sample sample = new GroundSurface.Sample();
    readonly RaycastHit[] hits = new RaycastHit[8];
    ParticleSystem dust, grains, chunks, mud, blades, ring;
    Rigidbody body;
    PlayerWetness wetness;
    Vector3 lastPosition, velocity, back, side;
    float speed, sprint01, scale, brightness = 1f;
    bool grounded;
    float airTime, fallSpeed, strideDistance, peakHeight;
    RaycastHit lastGroundHit;
    bool hasLastGround;
    int nextFallbackFoot;

    // ------------------------------------------------------------------ Unity

    void Start()
    {
        body = GetComponentInParent<Rigidbody>();
        wetness = GetComponent<PlayerWetness>();
        lastPosition = transform.position;

        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman)
        {
            AddFoot(anim.GetBoneTransform(HumanBodyBones.LeftFoot), -1f);
            AddFoot(anim.GetBoneTransform(HumanBodyBones.RightFoot), 1f);
        }
        BuildSystems();
    }

    void AddFoot(Transform bone, float sideSign)
    {
        if (bone != null) feet.Add(new Foot { bone = bone, sideSign = sideSign });
    }

    void OnValidate()
    {
        if (sprintSpeed <= walkSpeed) sprintSpeed = walkSpeed + 0.1f;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        velocity = body != null ? body.linearVelocity : (transform.position - lastPosition) / dt;
        lastPosition = transform.position;
        Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
        speed = flat.magnitude;
        Vector3 forward = speed > 0.2f ? flat / speed : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        back = -forward;
        side = Vector3.Cross(Vector3.up, forward);

        float walk01 = Mathf.Clamp01(speed / walkSpeed);
        sprint01 = Mathf.Clamp01((speed - walkSpeed) / (sprintSpeed - walkSpeed));
        scale = amount * (0.35f + 0.65f * walk01) * (1f + (sprintBoost - 1f) * sprint01);
        brightness = matchSceneLight ? ParticleFX.SceneBrightness() : 1f;

        // Standing on something?
        bool wasGrounded = grounded;
        grounded = Ground(transform.position + Vector3.up * 0.4f, 0.7f, out RaycastHit rootHit);
        if (!grounded)
        {
            if (wasGrounded)
            {
                peakHeight = transform.position.y;
                // Pushing off for a jump (not just walking off an edge)
                if (takeoffBursts && hasLastGround && velocity.y > 1.5f) Takeoff(lastGroundHit);
            }
            airTime += dt;
            fallSpeed = Mathf.Min(fallSpeed, velocity.y);
            peakHeight = Mathf.Max(peakHeight, transform.position.y);
        }
        else
        {
            if (!wasGrounded && landingBursts && airTime > 0.15f)
            {
                float fallHeight = peakHeight - transform.position.y;
                if (fallHeight >= minFallHeight) Landing(rootHit, fallHeight);
            }
            lastGroundHit = rootHit;
            hasLastGround = true;
            airTime = 0f;
            fallSpeed = 0f;
            if (showSurfaceLabel || CurrentSurface == SurfaceType.Unknown)
            {
                ReadGround(rootHit);
                CurrentSurface = sample.Main;
            }
        }

        if (feet.Count > 0) foreach (var f in feet) UpdateFoot(f, dt);
        else StepByDistance(dt, rootHit);
    }

    // ------------------------------------------------------------------ Feet

    void UpdateFoot(Foot f, float dt)
    {
        Vector3 p = f.bone.position;
        if (!Ground(p + Vector3.up * 0.4f, 1f, out RaycastHit hit)) return;

        float h = p.y - hit.point.y;
        f.floor = Mathf.Min(f.floor + dt * 0.03f, h); // slowly forgets, so it follows slopes and animation changes

        bool was = f.planted;
        if (f.planted && h > f.floor + LiftAbove) f.planted = false;
        else if (!f.planted && h < f.floor + PlantAbove) f.planted = true;
        if (was == f.planted) return;

        if (!grounded || speed < 0.4f) return;
        if (Time.time - f.lastEvent < MinGapBetweenEvents)
        {
            if (f.planted) StepSound(hit);   // too soon for more particles, but the foot still lands: the sound plays
            return;
        }
        f.lastEvent = Time.time;

        if (!f.planted) Burst(hit, hit.point + back * 0.06f, Kind.Kick); // heel lifts: kick backwards
        else Burst(hit, hit.point, Kind.Step);                              // foot set down
    }

    // No Humanoid: a step every stride, left and right
    void StepByDistance(float dt, RaycastHit rootHit)
    {
        if (!grounded || speed < 0.4f) return;
        strideDistance += speed * dt;
        float stride = Mathf.Lerp(0.75f, 1.5f, sprint01);
        if (strideDistance < stride) return;
        strideDistance = 0f;
        nextFallbackFoot = 1 - nextFallbackFoot;
        Vector3 p = rootHit.point + side * (nextFallbackFoot == 0 ? -0.12f : 0.12f);
        Burst(rootHit, p, Kind.Step);
        Burst(rootHit, p + back * 0.06f, Kind.Kick);
    }

    // Landing: a ring of dust rushing out along the ground, bigger the higher the fall,
    // plus whatever the ground throws (grains, clumps, mud, grass) and, after big falls, a cloud rising in the middle.
    void Landing(RaycastHit hit, float fallHeight)
    {
        if (UnderWater(hit.point)) return;
        float k = Mathf.Clamp01((fallHeight - minFallHeight) / Mathf.Max(0.1f, biggestRingFallHeight - minFallHeight));
        ReadGround(hit);
        CurrentSurface = sample.Main;
        Stepped?.Invoke(hit.point, hit.collider, SoundSurface(hit.point), speed, true, fallHeight);
        Ring(hit, k, 1f);

        float saved = scale;
        scale = amount * ringSize * Mathf.Lerp(1f, 4f, k);
        Burst(hit, hit.point, Kind.Land);
        scale = saved;
    }

    // Takeoff: a small ring from the push and a kick of grains backwards
    void Takeoff(RaycastHit hit)
    {
        if (UnderWater(hit.point)) return;
        ReadGround(hit);
        Ring(hit, 0.1f + 0.15f * sprint01, 0.45f);
        float saved = scale;
        scale = Mathf.Max(scale, amount) * 1.6f;
        Burst(hit, hit.point + back * 0.08f, Kind.Kick);
        scale = saved;
    }

    bool UnderWater(Vector3 p) => ParticleFX.InWater(p + Vector3.up * 0.03f, out _); // the sea, ponds, puddles

    // How high this spot is above the nearest water: the sea, or a pond / puddle it's in or right next to
    // (the ground at a pond's edge is wet too). MaxValue = no water nearby.
    static float HeightAboveWater(Vector3 p)
    {
        float above = float.MaxValue;
        OceanSurface ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p)) above = p.y - ocean.SeaLevel;
        foreach (WaterBody pond in WaterBody.All)
        {
            if (pond == null || !pond.isActiveAndEnabled) continue;
            Vector3 toCentre = pond.transform.position - p;
            toCentre.y = 0f;
            Vector3 step = toCentre.sqrMagnitude > 2.25f ? toCentre.normalized * 1.5f : toCentre;
            if (!pond.ContainsXZ(p) && !pond.ContainsXZ(p + step)) continue;   // more than about 1.5 m from its edge
            above = Mathf.Min(above, p.y - pond.SurfaceHeight);
        }
        return above;
    }

    // How much this ground puffs up dust in a ring (dry sand the most, mud none), and the dust colour
    float RingDustiness(Vector3 at, out Color dustColor)
    {
        float aboveSea = HeightAboveWater(at);
        bool soaked = wetness != null && wetness.Wetness > 0.6f;

        float total = 0f, weight = 0f;
        Color color = Color.clear;
        for (int i = 0; i < sample.count; i++)
        {
            var l = sample.layers[i];
            float d;
            switch (l.type)
            {
                case SurfaceType.Sand: d = aboveSea < wetSandHeight ? 0.25f : 1f; break;
                case SurfaceType.Dirt: d = (aboveSea < mudHeight || soaked) ? 0f : 0.8f; break;
                case SurfaceType.Stone: d = 0.45f; break;
                case SurfaceType.Grass: d = 0.35f; break;
                default: d = 0f; break;
            }
            total += d * l.weight;
            color += Color.Lerp(l.color, Color.white, dustPaleness) * l.weight;
            weight += l.weight;
        }
        if (sample.grass > 0.2f) total *= Mathf.Lerp(1f, 0.4f, sample.grass); // grass holds the dust down
        dustColor = weight > 0f ? color / weight : new Color(0.8f, 0.75f, 0.65f);
        return weight > 0f ? total / weight : 0f;
    }

    void Ring(RaycastHit hit, float k, float strength)
    {
        if (ring == null) return;
        float dusty = RingDustiness(hit.point, out Color dustColor) * strength * ringSize;
        if (dusty <= 0.01f) return;

        // Directions along the ground, so the ring follows slopes
        Vector3 normal = hit.normal.y > 0.3f ? hit.normal : Vector3.up;
        int n = Mathf.RoundToInt(Mathf.Lerp(10f, 42f, k) * Mathf.Clamp01(dusty + 0.3f) * Mathf.Max(0.3f, ringSize));
        float speedOut = Mathf.Lerp(1.4f, 5.5f, k);
        float size = Mathf.Lerp(0.22f, 0.7f, k);
        float alpha = Mathf.Lerp(0.3f, 0.55f, k) * Mathf.Clamp01(dusty);
        Vector3 centre = hit.point + normal * 0.06f;
        var ep = new ParticleSystem.EmitParams();
        float start = R(0f, Mathf.PI * 2f);
        for (int i = 0; i < n; i++)
        {
            float a = start + (i + R(-0.35f, 0.35f)) / n * Mathf.PI * 2f; // evenly round, a little uneven
            Vector3 dir = Vector3.ProjectOnPlane(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), normal).normalized;
            ep.position = centre + dir * R(0.05f, 0.25f);
            ep.velocity = dir * speedOut * R(0.7f, 1.2f) + normal * R(0.05f, 0.4f) * (0.5f + k);
            ep.startSize = size * R(0.75f, 1.25f);
            ep.startLifetime = R(0.9f, 1.5f) * Mathf.Lerp(1f, 1.6f, k);
            ep.startColor = Shade(dustColor, 0.06f, alpha * R(0.7f, 1f));
            ep.rotation = R(0f, 360f);
            ep.angularVelocity = R(-60f, 60f);
            ring.Emit(ep, 1);
        }

        // Big falls: a cloud billowing up in the middle
        if (k > 0.35f)
        {
            int m = Mathf.RoundToInt(Mathf.Lerp(2f, 8f, k) * Mathf.Clamp01(dusty + 0.2f));
            for (int i = 0; i < m; i++)
            {
                ep.position = centre + Random.insideUnitSphere * 0.3f;
                ep.velocity = normal * R(0.8f, 2f) * k + Random.insideUnitSphere * 0.6f;
                ep.startSize = size * R(1f, 1.6f);
                ep.startLifetime = R(1.4f, 2.2f);
                ep.startColor = Shade(dustColor, 0.06f, alpha * R(0.6f, 0.9f));
                ep.rotation = R(0f, 360f);
                ep.angularVelocity = R(-30f, 30f);
                ring.Emit(ep, 1);
            }
        }
    }

    // A raycast down that ignores the player's own colliders and triggers
    bool Ground(Vector3 from, float distance, out RaycastHit best)
    {
        best = default;
        int n = Physics.RaycastNonAlloc(from, Vector3.down, hits, distance, groundLayers, QueryTriggerInteraction.Ignore);
        bool found = false;
        for (int i = 0; i < n; i++)
        {
            if (hits[i].collider.transform.IsChildOf(transform.root)) continue;
            if (!found || hits[i].distance < best.distance) { best = hits[i]; found = true; }
        }
        return found;
    }

    void ReadGround(RaycastHit hit) => GroundSurface.Read(hit, keywordRules, layerOverrides, sample);

    // The one kind of ground a step sounds like: the biggest layer (dirt by the water or when soaked = mud),
    // or grass where the terrain grass is thick.
    SurfaceType SoundSurface(float aboveSea, bool soaked)
    {
        if (sample.grass > 0.45f) return SurfaceType.Grass;
        SurfaceType t = sample.Main;
        if (t == SurfaceType.Dirt && (aboveSea < mudHeight || soaked)) t = SurfaceType.Mud;
        return t;
    }

    void StepSound(RaycastHit hit)
    {
        if (Stepped == null || UnderWater(hit.point)) return;
        ReadGround(hit);
        Stepped(hit.point, hit.collider, SoundSurface(hit.point), speed, false, 0f);
    }

    SurfaceType SoundSurface(Vector3 point) => SoundSurface(HeightAboveWater(point), wetness != null && wetness.Wetness > 0.6f);

    // ------------------------------------------------------------------ What comes off the ground

    void Burst(RaycastHit hit, Vector3 point, Kind kind)
    {
        ReadGround(hit);
        CurrentSurface = sample.Main;

        // Wet ground near the sea or a pond; under water nothing is kicked up (splashes are a different effect)
        if (UnderWater(point)) return;
        float aboveSea = HeightAboveWater(point);
        bool soaked = wetness != null && wetness.Wetness > 0.6f;
        if (kind == Kind.Step) Stepped?.Invoke(point, hit.collider, SoundSurface(aboveSea, soaked), speed, false, 0f);

        Vector3 at = point + Vector3.up * 0.03f;
        for (int i = 0; i < sample.count; i++)
        {
            GroundSurface.Layer layer = sample.layers[i];
            SurfaceType type = layer.type;
            bool wet = false;
            if (type == SurfaceType.Sand && aboveSea < wetSandHeight) wet = true;
            if (type == SurfaceType.Dirt && (aboveSea < mudHeight || soaked)) type = SurfaceType.Mud;
            Emit(type, wet, layer.color, at, kind, layer.weight);
        }
        if (sample.grass > 0.2f) Emit(SurfaceType.Grass, false, grassColor, at, kind, sample.grass);
    }

    static int Count(float x) => Mathf.Max(0, Mathf.FloorToInt(x + Random.value));
    static float R(float a, float b) => Random.Range(a, b);

    Color Shade(Color c, float vary, float alpha)
    {
        float k = R(1f - vary, 1f + vary) * brightness;
        return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), alpha);
    }

    // Direction for a kick: backwards and up, wider and higher when sprinting
    Vector3 KickVelocity(float backMin, float backMax, float upMin, float upMax)
    {
        float boost = 0.6f + 0.7f * sprint01;
        return back * R(backMin, backMax) * boost + Vector3.up * R(upMin, upMax) * (0.7f + 0.5f * sprint01)
             + side * R(-0.45f, 0.45f); // not the player's speed: the foot is almost still when it pushes off
    }

    // Direction for a step or landing: out to the sides, a little up
    Vector3 Radial(float outMin, float outMax, float upMin, float upMax)
    {
        float a = R(0f, Mathf.PI * 2f);
        return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * R(outMin, outMax) + Vector3.up * R(upMin, upMax);
    }

    void Emit(SurfaceType type, bool wet, Color color, Vector3 at, Kind kind, float weight)
    {
        float s = scale * weight;
        float land = kind == Kind.Land ? 1f : 0f;
        Color dustColor = Color.Lerp(color, Color.white, dustPaleness);
        Color darkWet = color * 0.6f;

        switch (type)
        {
            case SurfaceType.Sand when !wet:
                if (kind == Kind.Kick)
                {
                    Spawn(grains, Count(10f * s), at, () => KickVelocity(0.6f, 2f, 0.6f, 1.8f), 0.008f, 0.02f, 0.35f, 0.7f, color, 0.15f, 0.9f);
                    Spawn(dust, Count(1.5f * s), at + Vector3.up * 0.05f, () => KickVelocity(0.3f, 1f, 0.1f, 0.4f),
                          0.15f * (1f + 0.8f * sprint01), 0.3f * (1f + 0.8f * sprint01), 0.7f, 1.4f, dustColor, 0.08f, 0.3f + 0.2f * sprint01);
                }
                else
                {
                    Spawn(grains, Count((3f + 12f * land) * s), at, () => Radial(0.3f, 0.9f + land, 0.3f, 0.8f + land), 0.008f, 0.018f, 0.3f, 0.6f, color, 0.15f, 0.9f);
                    Spawn(dust, Count((0.8f + 5f * land) * s), at, () => Radial(0.1f + land, 0.4f + 1.2f * land, 0.05f, 0.25f),
                          0.12f, 0.24f + 0.2f * land, 0.6f, 1.2f + land, dustColor, 0.08f, 0.25f);
                }
                break;

            case SurfaceType.Sand: // wet sand: clumps, no dust
                if (kind == Kind.Kick)
                {
                    Spawn(chunks, Count(3f * s), at, () => KickVelocity(0.5f, 1.4f, 0.4f, 1.1f), 0.02f, 0.045f, 0.6f, 1f, darkWet, 0.12f, 1f);
                    Spawn(grains, Count(2f * s), at, () => KickVelocity(0.5f, 1.4f, 0.4f, 1f), 0.008f, 0.016f, 0.3f, 0.6f, darkWet, 0.1f, 0.9f);
                }
                else Spawn(chunks, Count((0.6f + 4f * land) * s), at, () => Radial(0.2f, 0.6f + land, 0.2f, 0.6f + land), 0.015f, 0.035f, 0.5f, 0.9f, darkWet, 0.12f, 1f);
                break;

            case SurfaceType.Dirt:
                if (kind == Kind.Kick)
                {
                    Spawn(chunks, Count(5f * s), at, () => KickVelocity(0.5f, 1.6f, 0.5f, 1.4f), 0.012f, 0.03f, 0.5f, 0.9f, color * 0.85f, 0.18f, 1f);
                    Spawn(dust, Count(0.6f * s), at + Vector3.up * 0.04f, () => KickVelocity(0.2f, 0.7f, 0.05f, 0.3f), 0.15f, 0.3f, 0.6f, 1.2f, dustColor, 0.08f, 0.2f);
                }
                else
                {
                    Spawn(chunks, Count((2f + 8f * land) * s), at, () => Radial(0.2f, 0.7f + land, 0.3f, 0.8f + land), 0.01f, 0.025f, 0.4f, 0.8f, color * 0.85f, 0.18f, 1f);
                    Spawn(dust, Count((0.3f + 3f * land) * s), at, () => Radial(0.1f + land, 0.3f + land, 0.05f, 0.2f), 0.12f, 0.25f + 0.2f * land, 0.6f, 1.2f, dustColor, 0.08f, 0.18f);
                }
                break;

            case SurfaceType.Mud:
                Color mudColor = color * 0.5f;
                if (kind == Kind.Kick)
                    Spawn(mud, Count(6f * s), at, () => KickVelocity(0.5f, 1.6f, 0.8f, 1.8f), 0.015f, 0.035f, 0.4f, 0.7f, mudColor, 0.15f, 1f);
                else
                    Spawn(mud, Count((5f + 10f * land) * s), at, () => Radial(0.3f, 0.9f + land, 0.5f, 1.2f + land), 0.012f, 0.03f, 0.35f, 0.6f, mudColor, 0.15f, 1f);
                break;

            case SurfaceType.Grass:
                if (kind == Kind.Kick)
                {
                    Spawn(blades, Count(2.5f * s), at, () => KickVelocity(0.5f, 1.5f, 1f, 2.2f), 0.05f, 0.1f, 0.8f, 1.4f, grassColor, 0.2f, 1f, true);
                    Spawn(chunks, Count(1f * s), at, () => KickVelocity(0.4f, 1.2f, 0.4f, 1f), 0.01f, 0.02f, 0.4f, 0.7f, new Color(0.3f, 0.22f, 0.14f), 0.15f, 1f);
                }
                else Spawn(blades, Count((0.6f + 4f * land) * s), at, () => Radial(0.2f, 0.6f + land, 0.6f, 1.4f + land), 0.04f, 0.09f, 0.7f, 1.2f, grassColor, 0.2f, 1f, true);
                break;

            case SurfaceType.Stone:
                Color grey = Color.Lerp(color, Color.gray, 0.3f);
                if (kind == Kind.Kick)
                {
                    Spawn(chunks, Count(0.8f * s), at, () => KickVelocity(0.4f, 1.2f, 0.3f, 0.9f), 0.008f, 0.018f, 0.4f, 0.8f, grey, 0.15f, 1f);
                    Spawn(dust, Count(0.3f * s), at, () => KickVelocity(0.2f, 0.6f, 0.05f, 0.2f), 0.12f, 0.22f, 0.5f, 1f, Color.Lerp(grey, Color.white, 0.4f), 0.05f, 0.12f);
                }
                else Spawn(dust, Count((0.2f + 2f * land) * s), at, () => Radial(0.1f + land, 0.3f + land, 0.03f, 0.15f), 0.12f, 0.22f, 0.5f, 1f, Color.Lerp(grey, Color.white, 0.4f), 0.05f, 0.1f);
                break;
        }
    }

    void Spawn(ParticleSystem ps, int count, Vector3 at, System.Func<Vector3> velocityOf, float sizeMin, float sizeMax,
               float lifeMin, float lifeMax, Color color, float vary, float alpha, bool spin = false)
    {
        if (ps == null || count <= 0) return;
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            ep.position = at + new Vector3(R(-0.05f, 0.05f), 0f, R(-0.05f, 0.05f));
            ep.velocity = velocityOf();
            ep.startSize = R(sizeMin, sizeMax);
            ep.startLifetime = R(lifeMin, lifeMax);
            ep.startColor = Shade(color, vary, alpha);
            ep.rotation = R(0f, 360f);
            ep.angularVelocity = spin ? R(-500f, 500f) : R(-90f, 90f);
            ps.Emit(ep, 1);
        }
    }

    // ------------------------------------------------------------------ Particle systems

    void BuildSystems()
    {
        Material puff = ParticleFX.GetMaterial("FX Step Dust", ParticleFX.PuffAtlas(), 0.15f);
        Material drop = ParticleFX.GetMaterial("FX Droplets", ParticleFX.DropTexture(), 0f);
        Material chunk = ParticleFX.GetMaterial("FX Chunks", ParticleFX.ChunkAtlas(), 0f);
        Material blade = ParticleFX.GetMaterial("FX Grass Blade", ParticleFX.BladeTexture(), 0f);

        // Dust: soft puffs that billow out, slow down fast in the air and hang a moment
        dust = Make("Step Dust", puff, 400, -0.03f, 2.5f, ParticleFX.AlphaFade(0.05f, 0.3f, 0.7f), ParticleFX.Curve(0f, 0.5f, 0.3f, 1f, 1f, 2.2f));
        ParticleFX.UseAtlas(dust, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        dust.GetComponent<ParticleSystemRenderer>().sortMode = ParticleSystemSortMode.Distance;

        // Landing ring: dust that rushes out along the ground, slows down hard, spreads and hangs
        ring = Make("Landing Ring", puff, 600, -0.02f, 3.2f, ParticleFX.AlphaFade(0.04f, 0.3f, 0.75f), ParticleFX.Curve(0f, 0.5f, 0.25f, 1f, 1f, 2.6f));
        ParticleFX.UseAtlas(ring, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        ring.GetComponent<ParticleSystemRenderer>().sortMode = ParticleSystemSortMode.Distance;

        // Grains: tiny specks that fall and are gone when they land
        grains = Make("Step Grains", drop, 1500, 1f, 0f, ParticleFX.AlphaFade(0f, 0.8f, 1f, 1f), null);
        Land(grains, 0f, 1f);

        // Chunks: clumps, soil flecks, pebbles. They land, tumble a bit, lie there and fade
        chunks = Make("Step Chunks", chunk, 800, 1f, 0f, ParticleFX.AlphaFade(0f, 0.75f, 1f, 1f), null);
        ParticleFX.UseAtlas(chunks, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        Land(chunks, 0.25f, 0f);

        // Mud: dark droplets that splat
        mud = Make("Step Mud", drop, 600, 1f, 0f, ParticleFX.AlphaFade(0f, 0.8f, 1f, 1f), null);
        var mr = mud.GetComponent<ParticleSystemRenderer>();
        mr.renderMode = ParticleSystemRenderMode.Stretch;
        mr.velocityScale = 0.04f;
        mr.lengthScale = 1.2f;
        Land(mud, 0f, 1f);

        // Grass blades: flicked up spinning, flutter down
        blades = Make("Step Grass", blade, 300, 0.35f, 1.6f, ParticleFX.AlphaFade(0.02f, 0.7f, 1f, 1f), null);
        Land(blades, 0.1f, 0f);
    }

    ParticleSystem Make(string name, Material mat, int max, float gravity, float drag, Gradient fade, ParticleSystem.MinMaxCurve? size)
    {
        var ps = ParticleFX.NewSystem(name, transform, mat, max);
        var main = ps.main;
        main.gravityModifier = gravity;
        if (drag > 0f)
        {
            var lv = ps.limitVelocityOverLifetime;
            lv.enabled = true;
            lv.limit = 1000f;
            lv.drag = drag;
            lv.multiplyDragByParticleSize = false;
            lv.multiplyDragByParticleVelocity = false;
        }
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = fade;
        if (size.HasValue)
        {
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = size.Value;
        }
        ps.Play();
        return ps;
    }

    // Collide with the ground (not the player's own collider)
    void Land(ParticleSystem ps, float bounce, float lifetimeLoss)
    {
        var c = ps.collision;
        c.enabled = true;
        c.type = ParticleSystemCollisionType.World;
        c.mode = ParticleSystemCollisionMode.Collision3D;
        c.quality = ParticleSystemCollisionQuality.Medium;
        c.collidesWith = groundLayers;
        c.enableDynamicColliders = false;
        c.bounce = bounce;
        c.dampen = 0.6f;
        c.lifetimeLoss = lifetimeLoss;
        c.radiusScale = 0.5f;
    }

    // ------------------------------------------------------------------ Debug

    void OnGUI()
    {
        if (!showSurfaceLabel) return;
        string text = "Ground: " + CurrentSurface;
        for (int i = 0; i < sample.count; i++) text += $"   {sample.layers[i].type} {sample.layers[i].weight:0%}";
        if (sample.grass > 0f) text += $"   grass {sample.grass:0%}";
        GUI.Label(new Rect(10, 10, 600, 24), text);
    }
}
