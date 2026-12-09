using UnityEngine;

/// <summary>
/// The flame on a handheld torch: a compact fire (bright core, orange tongues, a small glow and a thin wisp of smoke)
/// that always burns upwards, however the torch is held. The particles live in the world, so when you walk, run or
/// swing the torch the flame leans back and a trail of sparks is left hanging in the air behind it.
///
/// For a wooden fire torch (the game's "Torch Object" is the battery flashlight, so this is NOT added to that).
/// Add it to the torch, set Flame Offset to the top of the stick, and switch it with "Lit" or Ignite() / Extinguish().
/// It goes out in water by itself (the sea, ponds, puddles), with a hiss of steam.
/// To see it: Tools > Particles > Place Test Torch, press Play, walk up to it and pick it up (F).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(10000)] // after the camera has moved the torch in the hand, so the flame never lags behind it
public class TorchFX : MonoBehaviour
{
    [Tooltip("Burning?")]
    public bool lit = true;
    [Tooltip("Size of the flame (1 = a normal torch).")]
    [Range(0.3f, 3f)] public float size = 1f;
    [Tooltip("Where the flame sits, from this object (the top of the torch stick).")]
    public Vector3 flameOffset = new Vector3(0f, 0.6f, 0f);

    [Header("Look")]
    public Color coreColor = new Color(1f, 0.93f, 0.68f);
    public Color flameColor = new Color(1f, 0.55f, 0.16f);
    [Range(0.5f, 4f)] public float flameBrightness = 1.8f;
    public Color sparkColor = new Color(1f, 0.62f, 0.22f);
    [Tooltip("Sparks left behind per metre the torch moves.")]
    [Range(0f, 30f)] public float sparksPerMetre = 7f;
    [Tooltip("Sparks per second while it's standing still.")]
    [Range(0f, 20f)] public float sparksPerSecond = 3f;
    [Range(0f, 1f)] public float smokeAmount = 0.5f;

    [Header("Light (added if the torch has none)")]
    public bool addLight = true;
    [Min(0f)] public float lightIntensity = 2.5f;
    [Min(0f)] public float lightRange = 7f;

    Transform fxRoot;
    ParticleSystem core, tongues, glow, sparks, smoke;
    Material flameMat;
    Light ownLight;
    float level, builtSize = -1f, seed, lightTimer;
    bool wasWet;

    public bool IsBurning => level > 0.01f;

    public void Ignite() { lit = true; }
    public void Extinguish() { lit = false; }

    /// <summary>Water puts the torch out: the flame is gone at once with a hiss of steam.</summary>
    [ContextMenu("Douse With Water (test, in Play mode)")]
    public void Douse()
    {
        if (!Application.isPlaying || fxRoot == null) return;
        if (level > 0.05f) FireSteamFX.Hiss(FlamePosition(), 0.06f * size, 0.8f);
        lit = false;
        level = 0f;
        foreach (var ps in new[] { core, tongues, glow, sparks }) if (ps != null) ps.Clear();
    }

    void Awake()
    {
        seed = Random.value * 100f;
    }

    void Start()
    {
        level = lit && !ParticleFX.InWater(FlamePosition(), out _) ? 1f : 0f;
        Build();
        if (addLight && GetComponentInChildren<Light>() == null)
        {
            var go = new GameObject("Torch Light");
            go.transform.SetParent(fxRoot, false);
            go.transform.localPosition = new Vector3(0f, 0.12f * size, 0f);
            ownLight = go.AddComponent<Light>();
            ownLight.type = LightType.Point;
            ownLight.color = new Color(1f, 0.58f, 0.22f);
        }
    }

    // The flame is not a child of the torch (a torch in the hand is drawn by the hand camera, but the flame and its
    // sparks belong in the world). So it is switched off and removed together with the torch by hand.
    void OnEnable() { if (fxRoot != null) fxRoot.gameObject.SetActive(true); }
    void OnDisable() { if (fxRoot != null) fxRoot.gameObject.SetActive(false); }

    void OnDestroy()
    {
        if (fxRoot != null) Destroy(fxRoot.gameObject);
    }

