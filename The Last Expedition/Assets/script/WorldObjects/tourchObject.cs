using UnityEngine;

/// <summary>
/// BRANCH: a flashlight ("torch"). Grab it with F (it goes into your hand), G throws it.
/// While holding it, the Toggle Key (R) turns the light on / off.
/// The light can flicker now and then (like a dying battery): how often, how long and how strong are all variables.
/// Runs on 9V Batteries from the inventory (Uses Batteries): R puts one in when it's empty; no battery = no light.
/// It does NOT touch the colliders' physics material (unlike Rock Object).
/// Hand position, size in hand, grip and sway are on the Liftable Object script.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(LiftableObject))]
public class tourchObject : WorldObject
{
    [Header("Flashlight: Light")]
    [Tooltip("The flashlight's light. Empty = a Spot light is created automatically at the lens.")]
    public Light flashLight;
    [Tooltip("Where the lens is, relative to the flashlight (local space). Used for the auto-created light; you can also move the 'Flashlight Light' child yourself.")]
    public Vector3 lightLocalPosition = new Vector3(0f, 0f, 0.5f);
    [Tooltip("Which way the beam points, relative to the flashlight (degrees, local). (0,0,0) = along the flashlight's local Z.")]
    public Vector3 lightLocalEuler = Vector3.zero;
    [Tooltip("Place the auto-created light at the end of the model's longest side, pointing outward (ignores the two values above).")]
    public bool autoPlaceAtLens = true;
    [Tooltip("Flip the auto-placed light to the other end if the beam comes out of the back.")]
    public bool lensAtOtherEnd = false;
    public LightType lightType = LightType.Spot;
    public Color lightColor = new Color(1f, 0.96f, 0.85f);
    [Min(0f)] public float intensity = 6f;
    [Min(0f)] public float range = 20f;
    [Range(1f, 179f)] public float spotAngle = 45f;
    [Range(0f, 179f)] public float innerSpotAngle = 25f;
    public LightShadows shadows = LightShadows.None;

    [Header("Flashlight: On / Off")]
    [Tooltip("Key that turns the light on / off while you hold the flashlight. None = can't toggle.")]
    public KeyCode toggleKey = KeyCode.R;
    [Tooltip("On = R only works while you hold it. Off = R also works while it lies on the ground (every flashlight in the scene reacts).")]
    public bool toggleOnlyWhenHeld = true;
    public bool onAtStart = false;
    [Tooltip("Turns off when dropped / thrown.")]
    public bool turnOffWhenDropped = false;
    public AudioClip switchOnSound;
    public AudioClip switchOffSound;
    [Tooltip("Light part / glowing lens shown only while on (optional, e.g. an emissive lens mesh).")]
    public GameObject onlyWhenOn;

    [Header("Flashlight: Flicker")]
    [Tooltip("Flicker now and then while on.")]
    public bool flicker = true;
    [Tooltip("Seconds between flickers (random between X and Y).")]
    public Vector2 flickerEvery = new Vector2(4f, 10f);
    [Tooltip("How long one flicker lasts (seconds, random between X and Y).")]
    public Vector2 flickerDuration = new Vector2(0.2f, 0.8f);
    [Tooltip("How fast it blinks during a flicker (blinks per second).")]
    public float flickerSpeed = 18f;
    [Tooltip("How dark it gets during a flicker (1 = fully off, 0 = no change).")]
    [Range(0f, 1f)] public float flickerStrength = 0.9f;
    [Tooltip("Small constant shimmer while on (0 = steady).")]
    [Range(0f, 0.5f)] public float shimmer = 0.03f;

    [Header("Flashlight: Battery")]
    [Tooltip("Seconds of light one battery gives (0 = never runs out; with Uses Batteries, 0 = 10 minutes).")]
    public float batteryTime = 0f;
    [Tooltip("When the battery is below this many seconds it flickers much more often.")]
    public float lowBatteryTime = 20f;
    [Tooltip("Runs on 9V Batteries from the inventory: R with an empty flashlight puts one in (none = it can't turn on), " +
             "and a new one goes in when it runs out. Off = Battery Time just runs down.")]
    public bool usesBatteries = true;
    [Tooltip("Inventory item that powers it (several options: separated by /, the first one you have is used).")]
    public string batteryItem = "9V Battery/Battery";
    [Tooltip("Charge at the start (seconds). -1 = a full battery, 0 = empty (needs a battery first).")]
    public float startCharge = 0f;

