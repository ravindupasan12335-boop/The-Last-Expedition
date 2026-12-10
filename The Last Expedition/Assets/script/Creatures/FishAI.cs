using UnityEngine;

/// <summary>
/// A fish that lives in the water. It swims around its Fish Area (or around where it was put), speeds away when
/// the player comes close, and can only live in water - out of the water it flops and dies.
/// Kill it with a spear (stab or throw), an axe or a thrown rock: it floats up belly-up and you take its
/// raw fish with F (AnimalCarcass gives "Fresh Fish", the raw fish item you cook on a stick).
///
/// Swim animation: the body bends with a wave from head to tail. The bend is baked into a few meshes
/// (Swim Frames, made by Tools > The Last Expedition > Fish > Build Fish Prefab) that are played like a
/// flip-book, faster when it swims faster. Colour: one of Colour Variants is picked for every fish.
/// </summary>
[DisallowMultipleComponent]
public class FishAI : MonoBehaviour
{
    public enum State { Swim, Flee, Dead }

    [Header("Health")]
    [Min(1f)] public float maxHealth = 12f;
    public float health = 12f;
    [Tooltip("Damage from a spear stab (if the spear has no Attack Power).")]
    public float stabDamage = 15f;
    [Tooltip("Damage from an axe / machete swing (if the tool has no Attack Power).")]
    public float swingDamage = 10f;
    [Tooltip("Damage from a thrown spear / rock (if it has no Attack Power).")]
    public float thrownDamage = 12f;
    [Tooltip("A thrown thing must hit at least this fast to hurt.")]
    public float minThrownSpeed = 3f;

    [Header("Swimming")]
    [Tooltip("Normal swimming speed (m/s).")]
    public float swimSpeed = 0.9f;
    [Tooltip("Speed when it swims away from the player (m/s).")]
    public float fleeSpeed = 4.5f;
    [Tooltip("How fast it turns (degrees per second) when calm / when fleeing.")]
    public float turnSpeed = 110f;
    public float fleeTurnSpeed = 420f;
    [Tooltip("No Fish Area: it stays this far from where it was put.")]
    [Min(0.5f)] public float wanderRadius = 6f;
    [Tooltip("Stays at least this far under the surface and above the bottom.")]
    [Min(0f)] public float depthMargin = 0.15f;
    [Tooltip("Swims at most this deep under the surface (m), so you can see and reach it. The Fish Area's value wins.")]
    [Min(0.3f)] public float maxSwimDepth = 1.2f;
    [Tooltip("Rests this long (seconds, min-max) when it reaches a spot.")]
    public Vector2 restSeconds = new Vector2(0.3f, 2.5f);

    [Header("Player")]
    [Tooltip("Swims away fast when the player is this close (m).")]
    public float alertRange = 5f;
    [Tooltip("Keeps fleeing this long after the player is out of range.")]
    public float calmDownSeconds = 2.5f;

    [Header("Out of water")]
    [Tooltip("Dies after this long out of the water (seconds).")]
    public float outOfWaterSeconds = 4f;

    [Header("Animation")]
    [Tooltip("The bent body meshes played in a loop (straight first). Made by Build Fish Prefab.")]
    public Mesh[] swimFrames;
    [Tooltip("The mesh the frames are shown on (the Model child).")]
    public MeshFilter body;
    [Tooltip("Tail beats per second when calm, and when fleeing at full speed.")]
    public float calmBeats = 1.4f;
    public float fleeBeats = 5f;
    [Tooltip("Small side-to-side turn of the whole body with each tail beat (degrees).")]
    public float bodyWiggle = 6f;
    [Tooltip("Doesn't animate farther than this from the camera (m).")]
    public float animateDistance = 45f;