    void LateUpdate() // after the hand has moved the torch this frame
    {
        if (fxRoot == null) return;
        if (!Mathf.Approximately(builtSize, size)) Build();

        Vector3 pos = FlamePosition();
        bool wet = ParticleFX.InWater(pos, out float waterY);
        if (wet && !wasWet && lit && level > 0.3f)   // dipped in water (sea, pond, puddle...): hiss at the surface
        {
            var surface = new Vector3(pos.x, waterY, pos.z);
            FireSteamFX.Hiss(surface, 0.06f * size, 0.8f);
            ParticleFX.Ripple(surface, 0.5f);
            level = 0f;
            foreach (var ps in new[] { core, tongues, glow, sparks }) ps.Clear();
        }
        wasWet = wet;
        bool burning = lit && !wet;
        level = Mathf.MoveTowards(level, burning ? 1f : 0f, Time.deltaTime / (burning ? 0.5f : 0.15f));

        fxRoot.SetPositionAndRotation(pos, Quaternion.identity); // fire burns upwards whatever way the torch points

        float breathe = 0.85f + 0.3f * Mathf.PerlinNoise(seed, Time.time * 2.2f);
        Rate(core, 22f * level * breathe);
        Rate(tongues, 16f * level * breathe);
        Rate(glow, 3f * level);
        Rate(smoke, 4f * smokeAmount * 2f * level);
        var em = sparks.emission;
        em.rateOverTimeMultiplier = sparksPerSecond * level;
        em.rateOverDistanceMultiplier = sparksPerMetre * level;

        if (flameMat != null && !Mathf.Approximately(flameMat.GetColor("_BaseColor").r, flameBrightness))
            ParticleFX.MakeAdditive(flameMat, flameBrightness);

        lightTimer -= Time.deltaTime;
        if (lightTimer <= 0f)
        {
            lightTimer = 0.5f;
            var main = smoke.main;
            Color c = ParticleFX.Lit(new Color(0.7f, 0.69f, 0.67f), ParticleFX.SceneBrightness());
            main.startColor = c;
        }

        if (ownLight != null)
        {
            float n = Mathf.PerlinNoise(seed + 5f, Time.time * 8f);
            ownLight.enabled = level > 0.01f;
            ownLight.intensity = lightIntensity * level * (0.75f + 0.5f * n);
            ownLight.range = lightRange * size;
        }
    }

    Vector3 FlamePosition()
    {
        return transform.TransformPoint(flameOffset);
    }

    static void Rate(ParticleSystem ps, float rate)
    {
        var e = ps.emission;
        e.rateOverTimeMultiplier = Mathf.Max(0f, rate);
    }

    // ------------------------------------------------------------------ Particle systems

