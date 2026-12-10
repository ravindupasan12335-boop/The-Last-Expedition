using UnityEngine;

/// <summary>
/// Cooking effects for a piece of food roasting over a fire:
///   - Steam: white wisps rising off the food while it cooks (and for a little while after it comes off the heat).
///   - Sizzle pops: tiny droplets of fat that pop off the food now and then and fall back.
///   - Burning smoke: thick dark grey-black smoke once it starts to overcook, a warning to take it off.
///
/// Put it on the food. The cooking code tells it two things (every frame, or whenever they change):
///   onHeat   = the food is over the fire right now
///   doneness = 0 raw .. 1 perfectly cooked .. 2 burnt to charcoal
/// e.g. cookingFX.onHeat = true; cookingFX.doneness = cookTime / timeToCook;
/// Overcooking starts just past 1: the dark smoke builds up from there and is thick by about 1.4.
///
/// No cooking yet? Tick "Demo": it cooks by itself while the campfire under it burns, from raw to burnt, and stays burnt.
/// Or: Tools > Particles > Place Test Cooking (a campfire with a piece of meat over it), then press Play.
/// </summary>
[DisallowMultipleComponent]
public class CookingFX : MonoBehaviour
{
    [Header("Cooking state (set by the cooking code)")]
    [Tooltip("Is the food over the fire right now?")]
    public bool onHeat = true;
    [Tooltip("0 raw .. 1 perfectly cooked .. 2 burnt to charcoal. Dark smoke starts just past 1.")]
    [Range(0f, 2f)] public float doneness = 0.5f;

    [Header("Demo (until cooking exists)")]
    [Tooltip("Cook by itself while the campfire under it burns, from raw to burnt (then it stays burnt). Put the fire out and it stops.")]
    public bool demo = false;
    [Tooltip("Demo: seconds on the fire from raw to perfectly cooked.")]
    public float demoCookTime = 40f;
    [Tooltip("Demo: seconds from perfectly cooked to burnt to charcoal.")]
    public float demoBurnTime = 30f;

    [Header("Look")]
    [Tooltip("Size of the food (m). 0 = from the food's own model.")]
    public float foodSize = 0f;
    [Range(0f, 2f)] public float steamAmount = 1f;
    [Range(0f, 2f)] public float sizzleAmount = 1f;
    [Range(0f, 2f)] public float burnSmokeAmount = 1f;
    [Tooltip("Seconds it keeps steaming after it comes off the fire.")]
    public float coolDownTime = 6f;
    [Tooltip("Wind pushing the steam and smoke (m/s, world).")]
    public Vector3 wind = new Vector3(0.3f, 0f, 0.1f);

    /// <summary>True while it's overcooking (the dark smoke is showing).</summary>
    public bool IsBurning => onHeat && doneness > 1.05f;

    ParticleSystem steam, droplets, burnSmoke;
    Transform fxRoot;
    float heat;               // 0 cold .. 1 hot (lags behind onHeat: heats up, cools down slowly)
    float steamCarry, smokeCarry, popTimer, lightTimer;
    float light = 1f;
    Renderer[] renderers;

    void Start()
    {
        renderers = GetComponentsInChildren<Renderer>();
        heat = onHeat ? 1f : 0f;
        Build();
    }

    void OnEnable() { if (fxRoot != null) fxRoot.gameObject.SetActive(true); }
    void OnDisable() { if (fxRoot != null) fxRoot.gameObject.SetActive(false); }
    void OnDestroy() { if (fxRoot != null) Destroy(fxRoot.gameObject); }

