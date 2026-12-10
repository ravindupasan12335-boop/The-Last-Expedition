using UnityEngine;

/// <summary>
/// BRANCH: a torch. Grab it with F (it goes into your hand like a rock), G throws it.
/// It gives light (a Light is created at the top of the model if none is assigned), flickers like fire,
/// shows its Flame Effect (fire particles) while lit, and can burn out.
/// FIRE TORCH rules (Light Only From Fire on):
///   - It starts OUT: you have to light it yourself at a burning campfire - hold it and press F on the
///     campfire, or hold the head into the flames.
///   - The Toggle Key (R) only puts it out.
///   - Rain puts it out (unless you are under a shelter / roof), and it can't be lit in the rain.
///   - A lit torch held at an unlit campfire lights the campfire (F).
/// Hand position, size in hand, grip and sway are on the Liftable Object script.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(LiftableObject))]
public class TorchObject : WorldObject
{
    [Header("Torch: Light")]
    [Tooltip("The torch's light. Empty = one is created automatically at the top of the model.")]
    public Light torchLight;
    [Tooltip("Where the flame is, relative to the torch (used for the auto-created light). Ticked 'Light At Top' ignores this.")]
    public Vector3 lightOffset = new Vector3(0f, 0.5f, 0f);
    [Tooltip("Put the light at the top of the model automatically.")]
    public bool lightAtTop = true;
    public Color lightColor = new Color(1f, 0.6f, 0.25f);
    [Min(0f)] public float intensity = 3f;
    [Min(0f)] public float range = 8f;
    public LightShadows shadows = LightShadows.None;

    [Header("Torch: Flame")]
    [Tooltip("Flame particles / mesh shown while lit (optional, e.g. a fire particle child).")]
    public GameObject flameEffect;
    public bool litOnStart = true;
    [Tooltip("Flicker strength (0 = steady light).")]
    [Range(0f, 1f)] public float flickerAmount = 0.25f;
    public float flickerSpeed = 8f;

    [Header("Torch: Flame Particles (change these to tune the fire, works live in Play mode)")]
    [Tooltip("Ticked: the settings below drive the Flame Effect's particle systems. Unticked: the particles keep their own settings.")]
    public bool controlFlameParticles = true;
    [Tooltip("Where the flame sits on the torch (local to the torch, metres). Move it to the top of the torch head.")]
    public Vector3 flamePosition = new Vector3(0f, 0.62f, 0f);
    [Tooltip("Flames always rise straight up, even when the torch is tilted (like real fire). Unticked = they follow the torch's angle.")]
    public bool flameAlwaysUp = true;
    [Tooltip("Ticked: flames stay glued to the torch. Unticked: flames are left behind in the air as you move it (a fire trail).")]
    public bool flameFollowsTorch = true;
    [Tooltip("Overall size of the whole fire (1 = normal).")]
    [Min(0f)] public float flameScale = 1f;
    [Tooltip("Size of one flame sprite, min / max (metres).")]
    public Vector2 flameSize = new Vector2(0.09f, 0.16f);
    [Tooltip("How long one flame lives, min / max (seconds). Longer = taller fire.")]
    public Vector2 flameLifetime = new Vector2(0.4f, 0.65f);
    [Tooltip("How fast flames rise, min / max (metres per second).")]
    public Vector2 flameSpeed = new Vector2(0.08f, 0.2f);
    [Tooltip("Flames spawned per second.")]
    [Min(0f)] public float flameRate = 22f;
    [Tooltip("Width of the area flames start from (radius, metres). About the radius of the torch head.")]
    [Min(0f)] public float flameRadius = 0.025f;
    [Tooltip("How much the flames spread outwards (cone angle, degrees).")]
    [Range(0f, 60f)] public float flameSpread = 6f;
    [Tooltip("Colour of the flames (white = the texture's own yellow).")]
    public Color flameColor = new Color(1f, 0.45f, 0.2f);
    [Tooltip("How brightly the flames glow.")]
    [Min(0f)] public float flameGlow = 3f;
    [Tooltip("Wobble / waviness of the flames.")]
    [Min(0f)] public float flameTurbulence = 0.05f;
    [Tooltip("Most flame sprites alive at once.")]
    [Min(1)] public int flameMaxParticles = 60;

    [Header("Torch: Fuel")]
    [Tooltip("Seconds it burns before going out (0 = forever).")]
    public float burnTime = 0f;
    [Tooltip("Light fades over this many seconds before it goes out.")]
    public float fadeOutTime = 3f;

