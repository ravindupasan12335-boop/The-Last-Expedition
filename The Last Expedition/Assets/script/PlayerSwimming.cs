using UnityEngine;

/// <summary>
/// Swimming for the Rigidbody player (added automatically by Cube_Player_Movement).
/// Works in every water source: the sea (OceanSurface, follows the waves) and every pond / lake / river (WaterBody).
///
/// - Water reaches the chest (Swim Start Depth x body height) -> the player swims: no gravity, floats with the head
///   above the surface, WASD swims where you look, Shift swims faster.
/// - Space = swim up / climb out at the shore. C or Ctrl = dive down. Let go and you float back up.
/// - Walk back into shallow water -> normal walking again.
/// </summary>
[DisallowMultipleComponent]
public class PlayerSwimming : MonoBehaviour
{
    [Header("When to swim (fractions of body height)")]
    [Tooltip("Start swimming when the water at the player is this deep (0.6 = chest).")]
    [Range(0.2f, 1f)] public float swimStartDepth = 0.6f;
    [Tooltip("Stop swimming (walk again) when the water gets this shallow and the feet touch ground.")]
    [Range(0.1f, 0.9f)] public float swimStopDepth = 0.45f;
    [Tooltip("How much of the body floats under the surface while resting (0.75 = head and shoulders out).")]
    [Range(0.3f, 0.95f)] public float floatDepth = 0.75f;
    [Tooltip("Seconds the water must stay deep (or shallow) before switching, so sea waves in the surf don't flip swim/walk.")]
    [Range(0f, 1.5f)] public float switchDelay = 0.4f;

    [Header("Speeds (m/s)")]
    public float swimSpeed = 3.2f;
    public float fastSwimSpeed = 5f;
    public float upSpeed = 2.5f;
    public float diveSpeed = 2.5f;
    [Tooltip("How quickly the player floats back up to the surface.")]
    public float floatStrength = 4f;
    [Tooltip("Upward push when pressing Space at the edge, to climb out onto the shore.")]
    public float climbOutSpeed = 5f;

    public bool IsSwimming { get; private set; }
    /// <summary>World height of the water surface at the player (valid while InWater).</summary>
    public float SurfaceY { get; private set; }
    public bool InWater { get; private set; }
    /// <summary>Head under the surface.</summary>
    public bool IsUnderwater { get; private set; }

