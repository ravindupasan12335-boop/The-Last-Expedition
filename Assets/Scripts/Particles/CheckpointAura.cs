using UnityEngine;

/// <summary>
/// A calm aura on a shelter, bed or checkpoint that is the active save / respawn spot: soft warm motes of light
/// drifting slowly up around it, twinkling, and a faint warm glow that breathes (you see it best at dusk and
/// night). Only ONE spot is active at a time: making a spot active quietly turns the old one off.
/// Becoming active gives a small welcoming rise of motes and a soft swell of light.
///
/// Setting up: add this component to a shelter / bed / checkpoint (or Tools > Particles > Add Checkpoint Aura To
/// Selected). It fits itself to the object's size and sits on the ground under it.
/// For the save / respawn code (doesn't exist yet), one line when the player sleeps or saves there:
///   CheckpointAura.MakeActive(bedOrShelterGameObject);     // adds the aura if it isn't there
/// To see it: Play mode, Tools > Particles > Place Test Checkpoint.
/// </summary>
[DisallowMultipleComponent]
public class CheckpointAura : MonoBehaviour
{
    public static bool Enabled = true;

    [Tooltip("Start as the active spot (only one can be).")]
    public bool startActive = true;
    [Tooltip("Mote colour.")]
    public Color color = new Color(1f, 0.88f, 0.6f);
    [Tooltip("How many motes (1 = normal).")]
    [Range(0.2f, 3f)] public float amount = 1f;
    [Tooltip("Radius of the aura (metres). 0 = fit to the object.")]
    [Min(0f)] public float radius = 0f;
    [Tooltip("A soft warm light that breathes (seen at night).")]
    public bool glowLight = true;

    /// <summary>The spot that is the active save / respawn spot right now (null if none).</summary>
    public static CheckpointAura Active { get; private set; }

    bool active;
    float debt, activatedAt = -99f, fitRadius = 1f, nextFit;
    Vector3 ground;
    Light glow;

    static GameObject root;
    static ParticleSystem motes;

    /// <summary>Make <paramref name="spot"/> the active save / respawn spot (adds the aura if needed).</summary>
    public static CheckpointAura MakeActive(GameObject spot)
    {
        if (spot == null) return null;
        var a = spot.GetComponent<CheckpointAura>();
        if (a == null) { a = spot.AddComponent<CheckpointAura>(); a.startActive = false; }
        a.SetActive(true);
        return a;
    }

    /// <summary>Turn this spot's aura on (and the previous active one off) or off.</summary>
    public void SetActive(bool on)
    {
        if (on)
        {
            if (Active != null && Active != this) Active.SetActive(false);
            Active = this;
            if (!active) activatedAt = Time.time;
            active = true;
            Fit();
            Welcome();
        }
        else
        {
            active = false;
            if (Active == this) Active = null;
        }
    }

    public bool IsActive => active;

    void Start()
    {
        Fit();
        if (startActive && Active == null) SetActive(true);
    }

    void OnDisable()
    {
        if (Active == this) Active = null;
        active = false;
        if (glow != null) glow.enabled = false;
    }

    void OnDestroy()
    {
        if (glow != null) Destroy(glow.gameObject);
    }

    void Update()
    {
        if (!Enabled) return;
        if (Time.time >= nextFit) { Fit(); nextFit = Time.time + 3f; }
        UpdateLight();
        if (!active) return;
        Camera cam = Camera.main;
        if (cam != null && (cam.transform.position - ground).sqrMagnitude > 90f * 90f) return;   // far away: nothing to see
        Ready();

        debt += Time.deltaTime * 6f * amount * Mathf.Clamp(fitRadius, 0.6f, 2.5f);
        var p = new ParticleSystem.EmitParams();
        int n = 0;
        while (debt >= 1f && n++ < 20)
        {
            debt -= 1f;
            Vector2 d = Random.insideUnitCircle * fitRadius;
            p.position = ground + new Vector3(d.x, Random.Range(0.05f, 0.9f), d.y);
            p.velocity = new Vector3(Random.Range(-0.03f, 0.03f), Random.Range(0.08f, 0.2f), Random.Range(-0.03f, 0.03f));
            p.startSize = Random.Range(0.025f, 0.055f);
            p.startLifetime = Random.Range(4f, 6.5f);
            Color c = Color.Lerp(color, Color.white, Random.Range(0f, 0.3f));
            c.a = Random.Range(0.5f, 0.9f);
            p.startColor = c;
            motes.Emit(p, 1);
        }
    }