    [Tooltip("Part of a full charge one 9V Battery gives (spec: 0.5).")]
    [Range(0.05f, 1f)] public float batteryFill = 0.5f;

    const float DefaultBatterySeconds = 1410f;   // balance spec: 22-25 minutes from full
    /// <summary>Seconds of light from one full battery (0 = never runs out).</summary>
    public float Capacity => usesBatteries ? (batteryTime > 0f ? batteryTime : DefaultBatterySeconds) : batteryTime;

    LiftableObject liftable;
    bool isOn;
    bool wasHeld;
    float batteryLeft;
    float nextFlickerAt;
    float flickerEndsAt;
    float noiseSeed;

    public bool IsOn => isOn;
    public float BatteryLeft => batteryLeft;

    void Reset()
    {
        displayName = "Flashlight";
        breakable = false;
        hitShakeAngle = 0f;
        paintRandomTilt = 0f;
        paintScaleRange = Vector2.one;
        paintSpacing = 1.5f;
        if (TryGetComponent(out LiftableObject l))
        {
            l.weight = 1f;
            l.holdInHand = true;
            l.maxSizeInHand = 0f; // keep its real size
        }
    }

    void Awake()
    {
        liftable = GetComponent<LiftableObject>();
        noiseSeed = Random.value * 100f;
        batteryLeft = usesBatteries ? (startCharge < 0f ? Capacity : Mathf.Min(startCharge, Capacity)) : batteryTime;
        EnsureLight();
        SetOn(onAtStart, false);
        ScheduleNextFlicker();
    }

    void EnsureLight()
    {
        if (flashLight == null)
        {
            var go = new GameObject("Flashlight Light");
            go.transform.SetParent(transform, false);
            flashLight = go.AddComponent<Light>();
            PlaceLight();
        }
        ApplyLightSettings(1f);
    }