    void Update()
    {
        if (fxRoot == null) return;
        float dt = Time.deltaTime;

        if (demo)
        {
            // Cooks only while the fire under it is burning: put the fire out and it stops cooking and cools down.
            // Once it's burnt to charcoal it stays burnt (and keeps smoking while it's on the fire). Right-click the
            // component > "Start Again (Raw)" for a fresh piece.
            onHeat = FireBelowIsBurning();
            if (onHeat) doneness = Mathf.Min(2f, doneness + dt / Mathf.Max(1f, doneness < 1f ? demoCookTime : demoBurnTime));
        }

        heat = onHeat ? Mathf.MoveTowards(heat, 1f, dt / 2f) : Mathf.MoveTowards(heat, 0f, dt / Mathf.Max(0.1f, coolDownTime));

        Bounds food = FoodBounds();
        float radius = Mathf.Max(0.03f, Mathf.Max(food.extents.x, Mathf.Max(food.extents.y, food.extents.z)));
        float sizeK = Mathf.Clamp(radius / 0.1f, 0.4f, 3f);

        lightTimer -= dt;
        if (lightTimer <= 0f) { lightTimer = 0.5f; light = ParticleFX.SceneBrightness(); }

        // Moisture: lots of steam while it cooks, less once it's done, almost none when it's charcoal
        float moisture = doneness < 1f ? Mathf.Lerp(0.5f, 1f, doneness) : Mathf.Lerp(1f, 0.1f, Mathf.Clamp01((doneness - 1f) / 0.8f));
        float steamRate = 7f * steamAmount * moisture * heat * sizeK;
        steamCarry += steamRate * dt;
        while (steamCarry >= 1f) { steamCarry -= 1f; EmitSteam(food, radius); }

        // Sizzle: fat pops, starting once the food is hot, busiest as it gets cooked through
        if (onHeat && heat > 0.4f && sizzleAmount > 0f)
        {
            float busy = Mathf.Clamp01(doneness * 1.5f) * moisture;
            popTimer -= dt;
            if (popTimer <= 0f)
            {
                popTimer = Random.Range(0.15f, 0.9f) / Mathf.Max(0.1f, busy * sizzleAmount);
                Pop(food, radius, Random.Range(2, 6));
            }
        }

        // Burning: dark smoke building up past "cooked"
        float burn = onHeat ? Mathf.Clamp01((doneness - 1.05f) / 0.35f) : Mathf.Clamp01((doneness - 1.05f) / 0.35f) * heat;
        float smokeRate = 14f * burnSmokeAmount * burn * sizeK;
        smokeCarry += smokeRate * dt;
        while (smokeCarry >= 1f) { smokeCarry -= 1f; EmitSmoke(food, radius, burn); }

        SetWind(steam, wind * 0.5f);
        SetWind(burnSmoke, wind * 0.5f);
    }

    /// <summary>Back to raw (for testing: right-click the component in the Inspector).</summary>
    [ContextMenu("Start Again (Raw)")]
    public void StartAgainRaw()
    {
        doneness = 0f;
        heat = 0f;
    }

    CampfireFX fireFX;
    CampfireObject fireObject;
    bool fireSearched;

    // The demo's heat: a campfire this food belongs to, or the nearest one within 2 m. No campfire = always on the heat.
    bool FireBelowIsBurning()
    {
        if (!fireSearched)
        {
            fireSearched = true;
            fireFX = GetComponentInParent<CampfireFX>();
            fireObject = GetComponentInParent<CampfireObject>();
            if (fireFX == null && fireObject == null)
            {
                float best = 2f;
                foreach (var f in FindObjectsByType<CampfireFX>(FindObjectsSortMode.None))
                {
                    float d = Vector3.Distance(f.transform.position, transform.position);
                    if (d < best) { best = d; fireFX = f; }
                }
            }
        }
        if (fireFX != null) return fireFX.IsBurning;
        if (fireObject != null) return fireObject.IsLit;
        return true;
    }

    Bounds FoodBounds()
    {
        bool any = false;
        var b = new Bounds(transform.position, Vector3.one * Mathf.Max(0.05f, foodSize));
        if (foodSize <= 0f && renderers != null)
            foreach (var r in renderers)
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
        if (!any && foodSize <= 0f) b = new Bounds(transform.position, Vector3.one * 0.2f);
        return b;
    }

    // A random point on the upper half of the food
    static Vector3 OnTop(Bounds b)
    {
        Vector3 d = Random.onUnitSphere;
        d.y = Mathf.Abs(d.y) * 0.8f + 0.2f;
        return b.center + Vector3.Scale(d.normalized, b.extents) * 0.9f;
    }

    void EmitSteam(Bounds food, float radius)
    {
        var p = new ParticleSystem.EmitParams
        {
            position = OnTop(food),
            velocity = Vector3.up * Random.Range(0.35f, 0.7f) + Random.insideUnitSphere * 0.08f,
            startSize = Random.Range(0.6f, 1f) * Mathf.Clamp(radius, 0.05f, 0.3f) * 1.2f,
            startLifetime = Random.Range(1.4f, 2.4f),
            rotation = Random.value * 360f,
        };
        Color c = new Color(0.96f, 0.96f, 0.95f, Random.Range(0.22f, 0.38f) * Mathf.Lerp(0.4f, 1f, heat));
        p.startColor = ParticleFX.Lit(c, Mathf.Max(light, 0.35f));
        steam.Emit(p, 1);
    }