    Rigidbody rb;
    Collider body;
    bool savedGravity = true;
    float lastSplashTime = -10f;
    float switchTimer;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (rb == null) rb = GetComponentInParent<Rigidbody>();
        body = GetComponent<BoxCollider>();
        if (body == null) body = GetComponent<Collider>();
    }

    void OnDisable() { if (IsSwimming) StopSwimming(); ThirdPerson_Camera.ExtraOffset = Vector3.zero; }

    float BodyHeight => body != null ? Mathf.Max(0.5f, body.bounds.size.y) : 1.8f;
    float FeetY => body != null ? body.bounds.min.y : transform.position.y;

    /// <summary>Highest water surface above this point, from the sea or any WaterBody.</summary>
    public static bool TryGetSurface(Vector3 p, out float surface) => TryGetSurface(p, out surface, out _);

    /// <summary>As above, plus the calm water level (the sea without waves) used to decide swim / walk.</summary>
    public static bool TryGetSurface(Vector3 p, out float surface, out float calmLevel)
    {
        surface = float.MinValue;
        calmLevel = float.MinValue;
        var bodies = WaterBody.All;
        for (int i = 0; i < bodies.Count; i++)
        {
            var w = bodies[i];
            if (w == null || !w.isActiveAndEnabled || !w.ContainsXZ(p)) continue;
            float s = w.SurfaceHeight;
            if (p.y < s && s > surface) { surface = s; calmLevel = s; }
        }
        var ocean = OceanSurface.Instance;
        if (ocean != null && ocean.isActiveAndEnabled && ocean.ContainsXZ(p))
        {
            float s = ocean.GetWaterHeight(p);
            float calm = ocean.SeaLevel;
            if ((p.y < s || p.y < calm) && Mathf.Max(s, calm) > Mathf.Max(surface, calmLevel)) { surface = s; calmLevel = calm; }
        }
        return surface > float.MinValue;
    }

    /// <summary>Called by Cube_Player_Movement every FixedUpdate. Returns true when swimming handled the movement.</summary>
    public bool Step(Vector3 moveDir, bool fast, bool upHeld, bool downHeld, bool grounded, float dt)
    {
        if (rb == null) return false;
        float h = BodyHeight;
        float feet = FeetY;
        Vector3 probe = new Vector3(transform.position.x, feet, transform.position.z);
        InWater = TryGetSurface(probe, out float surface, out float calm);
        SurfaceY = surface;
        // decide on the calm level so passing waves don't flip swim / walk; float on the real (wavy) surface
        float depth = InWater ? calm - feet : 0f;
        IsUnderwater = InWater && surface > feet + h * 0.92f;

        if (!IsSwimming)
        {
            // deep enough for a moment (or falling in fast) -> swim
            bool deep = InWater && depth >= h * swimStartDepth;
            switchTimer = deep ? switchTimer + dt : 0f;
            if (!deep || (switchTimer < switchDelay && depth < h * 1.1f)) return false;
            StartSwimming();
        }
        else
        {
            bool shallow = !InWater || (depth < h * swimStopDepth && grounded) || depth < h * 0.2f;
            switchTimer = shallow ? switchTimer + dt : 0f;
            if (shallow && (switchTimer >= switchDelay || !InWater))
            {
                StopSwimming();
                return false;
            }
        }

        // horizontal: swim where you look
        float speed = fast ? fastSwimSpeed : swimSpeed;
        Vector3 v = moveDir * speed;

        // vertical: float at the surface, Space up, C/Ctrl dive
        float restFeet = surface - h * floatDepth;
        float vy;
        if (downHeld) vy = -diveSpeed;
        else if (upHeld)
        {
            // at the surface: give a push so the player can climb out onto a bank / beach
            bool atSurface = feet >= restFeet - 0.15f;
            vy = atSurface && moveDir.sqrMagnitude > 0.01f ? climbOutSpeed : upSpeed;
        }
        else vy = Mathf.Clamp((restFeet - feet) * floatStrength, -upSpeed, upSpeed);

        rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, new Vector3(v.x, vy, v.z), 1f - Mathf.Exp(-8f * dt));

        if (moveDir.sqrMagnitude > 0.01f && Time.time - lastSplashTime > 0.6f && !IsUnderwater)
        {
            lastSplashTime = Time.time;
            Ripple(new Vector3(transform.position.x, surface, transform.position.z), 0.35f);
        }
        return true;
    }

    void StartSwimming()
    {
        IsSwimming = true;
        switchTimer = 0f;
        savedGravity = rb.useGravity;
        rb.useGravity = false;
        // soften the fall into deep water
        var lv = rb.linearVelocity;
        if (lv.y < -2f) rb.linearVelocity = new Vector3(lv.x, -2f, lv.z);
        Ripple(transform.position, 1f);
    }

    void StopSwimming()
    {
        IsSwimming = false;
        switchTimer = 0f;
        if (rb != null) rb.useGravity = savedGravity;
    }

    // ---------------------------------------------------------------- first-person sway in time with the swim strokes

    [Header("Camera sway while swimming")]
    [Tooltip("Up/down and side sway of the view in time with the strokes (the body plays the Swim animation).")]
    public bool swimCameraSway = true;
    [Tooltip("Metres of up/down sway while swimming forward (treading water uses half).")]
    [Range(0f, 0.2f)] public float swaySwimming = 0.06f;
    [Tooltip("Seconds per stroke (match the Swim Breaststroke clip: 1.5) and per treading cycle (Swim Tread: 2).")]
    public float strokeSeconds = 1.5f, treadSeconds = 2f;

    float swayPhase, swayWeight;

    void Update()
    {
        float dt = Time.deltaTime;
        bool moving = rb != null && new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).sqrMagnitude > 0.5f;
        swayWeight = Mathf.MoveTowards(swayWeight, swimCameraSway && IsSwimming && !IsUnderwater ? 1f : 0f, dt * 2f);
        if (swayWeight <= 0f) { swayPhase = 0f; ThirdPerson_Camera.ExtraOffset = Vector3.zero; return; }
        float period = moving ? strokeSeconds : treadSeconds;
        swayPhase = (swayPhase + dt / Mathf.Max(0.1f, period)) % 1f;
        float amp = swaySwimming * (moving ? 1f : 0.5f) * swayWeight;
        float a = swayPhase * Mathf.PI * 2f;
        // forward stroke: rise as the arms pull, dip as they glide; a little side to side
        Vector3 local = new Vector3(Mathf.Sin(a) * amp * 0.35f, Mathf.Sin(a * (moving ? 1f : 2f)) * amp, 0f);
        ThirdPerson_Camera.ExtraOffset = transform.TransformDirection(local);
    }

    void Ripple(Vector3 p, float strength)
    {
        p.y = SurfaceY;
        var w = WaterBody.FindAt(p, 0.5f);
        if (w != null) { w.AddRipple(p, strength); return; }
        var ocean = OceanSurface.Instance;
        if (ocean != null && ocean.ContainsXZ(p)) ocean.AddRipple(p, strength);
    }
}