    /// <summary>Puts the auto-created light at the lens (end of the longest side) pointing outward, or at the values you set.</summary>
    void PlaceLight()
    {
        if (flashLight == null) return;
        Transform lt = flashLight.transform;
        if (!autoPlaceAtLens)
        {
            lt.localPosition = lightLocalPosition;
            lt.localRotation = Quaternion.Euler(lightLocalEuler);
            return;
        }

        // Longest side of the mesh in this object's local space.
        Bounds local = new Bounds();
        bool first = true;
        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = transform.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (first) { local = new Bounds(p, Vector3.zero); first = false; } else local.Encapsulate(p);
            }
        }
        if (first) { lt.localPosition = lightLocalPosition; lt.localRotation = Quaternion.Euler(lightLocalEuler); return; }

        Vector3 size = Vector3.Scale(local.size, transform.lossyScale);
        Vector3 axis = size.x >= size.y && size.x >= size.z ? Vector3.right : (size.y >= size.z ? Vector3.up : Vector3.forward);
        if (lensAtOtherEnd) axis = -axis;
        lt.localPosition = local.center + Vector3.Scale(axis, local.extents);
        lt.localRotation = Quaternion.LookRotation(axis, axis == Vector3.up || axis == Vector3.down ? Vector3.forward : Vector3.up);
    }

    void ApplyLightSettings(float k)
    {
        if (flashLight == null) return;
        flashLight.type = lightType;
        flashLight.color = lightColor;
        flashLight.intensity = intensity * k;
        flashLight.range = range;
        flashLight.spotAngle = spotAngle;
        flashLight.innerSpotAngle = Mathf.Min(innerSpotAngle, spotAngle);
        flashLight.shadows = shadows;
    }

    void Update()
    {
        bool held = liftable != null && liftable.IsHeld;

        if (toggleKey != KeyCode.None && (held || !toggleOnlyWhenHeld) && GameInput.GetKeyDown(toggleKey))
        {
            if (isOn) SetOn(false, true);
            else TurnOnByHand(held);
        }
        if (turnOffWhenDropped && wasHeld && !held && isOn) SetOn(false, true);
        wasHeld = held;

        if (!isOn || flashLight == null) return;

        if (Capacity > 0f)
        {
            batteryLeft -= Time.deltaTime;
            if (batteryLeft <= 0f)
            {
                batteryLeft = 0f;
                if (usesBatteries && InsertBattery()) { if (held) BuildingPlacer.ShowMessage("Flashlight battery empty: put in a new 9V Battery", 2.5f); }
                else
                {
                    SetOn(false, true);
                    if (held) BuildingPlacer.ShowMessage("The flashlight's battery is empty: find a 9V Battery", 3f);
                    return;
                }
            }
        }

        float k = 1f + (Mathf.PerlinNoise(noiseSeed, Time.time * 5f) * 2f - 1f) * shimmer;

        if (flicker)
        {
            if (Time.time >= nextFlickerAt && Time.time >= flickerEndsAt)
            {
                flickerEndsAt = Time.time + RandomRange(flickerDuration);
                ScheduleNextFlicker();
            }
            bool dark = false;
            if (Time.time < flickerEndsAt)
            {
                // Uneven blinking: noise above a threshold = dark.
                float n = Mathf.PerlinNoise(noiseSeed + 10f, Time.time * flickerSpeed);
                dark = n > 0.45f;
                if (dark) k *= 1f - flickerStrength;
            }
            if (dark && !flickerDark) ToolAudio.FlickerBlink(this); // one flicker click per blink, on the blink
            flickerDark = dark;
        }
        ApplyLightSettings(k);
    }

    bool flickerDark;

    void ScheduleNextFlicker()
    {
        float wait = RandomRange(flickerEvery);
        if (Capacity > 0f && batteryLeft < lowBatteryTime) wait *= 0.25f; // dying battery: flickers a lot
        nextFlickerAt = Mathf.Max(flickerEndsAt, Time.time) + wait;
    }

    static float RandomRange(Vector2 r) => Random.Range(Mathf.Min(r.x, r.y), Mathf.Max(r.x, r.y));

    /// <summary>Turns the light on / off.</summary>
    public void SetOn(bool on, bool playSound)
    {
        if (on && Capacity > 0f && batteryLeft <= 0f) on = false;
        if (playSound && on != isOn) PlaySound(on ? switchOnSound : switchOffSound, transform.position);
        isOn = on;
        if (flashLight != null) flashLight.enabled = on;
        if (onlyWhenOn != null) onlyWhenOn.SetActive(on);
        if (on) { flickerEndsAt = 0f; ScheduleNextFlicker(); }
    }

    /// <summary>Refills the battery (seconds).</summary>
    public void Recharge(float seconds)
    {
        if (Capacity <= 0f) return;
        batteryLeft = Mathf.Min(Capacity, batteryLeft + seconds);
    }

    /// <summary>R on a flashlight that's off: an empty one gets a battery from the inventory first.</summary>
    void TurnOnByHand(bool held)
    {
        if (Capacity > 0f && batteryLeft <= 0f)
        {
            if (!usesBatteries || !InsertBattery())
            {
                BuildingPlacer.ShowMessage(usesBatteries ? "The flashlight needs a 9V Battery" : "The flashlight's battery is empty", 2.5f);
                return;
            }
            BuildingPlacer.ShowMessage("You put a 9V Battery in the flashlight", 2f);
        }
        SetOn(true, true);
        if (held && Capacity > 0f && usesBatteries) BuildingPlacer.ShowMessage($"Flashlight battery {Mathf.CeilToInt(batteryLeft / Capacity * 100f)}%", 1.5f);
    }

    /// <summary>Uses up one battery from the inventory and fills the flashlight. False if you have none.</summary>
    bool InsertBattery()
    {
        if (!GhostSlot.TakeOne(batteryItem)) return false;
        batteryLeft = Mathf.Min(Capacity, batteryLeft + Capacity * batteryFill);   // balance spec: a battery = +50%
        return true;
    }

    /// <summary>Charge left, for saving (seconds).</summary>
    public float Charge { get => batteryLeft; set => batteryLeft = Mathf.Clamp(value, 0f, Mathf.Max(Capacity, 0f)); }

    void OnValidate()
    {
        if (!Application.isPlaying || flashLight == null) return;
        if (flashLight.gameObject.name == "Flashlight Light") PlaceLight(); // live-move the auto light while tuning
        if (isOn) ApplyLightSettings(1f);
    }
}