    void Pop(Bounds food, float radius, int count)
    {
        Vector3 at = OnTop(food);
        Vector3 outward = (at - food.center).normalized;
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            p.position = at + Random.insideUnitSphere * 0.01f;
            p.velocity = (outward * 0.6f + Vector3.up * 0.8f + Random.insideUnitSphere * 0.7f).normalized * Random.Range(0.8f, 2.2f);
            p.startSize = Random.Range(0.008f, 0.018f);
            p.startLifetime = Random.Range(0.18f, 0.45f);
            p.startColor = Color.Lerp(new Color(1f, 0.92f, 0.7f), new Color(1f, 0.75f, 0.4f), Random.value);
            droplets.Emit(p, 1);
        }
        // A tiny puff of steam where it popped
        var s = new ParticleSystem.EmitParams
        {
            position = at,
            velocity = outward * 0.2f + Vector3.up * 0.4f,
            startSize = Mathf.Clamp(radius, 0.05f, 0.3f) * 0.6f,
            startLifetime = Random.Range(0.6f, 1f),
            rotation = Random.value * 360f,
            startColor = ParticleFX.Lit(new Color(0.97f, 0.97f, 0.96f, 0.35f), Mathf.Max(light, 0.35f)),
        };
        steam.Emit(s, 1);
    }

    void EmitSmoke(Bounds food, float radius, float burn)
    {
        var p = new ParticleSystem.EmitParams
        {
            position = OnTop(food),
            velocity = Vector3.up * Random.Range(0.55f, 1f) + Random.insideUnitSphere * 0.1f,
            startSize = Random.Range(0.8f, 1.2f) * Mathf.Clamp(radius, 0.06f, 0.35f) * 1.6f,
            startLifetime = Random.Range(3f, 5f),
            rotation = Random.value * 360f,
        };
        // Grey at first, nearly black once it's really burning
        Color c = Color.Lerp(new Color(0.36f, 0.35f, 0.34f), new Color(0.08f, 0.075f, 0.07f), Mathf.SmoothStep(0f, 1f, burn));
        c = ParticleFX.Lit(c, Mathf.Lerp(1f, light, 0.5f));
        c.a = Mathf.Lerp(0.35f, 0.75f, burn);
        p.startColor = c;
        burnSmoke.Emit(p, 1);
    }

    static void SetWind(ParticleSystem ps, Vector3 w)
    {
        var f = ps.forceOverLifetime;
        f.x = w.x; f.y = w.y; f.z = w.z;
    }

    // ------------------------------------------------------------------ Particle systems

    void Build()
    {
        fxRoot = new GameObject("Cooking FX (" + name + ")").transform; // in the world, not on the food (food gets carried around)

        // Steam: soft white wisps that rise, spread and vanish
        var steamMat = ParticleFX.GetMaterial("FX Cooking Steam", ParticleFX.PuffAtlas(), 0.15f);
        ParticleFX.SetCameraFade(steamMat, 0.2f, 0.7f);
        steam = ParticleFX.NewSystem("Steam", fxRoot, steamMat, 150);
        ParticleFX.UseAtlas(steam, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        var col = steam.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.15f, 0.35f);
        var sz = steam.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 0.3f, 1.4f, 1f, 3f);
        var rot = steam.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);
        Noise(steam, 0.25f, 1.2f);
        CampfireFX.Drag(steam, 1.2f);
        Force(steam);

        // Sizzle droplets: tiny bright specks of hot fat that pop out and arc down
        var dropMat = ParticleFX.GetMaterial("FX Sizzle", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(dropMat, 1.4f);
        ParticleFX.SetCameraFade(dropMat, 0.05f, 0.15f);
        droplets = ParticleFX.NewSystem("Sizzle Pops", fxRoot, dropMat, 120);
        var main = droplets.main;
        main.gravityModifier = 1f;
        col = droplets.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.001f, 0.5f, 1f, 1f);
        var r = droplets.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.03f;
        r.lengthScale = 1.2f;

        // Burning smoke: thick, dark, rolling upwards
        var smokeMat = ParticleFX.GetMaterial("FX Burning Smoke", ParticleFX.PuffAtlas(), 0.3f);
        ParticleFX.SetCameraFade(smokeMat, 0.3f, 1f);
        burnSmoke = ParticleFX.NewSystem("Burning Smoke", fxRoot, smokeMat, 200);
        ParticleFX.UseAtlas(burnSmoke, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        col = burnSmoke.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.6f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        sz = burnSmoke.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 0.25f, 1.5f, 1f, 4.5f);
        rot = burnSmoke.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
        Noise(burnSmoke, 0.3f, 0.6f);
        CampfireFX.Drag(burnSmoke, 0.6f);
        Force(burnSmoke);

        foreach (var ps in new[] { steam, droplets, burnSmoke }) ps.Play();
    }

    static void Noise(ParticleSystem ps, float strength, float frequency)
    {
        var n = ps.noise;
        n.enabled = true;
        n.strength = strength;
        n.frequency = frequency;
        n.scrollSpeed = 0.4f;
        n.damping = false;
        n.quality = ParticleSystemNoiseQuality.Medium;
    }

    static void Force(ParticleSystem ps)
    {
        var f = ps.forceOverLifetime;
        f.enabled = true;
        f.space = ParticleSystemSimulationSpace.World;
    }
}
