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
    [Tooltip("A real fire torch: R can't light it, only a burning campfire can (F on the fire, or hold it into the flames).")]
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
        SetLit(litOnStart && !onlyLitWhenHeld, false);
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
            else if (lightOnlyFromFire) BuildingPlacer.ShowMessage("Light the torch at a burning campfire", 2f);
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
        if (!fuelLeftOk) { if (showWhy) BuildingPlacer.ShowMessage("The torch is burnt out", 2f); return false; }
        if (goesOutInRain && ShelterObject.RainNow() >= minRain && !IsCovered())
        {
            if (showWhy) BuildingPlacer.ShowMessage("Too wet - you can't light the torch in the rain", 2f);
            return false;
        }
        SetLit(true, true);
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
        if (!Application.isPlaying || torchLight == null) return;
        if (!lightAtTop) torchLight.transform.localPosition = lightOffset;
        if (!lit) return;
        torchLight.color = lightColor;
        torchLight.range = range;
        torchLight.shadows = shadows;
    }
}