    [Header("Torch: Controls")]
    [Tooltip("While holding the torch, this key lights / puts it out. None = can't toggle.")]
    public KeyCode toggleKey = KeyCode.R;
    [Tooltip("Only lit while in your hand (goes out when dropped / thrown).")]
    public bool onlyLitWhenHeld = false;
    [Tooltip("A real fire torch: R lights it only with Matches (one is used up) or a Lighter from the inventory - or hold it into a burning campfire. Off = R lights it for free.")]
    public bool lightOnlyFromFire = true;
    [Tooltip("Lights by itself when its flame end is this close to a burning campfire (metres, 0 = only with F).")]
    [Min(0f)] public float lightFromFireDistance = 0.9f;

    [Header("Torch: Rain")]
    [Tooltip("Rain puts the flame out (not under a shelter or a roof), and it can't be lit while it rains on it.")]
    public bool goesOutInRain = true;
    [Tooltip("Seconds of rain on the flame before it goes out.")]
    [Min(0f)] public float secondsInRainToGoOut = 2.5f;
    [Tooltip("Rain lighter than this doesn't matter.")]
    [Range(0f, 1f)] public float minRain = 0.15f;
    public AudioClip hissSound;
    public AudioClip igniteSound;
    public AudioClip extinguishSound;

    LiftableObject liftable;
    float fuelLeft;
    float noiseSeed;
    bool lit;
    float rainTimer, nextRainCheck, nextFireCheck;
    bool rainOnFlame;

    public bool IsLit => lit;
    public float FuelLeft => fuelLeft;
    /// <summary>Is rain falling on the flame right now (not sheltered)?</summary>
    public bool IsInRain => rainOnFlame;
    /// <summary>World position of the flame (the top of the torch).</summary>
    public Vector3 FlamePosition => torchLight != null ? torchLight.transform.position : transform.TransformPoint(FlameLocalPosition());

    void Reset()
    {
        displayName = "Torch";
        breakable = false;
        hitShakeAngle = 0f;
        paintRandomTilt = 0f;
        paintAlignToSurface = true;
        paintSpacing = 1.5f;
        paintScaleRange = Vector2.one;
        if (TryGetComponent(out LiftableObject l))
        {
            l.weight = 1f;
            l.holdInHand = true;
            l.maxSizeInHand = 0f;                               // keep its real size: a torch is long
            l.handPosition = new Vector3(0.25f, -0.4f, 0.55f);
            l.handPositionWithAxe = new Vector3(-0.27f, -0.4f, 0.55f);
            l.handEuler = new Vector3(-15f, 0f, -10f);          // upright, leaning slightly forward
            l.useOwnGrip = true;
            l.gripPositionOffset = new Vector3(0.03f, -0.15f, -0.03f);
            l.gripRotationOffset = new Vector3(0f, 0f, 90f);
        }
    }

    void Awake()
    {
        liftable = GetComponent<LiftableObject>();
        noiseSeed = Random.value * 100f;
        fuelLeft = burnTime;
        EnsureLight();
        ApplyFlameSettings();
        SetLit(litOnStart && !onlyLitWhenHeld, false);
    }

