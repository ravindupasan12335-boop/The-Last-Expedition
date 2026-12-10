using UnityEngine;

/// <summary>
/// Fire-breathing trap: a jet of flame out of the "Fire Mouth" (the lion head of Trap_LionFireWall).
/// The flame blows along the Fire Mouth's blue (Z) arrow; move / rotate that object to aim it.
/// Standing in the flame: a share of max health per tick (5% x 3 ticks a second by default).
/// After touching it the player keeps burning for a while (3% a second for 5 seconds by default), see TempleBurning.
/// The flame front travels out of the mouth at Flame Speed, so the damage reaches as far as the fire has got,
/// and it stops at walls. The fire effects are generated (not saved) from the settings below.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class TempleFireTrap : MonoBehaviour, ITempleTrap
{
    public enum FireMode { Interval, Constant, WhenPlayerNear, Manual }

    [Header("Mouth")]
    [Tooltip("Where the fire comes out. It blows along this object's blue (Z) arrow.")]
    public Transform mouth;
    [Tooltip("Moves where the flame starts, in metres from the mouth:\nX = right (+) / left (-)\nY = up (+) / down (-)\n" +
             "Z = forward (+) / back into the head (-).\nOr select the trap and drag the orange handle in the Scene view.")]
    public Vector3 flameOffset = Vector3.zero;
    [Tooltip("Tilts the flame up (+) or down (-) (degrees).")]
    [Range(-90f, 90f)] public float aimUpDown = 0f;
    [Tooltip("Turns the flame right (+) or left (-) (degrees).")]
    [Range(-90f, 90f)] public float aimLeftRight = 0f;

    /// <summary>Where the flame starts (world), after Flame Offset.</summary>
    public Vector3 FlameOrigin => mouth != null ? mouth.position + mouth.rotation * flameOffset : transform.position;
    /// <summary>The flame's orientation (world): it blows along this rotation's forward, after the aim angles.</summary>
    public Quaternion FlameRotation => (mouth != null ? mouth.rotation : transform.rotation) * Quaternion.Euler(-aimUpDown, aimLeftRight, 0f);
    public Vector3 FlameDirection => FlameRotation * Vector3.forward;

    /// <summary>Sets Flame Offset from a world position (Scene view handle).</summary>
    public void SetFlameOrigin(Vector3 world)
    {
        if (mouth != null) flameOffset = Quaternion.Inverse(mouth.rotation) * (world - mouth.position);
    }

    [Header("Timing")]
    [Tooltip("Interval: fire, pause, fire... | Constant: never stops | WhenPlayerNear: fires when the player comes in front of it | " +
             "Manual: only when a script calls Fire() / SetBurning().")]
    public FireMode mode = FireMode.Interval;
    [Tooltip("How long each blast lasts (seconds).")]
    [Min(0.1f)] public float fireDuration = 2f;
    [Tooltip("Pause between blasts (seconds). In WhenPlayerNear mode: the wait before it can fire again.")]
    [Min(0f)] public float pauseDuration = 2.5f;
    [Tooltip("Warning before each blast: smoke and sparks from the mouth (seconds, 0 = none).")]
    [Min(0f)] public float warmUpTime = 0.7f;
    [Tooltip("Wait before the first blast (seconds), to put several traps out of step.")]
    [Min(0f)] public float startDelay = 0f;
    [Tooltip("Makes each blast / pause a bit longer or shorter at random (0 = always the same).")]
    [Range(0f, 1f)] public float timingRandomness = 0f;
    [Tooltip("WhenPlayerNear: how far beyond the flame's reach the player is noticed (metres).")]
    [Min(0f)] public float detectExtraRange = 2f;

    [Header("Flame shape")]
    [Tooltip("How far the fire reaches (metres).")]
    [Min(0.3f)] public float flameLength = 4f;
    [Tooltip("Width of the flame at the mouth (metres).")]
    [Min(0.02f)] public float flameStartWidth = 0.3f;
    [Tooltip("Width of the flame at its far end (metres).")]
    [Min(0.05f)] public float flameEndWidth = 1.4f;
    [Tooltip("How fast the fire shoots out (metres per second). Faster = a sharper jet.")]
    [Min(0.5f)] public float flameSpeed = 8f;
    [Tooltip("Flame particles per second. More = a thicker, fuller fire.")]
    [Range(10f, 600f)] public float flameDensity = 150f;
    [Tooltip("How wild and swirling the flames are.")]
    [Range(0f, 4f)] public float turbulence = 0.8f;
    [Tooltip("How far the tip of the flame curls up (metres, negative = down).")]
    [Range(-2f, 3f)] public float riseAtTip = 0.5f;
    [Tooltip("How uneven the flame puffs are in size.")]
    [Range(0f, 1f)] public float flicker = 0.4f;
    [Tooltip("The fire stops at walls and objects in the way (and the damage with it).")]
    public bool stopAtWalls = true;
    [Tooltip("Flames splash and spread along whatever they hit instead of vanishing.")]
    public bool splashOnWalls = true;

    [Header("Colour")]
    [Tooltip("Flame colour from the mouth (left) to the tip (right). Alpha fades it out.")]
    public Gradient flameColor = DefaultFlameColor();
    [Tooltip("Bright hot core near the mouth.")]
    public bool innerCore = true;
    public Color coreColor = new Color(1f, 0.93f, 0.65f, 1f);

    [Header("Smoke and embers")]
    public bool smoke = true;
    [Range(0f, 150f)] public float smokeAmount = 25f;
    public Color smokeColor = new Color(0.12f, 0.1f, 0.09f, 0.55f);
    public bool embers = true;
    [Range(0f, 300f)] public float emberAmount = 45f;
    public Color emberColor = new Color(1f, 0.55f, 0.15f, 1f);

    [Header("Light")]
    public bool castLight = true;
    public Color lightColor = new Color(1f, 0.55f, 0.2f);
    [Range(0f, 30f)] public float lightIntensity = 6f;
    [Min(0f)] public float lightRange = 7f;
    [Tooltip("How much the light flickers.")]
    [Range(0f, 1f)] public float lightFlicker = 0.35f;
    public bool lightShadows = false;

    [Header("Damage")]
    [Tooltip("Share of the player's MAX health taken per tick while standing in the flame (%).")]
    [Range(0f, 100f)] public float flameDamagePercent = 5f;
    [Tooltip("Damage ticks per second (in the flame and while burning afterwards).")]
    [Min(0.5f)] public float ticksPerSecond = 3f;
    [Tooltip("After touching the flame: share of MAX health lost per second while still burning (%).")]
    [Range(0f, 100f)] public float afterburnPercentPerSecond = 3f;
    [Tooltip("How long the player keeps burning after leaving the flame (seconds).")]
    [Min(0f)] public float afterburnDuration = 5f;
    [Tooltip("Share of the visible flame width that hurts (1 = all of it, less = only the middle).")]
    [Range(0.2f, 1f)] public float hurtWidth = 0.8f;
    [Tooltip("Small flames on the player while they burn.")]
    public bool showFlamesOnPlayer = true;

    [Header("Sound (optional)")]
    [Tooltip("Plays during the warm-up (hiss / rumble).")]
    public AudioClip warmUpSound;
    [Tooltip("Plays when the blast starts (whoosh).")]
    public AudioClip igniteSound;
    [Tooltip("Loops while the fire is blowing (roar).")]
    public AudioClip fireLoop;
    [Tooltip("Plays when the blast stops.")]
    public AudioClip extinguishSound;
    [Tooltip("One plays at random on every damage tick in the flame (sizzle / pain).")]
    public AudioClip[] burnTickSounds;
    [Tooltip("Loops on the player while they are burning.")]
    public AudioClip playerBurningLoop;
    [Range(0f, 1f)] public float volume = 1f;
    [Min(1f)] public float soundRange = 25f;

    [Header("Materials (filled in by the setup tool)")]
    public Material flameMaterial;
    public Material smokeMaterial;

    [Header("Editor")]
    [Tooltip("Keep the fire blowing in the Scene view while not playing (select the trap to see the particles move).")]
    public bool previewInEditor = false;

    // ---------------------------------------------------------------- state

    enum State { Waiting, WarmUp, Firing }
    State state = State.Waiting;
    float stateEnd;
    bool manualOn;
    float front, tail;          // the part of the flame that exists now: from tail to front (metres from the mouth)
    float level;                // 0..1, fire strength for light / sound
    float nextTick;
    float playerSearchAt;
    Cube_Player_Movement player;
    Collider playerCollider;
    Collider[] ownColliders;
    AudioSource loopSource;
    ParticleSystem flamePS, corePS, smokePS, emberPS;
    Light glow;
    bool dirty = true;
    float flickerSeed;
    const string FxName = "Fire FX";

    public bool IsFiring => state == State.Firing;

    static Gradient DefaultFlameColor()
    {
        var g = new Gradient();
        g.SetKeys(new[]
        {
            new GradientColorKey(new Color(1f, 0.85f, 0.45f), 0f),
            new GradientColorKey(new Color(1f, 0.5f, 0.1f), 0.35f),
            new GradientColorKey(new Color(0.85f, 0.18f, 0.03f), 0.75f),
            new GradientColorKey(new Color(0.3f, 0.05f, 0.02f), 1f),
        }, new[]
        {
            new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f),
        });
        return g;
    }

    // ---------------------------------------------------------------- control (for levers / scripts)

    /// <summary>One blast now (with warm-up), whatever the mode.</summary>
    public void Fire() { if (running && state == State.Waiting) Begin(warmUpTime > 0f ? State.WarmUp : State.Firing); }

    /// <summary>Manual mode: keep blowing (true) or stop (false).</summary>
    public void SetBurning(bool on)
    {
        manualOn = on;
        if (!running) return;
        if (on && state == State.Waiting) Begin(warmUpTime > 0f ? State.WarmUp : State.Firing);
        if (!on && state != State.Waiting) Begin(State.Waiting);
    }

    bool running = true;
    public bool IsRunning => running;

    /// <summary>Off: no fire at all, Fire() is ignored (used by Hidden Trap). On: starts its timing from now.</summary>
    public void SetRunning(bool on)
    {
        if (on == running) return;
        running = on;
        if (!Application.isPlaying) return;
        if (!on) { manualOn = false; if (state != State.Waiting) Begin(State.Waiting); }
        else { state = State.Waiting; stateEnd = Time.time + startDelay; }
    }

    // ---------------------------------------------------------------- lifecycle

    void OnValidate() => dirty = true;

    void OnEnable()
    {
        dirty = true;
        flickerSeed = Random.Range(0f, 100f);
        ownColliders = GetComponentsInChildren<Collider>(true);
        front = tail = 0f;
        state = State.Waiting;
        if (Application.isPlaying)
        {
            float first = startDelay;
            if (mode == FireMode.Interval) first += Vary(pauseDuration) * 0.5f;
            stateEnd = Time.time + first;
        }
    }

    void OnDisable()
    {
        if (loopSource != null) loopSource.Stop();
    }

    void Update()
    {
        if (mouth == null) return;
        if (FxRoot() == null) { BuildFx(); dirty = true; }
        FxRoot().SetPositionAndRotation(FlameOrigin, FlameRotation);    // follows Flame Offset / aim
        if (dirty) { dirty = false; ApplySettings(); }

        if (!Application.isPlaying)
        {
            bool on = previewInEditor;
            SetEmission(on, false);
            front = on ? MaxReach() : 0f; tail = 0f;
            level = on ? 1f : 0f;
            UpdateLight();
            return;
        }

        if (running) RunTimer();
        SetEmission(state == State.Firing, state == State.WarmUp);
        UpdateLight();
        if (loopSource != null) loopSource.volume = volume * level;
    }

    void FixedUpdate()
    {
        if (!Application.isPlaying || mouth == null) return;
        float dt = Time.fixedDeltaTime, reach = MaxReach();
        if (state == State.Firing)
        {
            front = Mathf.Min(front + flameSpeed * dt, reach);
            tail = 0f;
            level = Mathf.MoveTowards(level, 1f, dt * 4f);
        }
        else
        {
            if (front > 0f)
            {
                tail += flameSpeed * dt;
                front = Mathf.Min(front + flameSpeed * dt, reach);
                if (tail >= front) front = tail = 0f;
            }
            level = Mathf.MoveTowards(level, state == State.WarmUp ? 0.25f : 0f, dt * 3f);
        }
        if (front > tail) HurtPlayer();
    }

    // ---------------------------------------------------------------- timing

    float Vary(float t) => t * (1f + (Random.value * 2f - 1f) * 0.5f * timingRandomness);

    void RunTimer()
    {
        switch (mode)
        {
            case FireMode.Constant:
                if (state == State.Waiting && Time.time >= stateEnd) Begin(warmUpTime > 0f ? State.WarmUp : State.Firing);
                else if (state == State.WarmUp && Time.time >= stateEnd) Begin(State.Firing);
                break;
            case FireMode.Manual:
                if (state == State.WarmUp && Time.time >= stateEnd) Begin(State.Firing);
                else if (state == State.Firing && !manualOn && Time.time >= stateEnd) Begin(State.Waiting);
                break;
            default:
                if (state == State.Waiting)
                {
                    bool go = Time.time >= stateEnd && (mode == FireMode.Interval || PlayerInFront());
                    if (go) Begin(warmUpTime > 0f ? State.WarmUp : State.Firing);
                }
                else if (state == State.WarmUp && Time.time >= stateEnd) Begin(State.Firing);
                else if (state == State.Firing && Time.time >= stateEnd) Begin(State.Waiting);
                break;
        }
    }

    void Begin(State s)
    {
        State was = state;
        state = s;
        switch (s)
        {
            case State.WarmUp:
                stateEnd = Time.time + warmUpTime;
                Play(warmUpSound);
                break;
            case State.Firing:
                stateEnd = Time.time + Vary(fireDuration);
                Play(igniteSound);
                if (fireLoop != null)
                {
                    if (loopSource == null)
                    {
                        loopSource = mouth.gameObject.AddComponent<AudioSource>();
                        loopSource.loop = true; loopSource.spatialBlend = 1f; loopSource.playOnAwake = false;
                        loopSource.rolloffMode = AudioRolloffMode.Linear;
                    }
                    loopSource.clip = fireLoop; loopSource.maxDistance = soundRange; loopSource.volume = 0f;
                    loopSource.Play();
                }
                break;
            default:
                stateEnd = Time.time + Vary(pauseDuration);
                if (was == State.Firing) Play(extinguishSound);
                if (loopSource != null) loopSource.Stop();
                break;
        }
    }

    void Play(AudioClip clip)
    {
        if (clip == null || mouth == null) return;
        var go = new GameObject("Fire Sound");
        go.transform.position = FlameOrigin;
        var s = go.AddComponent<AudioSource>();
        s.clip = clip; s.volume = volume; s.spatialBlend = 1f; s.maxDistance = soundRange; s.rolloffMode = AudioRolloffMode.Linear;
        s.Play();
        Destroy(go, clip.length + 0.1f);
    }

    // ---------------------------------------------------------------- damage

    bool FindPlayer()
    {
        if (player != null && playerCollider != null) return true;
        if (Time.time < playerSearchAt) return false;
        playerSearchAt = Time.time + 1f;
        player = FindAnyObjectByType<Cube_Player_Movement>();
        playerCollider = null;
        if (player != null)
            foreach (var c in player.GetComponentsInChildren<Collider>())
                if (!c.isTrigger && c.enabled) { playerCollider = c; break; }
        return player != null && playerCollider != null;
    }

    float RadiusAt(float d) => Mathf.Lerp(flameStartWidth, flameEndWidth, Mathf.Clamp01(d / flameLength)) * 0.5f;

    // Is the player's body inside the part of the flame from 'near' to 'far' (with the width scaled by 'widthScale')?
    bool PlayerIn(float near, float far, float widthScale)
    {
        if (!FindPlayer()) return false;
        Vector3 o = FlameOrigin, f = FlameDirection;
        float t = Mathf.Clamp(Vector3.Dot(playerCollider.bounds.center - o, f), near, far);
        Vector3 q = playerCollider.ClosestPoint(o + f * t);   // the bit of the player nearest the flame's middle
        float tq = Vector3.Dot(q - o, f);
        if (tq < near - 0.05f || tq > far + 0.1f) return false;
        float radial = (q - (o + f * tq)).magnitude;
        return radial <= RadiusAt(tq) * widthScale + 0.02f;
    }

    bool PlayerInFront() => PlayerIn(0f, MaxReach() + detectExtraRange, 1.6f);

    void HurtPlayer()
    {
        if (!PlayerIn(tail, front, hurtWidth)) return;
        var stats = TempleTrapHit.StatsOf(player);
        if (stats == null || stats.IsDead) return;

        TempleBurning.On(player).Expose(afterburnPercentPerSecond, afterburnDuration, ticksPerSecond,
                                        flameMaterial, showFlamesOnPlayer, playerBurningLoop, volume);
        if (Time.time < nextTick) return;
        nextTick = Time.time + 1f / ticksPerSecond;
        stats.Damage(stats.maxHealth * flameDamagePercent / 100f, DamageKind.Fire);
        if (burnTickSounds != null && burnTickSounds.Length > 0)
        {
            var clip = burnTickSounds[Random.Range(0, burnTickSounds.Length)];
            if (clip != null) AudioSource.PlayClipAtPoint(clip, player.transform.position, volume);
        }
    }

    // How far the fire can get before something blocks it.
    float MaxReach()
    {
        if (!stopAtWalls || mouth == null) return flameLength;
        float best = flameLength;
        var hits = Physics.RaycastAll(FlameOrigin, FlameDirection, flameLength, ~0, QueryTriggerInteraction.Ignore);
        foreach (var h in hits)
        {
            if (h.distance >= best || IsOwn(h.collider)) continue;
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue; // the player doesn't shield the fire
            best = h.distance;
        }
        return best;
    }

    bool IsOwn(Collider c)
    {
        if (ownColliders == null) return false;
        foreach (var o in ownColliders) if (o == c) return true;
        return false;
    }

    // ---------------------------------------------------------------- effects

    Transform FxRoot() => mouth != null ? mouth.Find(FxName) : null;

    void BuildFx()
    {
        var root = new GameObject(FxName) { hideFlags = HideFlags.DontSave };
        root.transform.SetParent(mouth, false);
        flamePS = NewPS("Flame", root.transform, flameMaterial);
        corePS = NewPS("Core", root.transform, flameMaterial);
        smokePS = NewPS("Smoke", root.transform, smokeMaterial != null ? smokeMaterial : flameMaterial);
        emberPS = NewPS("Embers", root.transform, flameMaterial);
        var lg = new GameObject("Glow") { hideFlags = HideFlags.DontSave };
        lg.transform.SetParent(root.transform, false);
        glow = lg.AddComponent<Light>();
        glow.type = LightType.Point;
    }

    ParticleSystem NewPS(string name, Transform parent, Material mat)
    {
        var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    void GrabFx()
    {
        Transform root = FxRoot();
        if (root == null) return;
        flamePS = Find<ParticleSystem>(root, "Flame");
        corePS = Find<ParticleSystem>(root, "Core");
        smokePS = Find<ParticleSystem>(root, "Smoke");
        emberPS = Find<ParticleSystem>(root, "Embers");
        glow = Find<Light>(root, "Glow");
    }

    static T Find<T>(Transform root, string name) where T : Component
    {
        Transform t = root.Find(name);
        return t != null ? t.GetComponent<T>() : null;
    }

    void ApplySettings()
    {
        GrabFx();
        if (flamePS == null) return;
        float life = flameLength / flameSpeed;

        // main flame
        Setup(flamePS, flameMaterial, life, flameSpeed, flameEndWidth, flicker, riseAtTip, flameColor, turbulence,
              ConeAngle(), flameStartWidth * 0.4f, flameStartWidth / flameEndWidth);
        Collide(flamePS);

        // hot core near the mouth
        var coreG = new Gradient();
        coreG.SetKeys(new[] { new GradientColorKey(coreColor, 0f), new GradientColorKey(flameColor.Evaluate(0.4f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(coreColor.a, 0.1f), new GradientAlphaKey(0f, 1f) });
        Setup(corePS, flameMaterial, life * 0.4f, flameSpeed, Mathf.Lerp(flameStartWidth, flameEndWidth, 0.3f), flicker * 0.5f, 0f,
              coreG, turbulence * 0.3f, ConeAngle() * 0.5f, flameStartWidth * 0.25f, 0.6f);

        // smoke rolling off the flame
        var smokeG = new Gradient();
        smokeG.SetKeys(new[] { new GradientColorKey(smokeColor, 0f), new GradientColorKey(smokeColor, 1f) },
                       new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(smokeColor.a, 0.3f), new GradientAlphaKey(0f, 1f) });
        Setup(smokePS, smokeMaterial, life * 2.6f, flameSpeed * 0.35f, flameEndWidth * 1.3f, 0.5f, riseAtTip + 0.8f, smokeG,
              turbulence + 0.4f, ConeAngle() * 1.6f, flameStartWidth * 0.5f, 0.3f);
        Collide(smokePS);

        // embers
        var emberG = new Gradient();
        emberG.SetKeys(new[] { new GradientColorKey(emberColor, 0f), new GradientColorKey(emberColor * 0.6f, 1f) },
                       new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        Setup(emberPS, flameMaterial, life * 1.8f, flameSpeed * 0.8f, 0.06f, 0.6f, riseAtTip * 0.5f, emberG, turbulence * 2f + 0.5f,
              ConeAngle() * 2f + 6f, flameStartWidth * 0.3f, 1f);
        var em = emberPS.main;
        em.startSpeed = new ParticleSystem.MinMaxCurve(flameSpeed * 0.4f, flameSpeed * 0.9f);
        em.startLifetime = new ParticleSystem.MinMaxCurve(life * 1.0f, life * 2.2f);
        var er = emberPS.GetComponent<ParticleSystemRenderer>();
        er.renderMode = ParticleSystemRenderMode.Stretch;
        er.velocityScale = 0.04f;
        er.lengthScale = 1f;
        Collide(emberPS);

        if (glow != null)
        {
            glow.transform.localPosition = new Vector3(0f, 0f, flameLength * 0.35f);
            glow.color = lightColor;
            glow.range = lightRange;
            glow.shadows = lightShadows ? LightShadows.Soft : LightShadows.None;
        }
        if (loopSource != null) loopSource.maxDistance = soundRange;
    }

    float ConeAngle() => Mathf.Atan2((flameEndWidth - flameStartWidth) * 0.3f, flameLength) * Mathf.Rad2Deg;

    void Setup(ParticleSystem ps, Material mat, float life, float speed, float size, float sizeJitter, float rise,
               Gradient colour, float noise, float angle, float radius, float startSizeRatio)
    {
        if (ps == null) return;
        ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
        var m = ps.main;
        m.loop = true;
        m.playOnAwake = true;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.scalingMode = ParticleSystemScalingMode.Local;
        m.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.85f, life);
        m.startSpeed = speed;
        m.startSize = new ParticleSystem.MinMaxCurve(size * (1f - sizeJitter * 0.6f), size);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = Color.white;
        m.maxParticles = 2000;
        // rise (metres at the end of the particle's life) -> constant upward acceleration
        m.gravityModifier = -2f * rise / (9.81f * Mathf.Max(0.05f, life * life));

        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = Mathf.Clamp(angle, 0f, 80f);
        sh.radius = Mathf.Max(0.01f, radius);
        sh.radiusThickness = 1f;

        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, Mathf.Clamp01(startSizeRatio)), new Keyframe(0.7f, 1f), new Keyframe(1f, 0.7f)));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = colour;

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-2f, 2f);

        var n = ps.noise;
        n.enabled = noise > 0f;
        n.strength = noise;
        n.frequency = 1.2f;
        n.scrollSpeed = 1.5f;
        n.damping = true;
        n.quality = ParticleSystemNoiseQuality.Medium;

        if (!ps.isPlaying) ps.Play();
    }

    void Collide(ParticleSystem ps)
    {
        if (ps == null) return;
        var c = ps.collision;
        c.enabled = stopAtWalls;
        if (!stopAtWalls) return;
        c.type = ParticleSystemCollisionType.World;
        c.mode = ParticleSystemCollisionMode.Collision3D;
        c.quality = ParticleSystemCollisionQuality.Medium;
        c.dampen = splashOnWalls ? 0.6f : 1f;
        c.bounce = splashOnWalls ? 0.05f : 0f;
        c.lifetimeLoss = splashOnWalls ? 0.2f : 1f;
        c.radiusScale = 0.25f;
        c.enableDynamicColliders = true;
    }

    void SetEmission(bool firing, bool warming)
    {
        Rate(flamePS, firing ? flameDensity : 0f);
        Rate(corePS, firing && innerCore ? flameDensity * 0.5f : 0f);
        Rate(smokePS, !smoke ? 0f : firing ? smokeAmount : warming ? smokeAmount * 0.6f : 0f);
        Rate(emberPS, !embers ? 0f : firing ? emberAmount : warming ? emberAmount * 0.3f : 0f);
    }

    static void Rate(ParticleSystem ps, float rate)
    {
        if (ps == null) return;
        var e = ps.emission;
        e.rateOverTime = rate;
        if (rate > 0f && !ps.isPlaying) ps.Play();
    }

    void UpdateLight()
    {
        if (glow == null) return;
        float f = 1f - lightFlicker + lightFlicker * Mathf.PerlinNoise(Time.time * 9f, flickerSeed) * 1.4f;
        glow.intensity = lightIntensity * level * f;
        glow.enabled = castLight && level > 0.01f;
    }

    void OnDrawGizmosSelected()
    {
        if (mouth == null) return;
        Quaternion aim = FlameRotation;
        Vector3 o = FlameOrigin, f = aim * Vector3.forward, u = aim * Vector3.up, r = aim * Vector3.right;
        float reach = MaxReach();
        Gizmos.color = new Color(1f, 0.45f, 0.05f);
        const int seg = 16;
        for (int i = 0; i < seg; i++)
        {
            float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
            Vector3 d0 = r * Mathf.Cos(a0) + u * Mathf.Sin(a0), d1 = r * Mathf.Cos(a1) + u * Mathf.Sin(a1);
            float r0 = RadiusAt(0f), rr = RadiusAt(reach);
            Gizmos.DrawLine(o + d0 * r0, o + d1 * r0);
            Gizmos.DrawLine(o + f * reach + d0 * rr, o + f * reach + d1 * rr);
            if (i % 4 == 0) Gizmos.DrawLine(o + d0 * r0, o + f * reach + d0 * rr);
        }
        if (reach < flameLength - 0.01f)
        {
            Gizmos.color = new Color(1f, 0.45f, 0.05f, 0.3f);
            Gizmos.DrawLine(o + f * reach, o + f * flameLength); // blocked part
        }
    }
}
