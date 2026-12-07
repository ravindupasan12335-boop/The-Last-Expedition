using UnityEngine;

/// <summary>
/// Signal flare. Goes on a fired flare (FlareGunObject adds it):
///   Flight   a blinding core with a soft glow round it, a thick trail of red smoke that hangs in the air
///            behind it, and sparks shed as it climbs.
///   Burst    at the top of its climb it bursts: a bright flash that lights up the whole area, a ring of sparks
///            and a puff of smoke. Then it hangs in the sky, sinking slowly and drifting with the wind, burning
///            bright red and lighting everything around (a big, flickering red light), dripping sparks and
///            leaving a long column of red smoke. A red light from the flare lights up the whole island while it
///            hangs (strongest at night). It burns about a minute, then dims and goes out; the smoke lingers.
///   Landed   if it hits something before the top, it burns where it lies with smoke pouring up.
/// The colour comes from the flare gun's Flare Color.
/// </summary>
[DisallowMultipleComponent]
public class FlareFX : MonoBehaviour
{
    public static bool Enabled = true;

    [Tooltip("Seconds it hangs in the sky after bursting.")]
    public float hangTime = 60f;
    [Tooltip("How fast it sinks while hanging (m/s).")]
    public float sinkSpeed = 0.45f;
    [Tooltip("Light while hanging: how bright, and how far it reaches.")]
    public float skyIntensity = 1600f;
    public float skyRange = 170f;
    [Tooltip("How much brighter the burst flash is than the steady light.")]
    public float flashBoost = 4f;
    [Tooltip("The red light over the whole island while it hangs (it lights everything, like moonlight, coming from the flare).")]
    public float areaIntensity = 0.9f;
    [Tooltip("How far away (m) the area light is still at half strength.")]
    public float areaReach = 300f;

    public Color color = new Color(1f, 0.15f, 0.1f);

    enum Phase { Flying, Hanging, Landed }
    Phase phase;
    float age, phaseAge, smokeDebt, sparkDebt, travelled;
    Vector3 lastPos, drift;
    float flightIntensity = 8f, flightRange = 25f;
    Rigidbody rb;
    FlareProjectile projectile;
    Light lt, areaLight;
    Transform glow;
    Material glowMat;

    static GameObject root;
    static ParticleSystem smoke, sparks;
    static Mesh quad;