    [Header("Colour")]
    [Tooltip("One of these tints the fish (white = its own colour). Empty = never tinted.")]
    public Color[] colourVariants =
    {
        Color.white,
        new Color(1f, 0.62f, 0.32f),   // orange
        new Color(0.55f, 0.72f, 1f),   // blue
        new Color(0.62f, 0.9f, 0.55f), // green
        new Color(1f, 0.85f, 0.35f),   // gold
        new Color(0.6f, 0.55f, 0.5f),  // dark
        new Color(1f, 0.55f, 0.6f),    // red
    };
    [Tooltip("Picked colour (-1 = random at start).")]
    public int colourIndex = -1;

    [Header("Harvest")]
    [Tooltip("Raw fish you get (press F on the dead fish).")]
    [Min(1)] public int meat = 1;
    public string meatItem = "Fresh Fish";
    [Tooltip("A dead fish disappears after this long if nobody takes it (seconds).")]
    public float bodyLastsSeconds = 150f;

    [HideInInspector] public FishArea area;

    public State CurrentState => state;
    public bool IsDead => state == State.Dead;

    State state = State.Swim;
    Vector3 home, target, velocity;
    float restTimer, fleeTimer, outOfWaterTimer, phase, deadTime, retargetTimer;
    Transform player;
    Rigidbody rb;
    static MaterialPropertyBlock block;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (body == null) body = GetComponentInChildren<MeshFilter>();
    }

    void Start()
    {
        home = transform.position;
        health = Mathf.Clamp(health, 0.01f, maxHealth);
        phase = Random.value * 10f;
        ApplyColour();
        var p = FindAnyObjectByType<Cube_Player_Movement>();
        if (p != null) player = p.transform;
        PickTarget(Vector3.zero);
    }

    // ------------------------------------------------------------------ colour

    public void ApplyColour()
    {
        if (colourVariants == null || colourVariants.Length == 0) return;
        if (colourIndex < 0 || colourIndex >= colourVariants.Length) colourIndex = Random.Range(0, colourVariants.Length);
        Color c = colourVariants[colourIndex];
        if (block == null) block = new MaterialPropertyBlock();
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, c);
            block.SetColor(ColorId, c);
            r.SetPropertyBlock(block);
        }
    }

    // ------------------------------------------------------------------ water

    /// <summary>Water surface and bottom at this x/z, false if there is no water there.</summary>
    public static bool WaterAt(Vector3 p, out float surface, out float bottom)
    {
        surface = bottom = 0f;
        WaterBody w = WaterBody.FindAt(new Vector3(p.x, p.y, p.z), 50f);
        if (w == null)
        {
            // Not inside a pool's depth: is there a pool above/below at this x/z?
            foreach (WaterBody b in WaterBody.All)
                if (b != null && b.isActiveAndEnabled && b.ContainsXZ(p) && Mathf.Abs(b.SurfaceHeight - p.y) < 3f) { w = b; break; }
        }
        if (w != null)
        {
            surface = w.SurfaceHeight;
            bottom = surface - w.depth * Mathf.Abs(w.transform.lossyScale.y);
        }
        else
        {
            OceanSurface o = OceanSurface.Instance;
            if (o == null || !o.isActiveAndEnabled || !o.ContainsXZ(p)) return false;
            surface = o.SeaLevel;
            bottom = surface - o.WorldDepth;
        }
        // The ground under the water (terrain, rocks) is the real bottom.
        if (Physics.Raycast(new Vector3(p.x, surface + 0.05f, p.z), Vector3.down, out RaycastHit hit,
                            surface - bottom + 0.1f, ~0, QueryTriggerInteraction.Ignore)
            && hit.collider.GetComponentInParent<FishAI>() == null)
            bottom = Mathf.Max(bottom, hit.point.y);
        return surface - bottom > 0.05f;
    }

    /// <summary>Is this point under water, with room to swim?</summary>
    public bool InWater(Vector3 p, float margin)
    {
        if (!WaterAt(p, out float s, out float b)) return false;
        float m = Mathf.Min(margin, (s - b) * 0.4f);
        return p.y <= s - m && p.y >= b + m * 0.5f;
    }

    float MaxDepth => area != null ? area.maxSwimDepth : maxSwimDepth;

    /// <summary>The height band it swims in here: under the surface, above the bottom, not deeper than Max Swim Depth.</summary>
    bool SwimBand(Vector3 p, float margin, out float top, out float low)
    {
        top = low = 0f;
        if (!WaterAt(p, out float s, out float b)) return false;
        b = Mathf.Max(b, s - MaxDepth);
        float m = Mathf.Min(margin, (s - b) * 0.35f);
        top = s - m; low = b + m;
        return true;
    }

    /// <summary>How far this point is outside the swim band (0 = inside, -1 = no water).</summary>
    float BandDistance(Vector3 p, float margin)
    {
        if (!SwimBand(p, margin, out float top, out float low)) return -1f;
        return p.y > top ? p.y - top : p.y < low ? low - p.y : 0f;
    }

    /// <summary>A random spot to swim to (in the Fish Area, else near home), pushed away from 'away' if given.</summary>
    void PickTarget(Vector3 away)
    {
        Vector3 threat = transform.position - away;   // where the danger is (when fleeing)
        for (int i = 0; i < 24; i++)
        {
            Vector3 p;
            if (away != Vector3.zero && i >= 8)
            {
                // Cornered (shore or edge of the area behind it): any spot that gets it farther from the danger.
                Vector2 r2 = Random.insideUnitCircle * wanderRadius;
                p = area != null ? area.RandomXZ() : home + new Vector3(r2.x, 0f, r2.y);
                Vector3 flat = p - threat; flat.y = 0f;
                Vector3 now = transform.position - threat; now.y = 0f;
                if (flat.sqrMagnitude < now.sqrMagnitude + 1f && i < 20) continue;
            }
            else if (away != Vector3.zero)
            {
                Vector3 dir = (away + Random.insideUnitSphere * 0.6f); dir.y *= 0.2f;
                p = transform.position + dir.normalized * Random.Range(3f, 7f);
            }
            else if (area != null) p = area.RandomXZ();
            else { Vector2 r = Random.insideUnitCircle * wanderRadius; p = home + new Vector3(r.x, 0f, r.y); }

            if (area != null && !area.ContainsXZ(p)) continue;
            if (area == null && away != Vector3.zero && (p - home).sqrMagnitude > wanderRadius * wanderRadius * 1.6f) continue;
            if (!SwimBand(p, depthMargin, out float top, out float low)) continue;
            p.y = Random.Range(low, top);
            target = p;
            retargetTimer = 8f;
            return;
        }
        target = transform.position; // nowhere better: stay
        retargetTimer = 1f;
    }

    // ------------------------------------------------------------------ update

    void Update()
    {
        float dt = Time.deltaTime;
        if (state == State.Dead) { UpdateDead(dt); return; }

        bool inWater = InWater(transform.position, 0f);
        if (!inWater)
        {
            outOfWaterTimer += dt;
            Flop(dt);
            if (outOfWaterTimer > outOfWaterSeconds)
            {
                Debug.LogWarning($"Fish '{name}' died out of water at {transform.position} (placed outside any water?)", this);
                Die(Vector3.zero);
            }
            return;
        }
        outOfWaterTimer = 0f;

        // Player close: swim away fast.
        if (player != null)
        {
            Vector3 fromPlayer = transform.position - player.position;
            if (fromPlayer.sqrMagnitude < alertRange * alertRange)
            {
                if (state != State.Flee || fleeTimer < calmDownSeconds - 0.6f) PickTarget(fromPlayer);
                state = State.Flee;
                fleeTimer = calmDownSeconds;
            }
        }
        if (state == State.Flee)
        {
            fleeTimer -= dt;
            if (fleeTimer <= 0f) { state = State.Swim; PickTarget(Vector3.zero); }
        }

        bool fleeing = state == State.Flee;
        float maxSpeed = fleeing ? fleeSpeed : swimSpeed;
        Vector3 to = target - transform.position;
        retargetTimer -= dt;

        float wantSpeed = 0f;
        if (to.sqrMagnitude < 0.25f * 0.25f || retargetTimer <= 0f)
        {
            if (fleeing) PickTarget(player != null ? transform.position - player.position : Random.onUnitSphere);
            else
            {
                if (restTimer <= 0f) restTimer = Random.Range(restSeconds.x, restSeconds.y);
                restTimer -= dt;
                if (restTimer <= 0f) PickTarget(Vector3.zero);
            }
        }
        else wantSpeed = maxSpeed * Mathf.Clamp01(to.magnitude / 0.8f + 0.2f);

        // Turn towards the target, then swim forward.
        if (to.sqrMagnitude > 0.0004f)
        {
            Quaternion want = Quaternion.LookRotation(to.normalized, Vector3.up);
            Vector3 e = want.eulerAngles;
            e.x = Mathf.DeltaAngle(0f, e.x); e.x = Mathf.Clamp(e.x, -35f, 35f);
            want = Quaternion.Euler(e.x, e.y, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, (fleeing ? fleeTurnSpeed : turnSpeed) * dt);
        }
        float facing = Mathf.Clamp01(Vector3.Dot(transform.forward, to.normalized) * 0.5f + 0.5f);
        Vector3 wantVel = transform.forward * wantSpeed * facing;
        velocity = Vector3.MoveTowards(velocity, wantVel, (fleeing ? 14f : 2.5f) * dt);

        Vector3 next = transform.position + velocity * dt;
        float nextOut = BandDistance(next, depthMargin * 0.5f);
        bool ok = nextOut == 0f || (nextOut > 0f && nextOut < BandDistance(transform.position, depthMargin * 0.5f));
        if (ok && area != null && !area.ContainsXZ(next) && area.ContainsXZ(transform.position)) ok = false;   // never leaves its area
        if (!ok)
        {
            // Would leave the water (shore, surface, bottom): stop and go somewhere else.
            velocity *= 0.2f;
            next = transform.position;
            PickTarget(fleeing && player != null ? transform.position - player.position : Vector3.zero);
        }
        Move(next);
        Animate(dt, velocity.magnitude);
    }

    void Move(Vector3 p)
    {
        if (rb != null && rb.isKinematic) rb.MovePosition(p);
        transform.position = p;
    }

    void Flop(float dt)
    {
        // On land: lies on its side and twitches.
        phase += dt * 6f;
        float twitch = Mathf.Sin(phase * 3f) * 25f;
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y + twitch * dt * 4f, 90f);
        SetFrame(Mathf.FloorToInt(phase * 2f));
        Vector3 p = transform.position;
        if (Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore)
            && hit.collider.GetComponentInParent<FishAI>() == null)
            Move(new Vector3(p.x, Mathf.MoveTowards(p.y, hit.point.y + 0.05f, 6f * dt), p.z));
    }

    void Animate(float dt, float speed)
    {
        float speed01 = Mathf.InverseLerp(0f, fleeSpeed, speed);
        float beats = Mathf.Lerp(calmBeats * 0.6f, fleeBeats, speed01);
        if (speed < 0.05f) beats = calmBeats * 0.5f; // idle: slow fin/tail motion
        phase += beats * dt;

        Camera cam = Camera.main;
        if (cam != null && (cam.transform.position - transform.position).sqrMagnitude > animateDistance * animateDistance) return;

        if (swimFrames != null && swimFrames.Length > 0)
            SetFrame(Mathf.FloorToInt(Mathf.Repeat(phase, 1f) * swimFrames.Length));
        if (body != null)
        {
            float wiggle = Mathf.Sin(phase * Mathf.PI * 2f) * bodyWiggle * Mathf.Lerp(1f, 0.5f, speed01);
            body.transform.localRotation = Quaternion.Euler(0f, wiggle, 0f);
        }
    }

    void SetFrame(int i)
    {
        if (body == null || swimFrames == null || swimFrames.Length == 0) return;
        Mesh m = swimFrames[((i % swimFrames.Length) + swimFrames.Length) % swimFrames.Length];
        if (m != null && body.sharedMesh != m) body.sharedMesh = m;
    }

    // ------------------------------------------------------------------ damage / death

    public void TakeDamage(float amount, Vector3 hitDirection)
    {
        if (state == State.Dead || amount <= 0f) return;
        health = Mathf.Max(0f, health - amount);
        if (health <= 0f) { Die(hitDirection); return; }
        AnimalVoice.Hurt(this);
        state = State.Flee;
        fleeTimer = calmDownSeconds;
        PickTarget(hitDirection != Vector3.zero ? hitDirection : Random.onUnitSphere);
    }

    public void TakeDamage(float amount) => TakeDamage(amount, Vector3.zero);

    void OnAxeHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(swingDamage), HitDir(hit.point));
    void OnSpearHit(RaycastHit hit) => TakeDamage(ItemDurability.Damage(stabDamage), HitDir(hit.point));

    Vector3 HitDir(Vector3 point)
    {
        Vector3 d = player != null ? point - player.position : transform.forward;
        return d.sqrMagnitude > 1e-6f ? d.normalized : transform.forward;
    }

    void OnCollisionEnter(Collision c)
    {
        if (state == State.Dead) return;
        if (c.rigidbody == null || c.rigidbody.isKinematic) return;
        if (Time.timeSinceLevelLoad < 8f) return;   // loose items settling when the map un-pauses are not throws (5 fish "hurt" sounds at once)
        if (c.collider.GetComponentInParent<Cube_Player_Movement>() != null) return;
        if (c.relativeVelocity.magnitude < minThrownSpeed) return;
        TakeDamage(ItemDurability.Thrown(c, thrownDamage), -c.relativeVelocity.normalized);
    }

    [ContextMenu("Test: Kill")]
    public void Kill() => Die(Vector3.zero);

    void Die(Vector3 push)
    {
        if (state == State.Dead) return;
        AnimalVoice.Died(this);
        state = State.Dead;
        health = 0f;
        deadTime = 0f;
        velocity = push * 0.5f;
        SetFrame(0);
        if (body != null) body.transform.localRotation = Quaternion.identity;

        AnimalCarcass carcass = GetComponent<AnimalCarcass>();
        if (carcass == null) carcass = gameObject.AddComponent<AnimalCarcass>();
        carcass.meat = meat;
        carcass.meatItem = meatItem;
        carcass.harvestBy = AnimalCarcass.HarvestMode.Hand;
        carcass.lastsSeconds = bodyLastsSeconds;
        AnimalCarcass.OnAnimalDied(gameObject);
        if (area != null) area.OnFishDied(this);
    }

    void UpdateDead(float dt)
    {
        deadTime += dt;
        Vector3 p = transform.position;
        velocity = Vector3.MoveTowards(velocity, Vector3.zero, 3f * dt);
        p += velocity * dt;

        // Belly-up, floating at the surface (or lying on the ground out of water).
        Quaternion flat = Quaternion.Euler(0f, transform.eulerAngles.y, 180f);
        if (WaterAt(p, out float surface, out float bottom) && p.y < surface + 0.3f)
        {
            float bob = Mathf.Sin(deadTime * 1.7f) * 0.015f;
            float want = Mathf.Max(bottom + 0.05f, surface - 0.04f + bob);
            p.y = Mathf.MoveTowards(p.y, want, Mathf.Max(1.2f, Mathf.Abs(want - p.y)) * dt);
        }
        else
        {
            flat = Quaternion.Euler(0f, transform.eulerAngles.y, 90f);
            if (Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<FishAI>() == null)
                p.y = Mathf.MoveTowards(p.y, hit.point.y + 0.05f, 4f * dt);
        }
        transform.rotation = Quaternion.RotateTowards(transform.rotation, flat, 240f * dt);
        Move(p);
    }

    void OnDestroy()
    {
        if (area != null) area.OnFishGone(this);
    }

    void OnDrawGizmosSelected()
    {
        if (area != null) return;
        Gizmos.color = new Color(0.2f, 0.7f, 1f);
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, wanderRadius);
        Gizmos.color = new Color(1f, 0.55f, 0f);
        Gizmos.DrawWireSphere(transform.position, alertRange);
    }
}