    void Build()
    {
        builtSize = size;
        if (fxRoot != null) Destroy(fxRoot.gameObject);
        fxRoot = new GameObject("Torch FX (" + name + ")").transform;
        fxRoot.SetPositionAndRotation(FlamePosition(), Quaternion.identity);
        float s = size;

        // Flames (the same flame animation as the campfire, smaller and quicker). In first person the flame is
        // right in front of the camera, so it only fades when it is really close.
        flameMat = ParticleFX.GetMaterial("FX Torch Flame", ParticleFX.FlameAtlas(), 0f);
        ParticleFX.MakeAdditive(flameMat, flameBrightness);
        ParticleFX.SetCameraFade(flameMat, 0.05f, 0.15f);
        flameMat.renderQueue = 3010;

        tongues = Looping("Flame Tongues", flameMat, 60);
        var main = tongues.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f * s, 0.75f * s);
        main.startSize = new ParticleSystem.MinMaxCurve(0.15f * s, 0.24f * s);
        main.startRotation = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
        main.startColor = new ParticleSystem.MinMaxGradient(flameColor, Color.Lerp(flameColor, coreColor, 0.35f));
        CampfireFX.Shape(tongues, ParticleSystemShapeType.Cone, 0.05f * s, 0f, 5f);
        CampfireFX.Flipbook(tongues);
        var col = tongues.colorOverLifetime;
        col.enabled = true;
        col.color = CampfireFX.Fade(new Color(1f, 0.85f, 0.55f), Color.white, new Color(0.85f, 0.35f, 0.12f), 0.08f, 0.5f);
        var sz = tongues.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.6f, 0.25f, 1f, 1f, 0.6f);
        var noise = tongues.noise;
        noise.enabled = true;
        noise.strength = 0.12f * s;
        noise.frequency = 3f / s;
        noise.scrollSpeed = 1.4f;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Low;

        core = Looping("Flame Core", flameMat, 60);
        main = core.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f * s, 0.55f * s);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f * s, 0.16f * s);
        main.startRotation = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
        main.startColor = new ParticleSystem.MinMaxGradient(coreColor, Color.Lerp(coreColor, Color.white, 0.5f));
        CampfireFX.Shape(core, ParticleSystemShapeType.Cone, 0.025f * s, 0f, 3f);
        CampfireFX.Flipbook(core);
        col = core.colorOverLifetime;
        col.enabled = true;
        col.color = CampfireFX.Fade(Color.white, new Color(1f, 0.9f, 0.6f), new Color(1f, 0.55f, 0.18f), 0.06f, 0.5f);
        sz = core.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.65f, 0.2f, 1f, 1f, 0.5f);

        // Small warm glow around the flame
        var glowMat = ParticleFX.GetMaterial("FX Torch Glow", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(glowMat, 1.1f);
        ParticleFX.SetCameraFade(glowMat, 0.08f, 0.25f);
        glowMat.renderQueue = 3005;
        glow = Looping("Glow", glowMat, 8);
        main = glow.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local; // stays on the torch head
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.2f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.38f * s, 0.5f * s);
        main.startColor = new Color(1f, 0.45f, 0.14f, 0.32f);
        CampfireFX.Shape(glow, ParticleSystemShapeType.Cone, 0.01f, 0.05f * s);
        col = glow.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0.35f, 0.65f);

        // Trail sparks: left behind in the air as the torch moves, drifting up and cooling
        var sparkMat = ParticleFX.GetMaterial("FX Ember", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(sparkMat, 2.2f);
        ParticleFX.SetCameraFade(sparkMat, 0.05f, 0.2f);
        sparks = Looping("Trail Sparks", sparkMat, 120);
        main = sparks.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f * s, 0.7f * s);
        main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.022f);
        main.startColor = new ParticleSystem.MinMaxGradient(sparkColor, new Color(1f, 0.88f, 0.55f));
        main.gravityModifier = -0.03f;
        CampfireFX.Shape(sparks, ParticleSystemShapeType.Cone, 0.05f * s, 0.04f * s, 30f);
        col = sparks.colorOverLifetime;
        col.enabled = true;
        col.color = CampfireFX.EmberFade();
        sz = sparks.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 1f, 0.7f, 0.8f, 1f, 0.2f);
        noise = sparks.noise;
        noise.enabled = true;
        noise.strength = 0.6f;
        noise.frequency = 1.2f;
        noise.scrollSpeed = 0.8f;
        noise.quality = ParticleSystemNoiseQuality.Low;
        CampfireFX.Drag(sparks, 1.5f);
        var inherit = sparks.inheritVelocity; // a little of the swing carries into them
        inherit.enabled = true;
        inherit.mode = ParticleSystemInheritVelocityMode.Initial;
        inherit.curve = 0.15f;
        var r = sparks.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f;
        r.lengthScale = 1.3f;

        // A thin wisp of smoke above the flame
        var smokeMat = ParticleFX.GetMaterial("FX Torch Smoke", ParticleFX.PuffAtlas(), 0.3f);
        ParticleFX.SetCameraFade(smokeMat, 0.4f, 1.2f);
        smokeMat.renderQueue = 3000;
        smoke = Looping("Smoke", smokeMat, 40);
        main = smoke.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 2.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f * s, 0.7f * s);
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f * s, 0.2f * s);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        CampfireFX.Shape(smoke, ParticleSystemShapeType.Cone, 0.03f * s, 0.2f * s, 5f);
        ParticleFX.UseAtlas(smoke, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        col = smoke.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.18f, 0.15f), new GradientAlphaKey(0.08f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        sz = smoke.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.6f, 1f, 3.2f);
        var rot = smoke.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        CampfireFX.Drag(smoke, 0.8f);

        foreach (var ps in new[] { tongues, core, glow, sparks, smoke }) ps.Play();
    }

    ParticleSystem Looping(string name, Material mat, int max)
    {
        var ps = ParticleFX.NewSystem(name, fxRoot, mat, max);
        var e = ps.emission;
        e.enabled = true;
        var main = ps.main;
        main.loop = true;
        return ps;
    }
}