    /// <summary>Make <paramref name="flare"/> a signal flare (call once when it's fired).</summary>
    public static FlareFX Attach(GameObject flare, Color color)
    {
        if (!Enabled || flare == null) return null;
        var fx = flare.GetComponent<FlareFX>();
        if (fx == null) fx = flare.AddComponent<FlareFX>();
        fx.color = color;
        return fx;
    }

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        projectile = GetComponent<FlareProjectile>();
        lt = GetComponentInChildren<Light>();
        lastPos = transform.position;
        float angle = Random.value * Mathf.PI * 2f;
        drift = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(0.4f, 0.9f);   // a light wind
        if (projectile != null)
        {
            // Burn long enough to climb, hang and fade out
            projectile.burnTime = Mathf.Max(projectile.burnTime, hangTime + 12f);
            projectile.fadeTime = Mathf.Max(projectile.fadeTime, 4f);
        }
        if (lt != null) { lt.shadows = LightShadows.None; flightRange = lt.range; }
        if (projectile != null) flightIntensity = projectile.intensity;
        Ready();
        MakeGlow();
    }

    void FixedUpdate()
    {
        if (rb == null || rb.isKinematic) return;
        if (phase == Phase.Flying && age > 0.8f && rb.linearVelocity.y < 1.5f) Burst();
        if (phase == Phase.Hanging)
        {
            // Sinks slowly, drifting: the flare's own gravity is off now
            Vector3 want = drift + Vector3.down * sinkSpeed;
            rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, want, 1f - Mathf.Exp(-2.5f * Time.fixedDeltaTime));
        }
    }

    void Burst()
    {
        phase = Phase.Hanging;
        phaseAge = 0f;
        if (projectile != null) projectile.gravityScale = 0f;
        float light = Mathf.Max(ParticleFX.SceneBrightness(), 0.5f);
        var p = new ParticleSystem.EmitParams();
        Vector3 at = transform.position;
        for (int i = 0; i < 70; i++)
        {
            p.position = at;
            p.velocity = Random.onUnitSphere * Random.Range(4f, 11f) + Vector3.up * 1.5f;
            p.startSize = Random.Range(0.06f, 0.14f);
            p.startLifetime = Random.Range(0.8f, 1.8f);
            p.startColor = Color.Lerp(Color.white, Hot(), Random.value * 0.6f);
            sparks.Emit(p, 1);
        }
        for (int i = 0; i < 10; i++)
        {
            p.position = at + Random.insideUnitSphere * 0.6f;
            p.velocity = Random.insideUnitSphere * 1.5f;
            p.startSize = Random.Range(1.6f, 3f);
            p.startLifetime = Random.Range(7f, 11f);
            p.rotation = Random.value * 360f;
            p.startColor = SmokeColor(light, Random.Range(0.4f, 0.6f));
            smoke.Emit(p, 1);
        }
    }

    void OnCollisionEnter(Collision c)
    {
        if (phase == Phase.Flying) { phase = Phase.Landed; phaseAge = 0f; }
        else if (phase == Phase.Hanging) phase = Phase.Landed;            // sank onto something: burns there (keeps lighting the area)
    }

    void Update()
    {
        float dt = Time.deltaTime;
        age += dt;
        phaseAge += dt;
        Vector3 pos = transform.position;
        float moved = (pos - lastPos).magnitude;
        lastPos = pos;
        float left = projectile != null ? projectile.burnTime - age : 99f;
        float dying = projectile != null ? Mathf.Clamp01(left / Mathf.Max(0.1f, projectile.fadeTime)) : 1f;
        float flicker = 0.85f + 0.3f * Mathf.PerlinNoise(age * 11f, 3.1f);
        float light = Mathf.Max(ParticleFX.SceneBrightness(), 0.45f);    // the smoke is lit by the flare itself
        var p = new ParticleSystem.EmitParams();

        // ---- The light
        if (lt != null && projectile != null)
        {
            if (phase == Phase.Hanging)
            {
                float flash = 1f + flashBoost * Mathf.Exp(-phaseAge * 3.5f);   // the burst, settling to a steady burn
                float rise = Mathf.Clamp01(phaseAge * 8f);
                projectile.intensity = Mathf.Lerp(flightIntensity, skyIntensity, rise) * flash;
                lt.range = Mathf.Lerp(flightRange, skyRange, rise);
            }
            else if (phase == Phase.Landed) { lt.range = 30f; projectile.intensity = 30f; }
        }
        AreaLight(dying, flicker);

        // ---- The glow round the core
        if (glow != null)
        {
            Camera cam = Camera.main;
            if (cam != null) glow.rotation = Quaternion.LookRotation(glow.position - cam.transform.position, cam.transform.up);
            float size = phase == Phase.Hanging ? 2.2f + 9f * Mathf.Exp(-phaseAge * 3f) : phase == Phase.Landed ? 0.9f : 0.7f;
            glow.localScale = Vector3.one * size * flicker * Mathf.Lerp(0.2f, 1f, dying) / Mathf.Max(0.001f, transform.lossyScale.x);
        }

        if (dying <= 0.01f) return;

        // ---- Smoke: by distance while flying, steadily while hanging or lying on the ground
        float spacing = 0.22f;
        if (phase == Phase.Flying) smokeDebt += moved / spacing;
        else smokeDebt += dt * (phase == Phase.Hanging ? 9f : 7f) * dying;
        int n = 0;
        while (smokeDebt >= 1f && n++ < 40)
        {
            smokeDebt -= 1f;
            p.position = pos + Random.insideUnitSphere * 0.08f;
            p.velocity = (phase == Phase.Flying ? rb != null ? rb.linearVelocity * 0.04f : Vector3.zero : Vector3.zero)
                       + Random.insideUnitSphere * 0.25f + Vector3.up * (phase == Phase.Landed ? Random.Range(0.8f, 1.5f) : Random.Range(0.1f, 0.4f))
                       + drift * 0.6f;
            p.startSize = phase == Phase.Flying ? Random.Range(0.35f, 0.6f) : Random.Range(0.6f, 1.1f);
            p.startLifetime = phase == Phase.Flying ? Random.Range(6f, 9f) : Random.Range(8f, 12f);
            p.rotation = Random.value * 360f;
            p.startColor = SmokeColor(light, Random.Range(0.45f, 0.7f) * Mathf.Lerp(0.4f, 1f, dying));
            smoke.Emit(p, 1);
        }

        // ---- Sparks: shed behind while climbing, dripping down while hanging, spitting on the ground
        sparkDebt += dt * (phase == Phase.Flying ? 45f : phase == Phase.Hanging ? 14f : 10f) * dying;
        n = 0;
        while (sparkDebt >= 1f && n++ < 20)
        {
            sparkDebt -= 1f;
            p.position = pos;
            Vector3 v = Random.insideUnitSphere * 1.2f;
            if (phase == Phase.Flying && rb != null) v -= rb.linearVelocity.normalized * Random.Range(1f, 3f);
            if (phase == Phase.Landed) v += Vector3.up * Random.Range(1.5f, 3.5f);
            p.velocity = v;
            p.startSize = Random.Range(0.03f, 0.07f);
            p.startLifetime = Random.Range(0.5f, phase == Phase.Hanging ? 1.6f : 1f);
            p.rotation = 0f;
            p.startColor = Color.Lerp(Color.white, Hot(), Random.Range(0.2f, 0.8f));
            sparks.Emit(p, 1);
        }
    }

    Color Hot() => Color.Lerp(color, new Color(1f, 0.75f, 0.4f), 0.35f);

    Color SmokeColor(float light, float alpha)
    {
        // Dense coloured smoke: the flare colour, paled a little, a few puffs darker
        Color c = Color.Lerp(color, Color.white, Random.Range(0.12f, 0.3f)) * Random.Range(0.85f, 1f);
        c.a = alpha;
        return ParticleFX.Lit(c, light);
    }

    void MakeGlow()
    {
        var go = new GameObject("Flare Glow");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = quad;
        var r = go.AddComponent<MeshRenderer>();
        glowMat = new Material(ParticleFX.GetMaterial("FX Flare Glow", ParticleFX.GlowTexture(), 0f));
        ParticleFX.MakeAdditive(glowMat, 6f);
        glowMat.SetColor("_BaseColor", Color.Lerp(color, Color.white, 0.35f) * 6f);
        r.sharedMaterial = glowMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        glow = go.transform;
    }

    // The whole island lit red: a light with no fall-off, shining from the flare onto everything (Stranded Deep style).
    // Point lights fade too fast with distance to light a whole island, so this does the wide lighting and the
    // flare's own point light adds the bright pool right under it.
    void AreaLight(float dying, float flicker)
    {
        bool lighting = phase == Phase.Hanging || (phase == Phase.Landed && areaLight != null);
        if (!lighting) return;
        if (areaLight == null)
        {
            areaLight = new GameObject("Flare Area Light").AddComponent<Light>();
            areaLight.type = LightType.Directional;
            areaLight.shadows = LightShadows.None;
            areaLight.color = Color.Lerp(color, new Color(1f, 0.5f, 0.4f), 0.15f);
            areaLight.intensity = 0f;
        }
        Camera cam = Camera.main;
        Vector3 viewer = cam != null ? cam.transform.position : transform.position + Vector3.down * 30f;
        Vector3 from = transform.position;
        Vector3 dir = viewer - from;
        if (phase == Phase.Landed || dir.y > -2f) dir.y = Mathf.Min(dir.y, -Mathf.Max(8f, new Vector2(dir.x, dir.z).magnitude * 0.6f)); // always from above
        areaLight.transform.rotation = Quaternion.LookRotation(dir.normalized);
        float dist = (viewer - from).magnitude;
        float reach = 1f / (1f + (dist / Mathf.Max(1f, areaReach)) * (dist / Mathf.Max(1f, areaReach)));
        float flash = phase == Phase.Hanging ? 1f + flashBoost * Mathf.Exp(-phaseAge * 3.5f) : 1f;
        float rise = phase == Phase.Hanging ? Mathf.Clamp01(phaseAge * 10f) : 1f;
        float k = phase == Phase.Landed ? 0.5f : 1f;                             // low on the ground it lights less
        float night = 1f - Mathf.InverseLerp(0.15f, 1f, ParticleFX.SceneBrightness());
        k *= Mathf.Lerp(0.3f, 1f, night);                                          // strong at night, a light red tint by day
        areaLight.intensity = areaIntensity * reach * flash * rise * dying * flicker * k;
        areaLight.enabled = areaLight.intensity > 0.005f;
    }

    void OnDestroy()
    {
        if (areaLight != null) Destroy(areaLight.gameObject);
        if (glowMat != null) Destroy(glowMat);
    }

    // ------------------------------------------------------------------ Shared systems

    static void Ready()
    {
        if (root != null) return;
        root = new GameObject("Flare FX");
        quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // Thick smoke: big soft puffs that swell, drift and thin out slowly
        var smokeMat = ParticleFX.GetMaterial("FX Flare Smoke", ParticleFX.PuffAtlas(), 0.6f);
        ParticleFX.SetCameraFade(smokeMat, 0.3f, 1.5f);
        smoke = ParticleFX.NewSystem("Smoke", root.transform, smokeMat, 2500);
        ParticleFX.UseAtlas(smoke, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        CampfireFX.Drag(smoke, 0.9f);
        var sz = smoke.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.5f, 0.3f, 1.6f, 1f, 3.2f);
        var col = smoke.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.04f, 0.35f);
        var rot = smoke.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        var noise = smoke.noise;
        noise.enabled = true;
        noise.strength = 0.35f;
        noise.frequency = 0.25f;
        noise.scrollSpeed = 0.15f;
        noise.damping = true;

        // Sparks: glowing streaks cooling from white to the flare colour
        var sparkMat = ParticleFX.GetMaterial("FX Flare Sparks", ParticleFX.DropTexture(), 0f);
        ParticleFX.MakeAdditive(sparkMat, 4f);
        sparks = ParticleFX.NewSystem("Sparks", root.transform, sparkMat, 800);
        var main = sparks.main;
        main.gravityModifier = 0.5f;
        var r = sparks.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f;
        r.lengthScale = 1.5f;
        col = sparks.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0f, 0.5f, 1f, 1f);
        sz = sparks.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 1f, 1f, 0.3f);
        CampfireFX.Drag(sparks, 1.2f);
    }
}