    /// <summary>Pushes the Flame Particles settings into the Flame Effect's particle systems.</summary>
    public void ApplyFlameSettings()
    {
        if (!controlFlameParticles || flameEffect == null) return;
        Transform f = flameEffect.transform;
        f.localPosition = flamePosition;
        f.localScale = Vector3.one * Mathf.Max(0.0001f, flameScale);
        AimFlame();
        foreach (ParticleSystem ps in flameEffect.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = ps.main;
            main.simulationSpace = flameFollowsTorch ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(Mathf.Max(0.01f, flameLifetime.x), Mathf.Max(0.01f, flameLifetime.y));
            main.startSpeed = new ParticleSystem.MinMaxCurve(flameSpeed.x, flameSpeed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(flameSize.x, flameSize.y);
            main.startColor = flameColor;
            // The flame material glows through its emission (not tinted by particle colour), so colour the
            // glow per torch with a property block; the shared Particle Pack material stays untouched.
            if (ps.TryGetComponent(out ParticleSystemRenderer glowR))
            {
                var mpb = new MaterialPropertyBlock();
                glowR.GetPropertyBlock(mpb);
                mpb.SetColor("_EmissionColor", flameColor * flameGlow);
                glowR.SetPropertyBlock(mpb);
            }
            main.gravityModifier = 0f;
            main.maxParticles = flameMaxParticles;
            var emission = ps.emission; emission.enabled = true; emission.rateOverTime = flameRate;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = Mathf.Max(0.0001f, flameRadius);
            shape.angle = flameSpread;
            shape.radiusThickness = 1f;
            shape.position = Vector3.zero; shape.rotation = Vector3.zero; shape.scale = Vector3.one;
            var noise = ps.noise;
            noise.enabled = flameTurbulence > 0f;
            noise.strength = flameTurbulence; noise.frequency = 2f; noise.scrollSpeed = 1f;
            var collision = ps.collision; collision.enabled = false;
            var lights = ps.lights; lights.enabled = false;   // the torch has its own Light
            var sub = ps.subEmitters; sub.enabled = false;
            // TinyFlames' renderer shifts every sprite sideways (pivot x -0.1); keep the upward shift so
            // flames grow up from the head, but centre them on it.
            if (ps.TryGetComponent(out ParticleSystemRenderer psr)) psr.pivot = new Vector3(0f, psr.pivot.y, 0f);
            // Fade in / out (so short-lived sprites don't pop) and cool slightly towards the tip.
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.75f, 0.6f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            // Grow quickly, then shrink to a point at the tip.
            var sizeLife = ps.sizeOverLifetime; sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.2f)));
        }
    }

    /// <summary>The particle cone emits along its +Z: point it up the torch, or straight up in the world.</summary>
    void AimFlame()
    {
        if (flameEffect == null) return;
        Transform f = flameEffect.transform;
        if (flameAlwaysUp) f.rotation = Quaternion.LookRotation(Vector3.up, Mathf.Abs(transform.forward.y) > 0.99f ? -transform.up : transform.forward);
        else f.localRotation = Quaternion.Euler(-90f, 0f, 0f);
    }

    void LateUpdate()
    {
        if (lit && controlFlameParticles && flameAlwaysUp) AimFlame();
    }

    void EnsureLight()
    {
        if (torchLight != null) return;
        var go = new GameObject("Torch Light");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = FlameLocalPosition();
        torchLight = go.AddComponent<Light>();
        torchLight.type = LightType.Point;
    }

    Vector3 FlameLocalPosition()
    {
        if (!lightAtTop) return lightOffset;
        Bounds b = GetBounds();
        return transform.InverseTransformPoint(new Vector3(b.center.x, b.max.y, b.center.z));
    }

    void Update()
    {
        bool held = liftable != null && liftable.IsHeld;
        UpdateRain();

        if (held && toggleKey != KeyCode.None && GameInput.GetKeyDown(toggleKey))
        {
            if (lit) SetLit(false, true);
            else if (lightOnlyFromFire) TryLightWithStarter();
            else TryLight(true);
        }
        if (!lit && lightFromFireDistance > 0f && Time.time >= nextFireCheck)
        {
            nextFireCheck = Time.time + 0.2f;
            CampfireObject fire = CampfireObject.LitFireNear(FlamePosition, lightFromFireDistance);
            if (fire != null && TryLight(true) && held) BuildingPlacer.ShowMessage("Torch lit", 1.5f);
        }
        if (onlyLitWhenHeld && lit && !held) SetLit(false, true);
        if (onlyLitWhenHeld && !lit && held && litOnStart && fuelLeftOk) SetLit(true, true);

        if (!lit || torchLight == null) return;

        float fuelK = 1f;
        if (burnTime > 0f)
        {
            fuelLeft -= Time.deltaTime;
            if (fuelLeft <= 0f) { fuelLeft = 0f; SetLit(false, true); return; }
            if (fadeOutTime > 0f && fuelLeft < fadeOutTime) fuelK = fuelLeft / fadeOutTime;
        }

        float n = Mathf.PerlinNoise(noiseSeed, Time.time * flickerSpeed);
        float flicker = 1f - flickerAmount + flickerAmount * 2f * n;
        torchLight.intensity = intensity * flicker * fuelK;
        torchLight.range = range * Mathf.Lerp(0.9f, 1.05f, n);
        torchLight.color = lightColor;
        torchLight.shadows = shadows;
    }

    bool fuelLeftOk => burnTime <= 0f || fuelLeft > 0f;

    /// <summary>Rain on the flame: counts up and puts it out.</summary>
    void UpdateRain()
    {
        if (!goesOutInRain) { rainOnFlame = false; return; }
        if (Time.time >= nextRainCheck)
        {
            nextRainCheck = Time.time + 0.25f;
            rainOnFlame = ShelterObject.RainNow() >= minRain && !IsCovered();
        }
        if (!lit || !rainOnFlame) { rainTimer = 0f; return; }
        rainTimer += Time.deltaTime;
        if (rainTimer < secondsInRainToGoOut) return;
        rainTimer = 0f;
        PlaySound(hissSound, FlamePosition);
        SetLit(false, true);
        if (liftable != null && liftable.IsHeld) BuildingPlacer.ShowMessage("The rain put your torch out", 2f);
    }

    /// <summary>A shelter, a roof or anything solid above the flame keeps the rain off.</summary>
    bool IsCovered()
    {
        Vector3 p = FlamePosition;
        if (ShelterObject.IsSheltered(p)) return true;
        Transform player = liftable != null && liftable.IsHeld ? FindPlayerRoot() : null;
        foreach (RaycastHit h in Physics.RaycastAll(p + Vector3.up * 0.3f, Vector3.up, 25f, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform) || (player != null && t.IsChildOf(player))) continue;
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue; // loose items
            return true;
        }
        return false;
    }

    static Transform FindPlayerRoot()
    {
        var p = FindAnyObjectByType<Cube_Player_Movement>();
        return p != null ? p.transform : null;
    }

    /// <summary>
    /// Tries to light the torch (from a campfire or, without Light Only From Fire, by itself).
    /// Fails in the rain or without fuel. Returns true if it is lit now.
    /// </summary>
    public bool TryLight(bool showWhy)
    {
        if (lit) return true;
        if (!CanLight(showWhy)) return false;
        SetLit(true, true);
        return true;
    }

    /// <summary>Lights the torch with the lighter or one match from the inventory (R). True if it is lit now.</summary>
    public bool TryLightWithStarter()
    {
        if (lit) return true;
        if (!CanLight(true)) return false;   // checked first, so no match is wasted in the rain
        string how = FireStarter.TryUse("torch", true);
        if (how == null) return false;
        // the torch catches when the lighter / match flame does (in time with their sounds)
        ToolAudio.Light(how, () =>
        {
            if (this == null || lit) return;
            SetLit(true, true);
            BuildingPlacer.ShowMessage("Torch lit" + FireStarter.UsedText(how), 2f);
        });
        return true;
    }

    /// <summary>Not burnt out and not in the rain.</summary>
    bool CanLight(bool showWhy)
    {
        if (!fuelLeftOk) { if (showWhy) BuildingPlacer.ShowMessage("The torch is burnt out", 2f); return false; }
        if (goesOutInRain && ShelterObject.RainNow() >= minRain && !IsCovered())
        {
            if (showWhy) BuildingPlacer.ShowMessage("Too wet - you can't light the torch in the rain", 2f);
            return false;
        }
        return true;
    }

    /// <summary>Lights or puts out the torch.</summary>
    public void SetLit(bool on, bool playSound)
    {
        if (on && !fuelLeftOk) on = false;
        if (playSound && on != lit) PlaySound(on ? igniteSound : extinguishSound, transform.position);
        lit = on;
        if (torchLight != null)
        {
            torchLight.enabled = on;
            torchLight.color = lightColor;
            torchLight.intensity = intensity;
            torchLight.range = range;
            torchLight.shadows = shadows;
        }
        if (flameEffect != null)
        {
            flameEffect.SetActive(on);
            if (on) foreach (ParticleSystem ps in flameEffect.GetComponentsInChildren<ParticleSystem>(true)) ps.Play(true);
        }
    }

    /// <summary>Adds fuel (seconds). Relights it if it had burnt out and is in hand.</summary>
    public void Refuel(float seconds)
    {
        if (burnTime <= 0f) return;
        fuelLeft = Mathf.Min(burnTime, fuelLeft + seconds);
    }

    void OnValidate()
    {
        ApplyFlameSettings();   // tweak the flame in the Inspector and see it straight away
        if (!Application.isPlaying || torchLight == null) return;
        if (!lightAtTop) torchLight.transform.localPosition = lightOffset;
        if (!lit) return;
        torchLight.color = lightColor;
        torchLight.range = range;
        torchLight.shadows = shadows;
    }
}