    // A small rise of motes when it becomes the active spot
    void Welcome()
    {
        if (!Enabled || !Application.isPlaying) return;
        Ready();
        var p = new ParticleSystem.EmitParams();
        int n = Mathf.RoundToInt(36 * amount);
        for (int i = 0; i < n; i++)
        {
            float ang = i / (float)n * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            p.position = ground + dir * fitRadius * Random.Range(0.6f, 1f) + Vector3.up * Random.Range(0.05f, 0.3f);
            p.velocity = -dir * Random.Range(0.05f, 0.15f) + Vector3.up * Random.Range(0.35f, 0.7f);   // rising, drawn in a little
            p.startSize = Random.Range(0.035f, 0.07f);
            p.startLifetime = Random.Range(2.5f, 4f);
            Color c = Color.Lerp(color, Color.white, Random.Range(0.1f, 0.4f));
            c.a = 1f;
            p.startColor = c;
            motes.Emit(p, 1);
        }
    }

    void UpdateLight()
    {
        if (!glowLight) { if (glow != null) glow.enabled = false; return; }
        if (glow == null)
        {
            if (!active) return;
            glow = new GameObject("Checkpoint Glow").AddComponent<Light>();
            glow.type = LightType.Point;
            glow.shadows = LightShadows.None;
            glow.intensity = 0f;
        }
        glow.transform.position = ground + Vector3.up * 0.8f;
        glow.color = color;
        glow.range = Mathf.Max(3f, fitRadius * 3f);
        float t = Time.time;
        float breathe = 0.8f + 0.2f * Mathf.Sin(t * 1.2f);
        float swell = 1f + 2f * Mathf.Exp(-(t - activatedAt) * 1.5f);         // the welcome
        float target = active ? 0.9f * breathe * swell : 0f;
        glow.intensity = Mathf.MoveTowards(glow.intensity, target, Time.deltaTime * 2f);
        glow.enabled = glow.intensity > 0.01f;
    }

    void Fit()
    {
        bool any = false;
        Bounds b = new Bounds(transform.position, Vector3.one);
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || !r.enabled) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        fitRadius = radius > 0f ? radius : Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z) * 0.9f, 0.6f, 4f);
        ground = new Vector3(b.center.x, b.min.y, b.center.z);
        // Sit on the ground under it: the highest surface below its bottom (that isn't part of it)
        float bestY = float.MinValue;
        foreach (var h in Physics.RaycastAll(b.center + Vector3.up * 0.5f, Vector3.down, b.size.y + 6f, ~(1 << 2), QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(transform)) continue;
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue;
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            if (h.point.y > b.min.y + 0.3f || h.point.y < b.min.y - 3f || h.point.y <= bestY) continue;
            bestY = h.point.y;
            ground = h.point;
        }
    }

    static void Ready()
    {
        if (root != null) return;
        root = new GameObject("Checkpoint Aura FX");
        var m = ParticleFX.GetMaterial("FX Checkpoint Motes", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(m, 2f);
        ParticleFX.SetCameraFade(m, 0.1f, 0.4f);
        motes = ParticleFX.NewSystem("Motes", root.transform, m, 400);
        var col = motes.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.55f, 0.45f),
                          new GradientAlphaKey(1f, 0.65f), new GradientAlphaKey(0f, 1f) });           // a slow twinkle
        col.color = g;
        var sz = motes.sizeOverLifetime;
        sz.enabled = true;
        sz.size = ParticleFX.Curve(0f, 0.6f, 0.3f, 1f, 1f, 0.5f);
        CampfireFX.Drag(motes, 0.6f);
        var noise = motes.noise;
        noise.enabled = true;
        noise.strength = 0.12f;
        noise.frequency = 0.5f;
        noise.scrollSpeed = 0.2f;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Medium;
    }
}
