using UnityEngine;

/// <summary>
/// Toxic haze around this object: slow-rising green smoke and faint glowing spores.
/// Put it on a poisonous plant (it fits itself to the plant) or leave it to PoisonFX for the player.
/// </summary>
[DisallowMultipleComponent]
public class PoisonHaze : MonoBehaviour
{
    [Tooltip("Use this colour instead (alpha > 0 to use it).")]
    public Color customColor = new Color(0f, 0f, 0f, 0f);
    [Tooltip("How much haze (1 = normal).")]
    [Range(0.1f, 3f)] public float intensity = 1f;
    [Tooltip("Size of the hazy area. 0 = fit to the object's size.")]
    [Min(0f)] public float radius = 0f;
    [Tooltip("Leave off: PoisonFX sets this for the player.")]
    public bool onPlayer;

    float until = float.PositiveInfinity;   // plants: forever
    float wispDebt, sporeDebt, viewDebt;
    Bounds area;
    float nextFit;

    public bool IsRunning => enabled && Time.time < until + 2f;

    /// <summary>Haze for <paramref name="seconds"/> from now (longer if it was already going for longer).</summary>
    public void RunFor(float seconds)
    {
        float end = Time.time + seconds;
        until = seconds < 0.05f ? Time.time : (Time.time < until && until != float.PositiveInfinity ? Mathf.Max(until, end) : end);
        enabled = true;
    }

    void Awake()
    {
        if (onPlayer || GetComponent<Cube_Player_Movement>() != null) { onPlayer = true; until = 0f; }
    }

    void OnDisable() { if (onPlayer) PoisonBorder.Show(0f); }

    void Update()
    {
        if (!PoisonFX.Enabled || !PoisonFX.Ready()) return;
        float fade = until == float.PositiveInfinity ? 1f : Mathf.Clamp01((until + 2f - Time.time) / 3f);  // eases off over the end
        if (onPlayer) PoisonBorder.Show(fade * Mathf.Min(1f, intensity));   // the green painted edge of the screen
        if (fade <= 0f) { if (onPlayer) enabled = false; return; }
        if (Time.time >= nextFit) { Fit(); nextFit = Time.time + (onPlayer ? 0.1f : 2f); }

        float dt = Time.deltaTime;
        float k = intensity * fade;
        float sizeK = onPlayer ? 1f : Mathf.Clamp(area.extents.x + area.extents.z, 0.4f, 3f);
        Color c = customColor.a > 0f ? customColor : PoisonFX.Green;
        float light = ParticleFX.SceneBrightness();

        wispDebt += dt * k * (onPlayer ? 8f : 4.5f) * sizeK;
        sporeDebt += dt * k * (onPlayer ? 6f : 4f) * sizeK;
        if (onPlayer) viewDebt += dt * k * 1.6f;

        var p = new ParticleSystem.EmitParams();
        while (wispDebt >= 1f)
        {
            wispDebt -= 1f;
            p.position = InArea(0.3f);
            p.velocity = new Vector3(Random.Range(-0.05f, 0.05f), Random.Range(0.1f, 0.28f), Random.Range(-0.05f, 0.05f));
            p.startSize = Random.Range(0.2f, 0.45f) * (onPlayer ? 1f : Mathf.Sqrt(sizeK));
            p.startLifetime = Random.Range(2.5f, 4f);
            p.rotation = Random.value * 360f;
            Color w = Color.Lerp(c, new Color(0.5f, 0.5f, 0.45f), 0.25f);
            w.a = Random.Range(0.12f, 0.22f);
            p.startColor = ParticleFX.Lit(w, Mathf.Max(light, 0.5f));
            PoisonFX.wisps.Emit(p, 1);
        }
        while (sporeDebt >= 1f)
        {
            sporeDebt -= 1f;
            p.position = InArea(0.6f);
            p.velocity = new Vector3(0f, Random.Range(0.08f, 0.25f), 0f);
            p.startSize = Random.Range(0.012f, 0.03f);
            p.startLifetime = Random.Range(2f, 3.5f);
            p.rotation = 0f;
            Color s = Color.Lerp(c, Color.white, 0.2f);
            s.a = Random.Range(0.5f, 0.9f);
            p.startColor = s;
            PoisonFX.spores.Emit(p, 1);
        }
        // On the player: a few faint wisps drift up through the bottom of the view
        Camera cam = onPlayer ? Camera.main : null;
        while (viewDebt >= 1f)
        {
            viewDebt -= 1f;
            if (cam == null) break;
            Transform t = cam.transform;
            p.position = t.position + t.forward * Random.Range(0.7f, 1.1f) + t.right * Random.Range(-0.6f, 0.6f) - Vector3.up * Random.Range(0.45f, 0.7f);
            p.velocity = new Vector3(0f, Random.Range(0.15f, 0.25f), 0f);
            p.startSize = Random.Range(0.25f, 0.45f);
            p.startLifetime = Random.Range(2.5f, 3.5f);
            p.rotation = Random.value * 360f;
            Color w = c;
            w.a = Random.Range(0.07f, 0.12f);
            p.startColor = ParticleFX.Lit(w, Mathf.Max(light, 0.5f));
            PoisonFX.wisps.Emit(p, 1);
        }
    }

    // A random spot in the hazy area; low = how much it favours the bottom (the smoke comes up from below)
    Vector3 InArea(float low)
    {
        Vector2 d = Random.insideUnitCircle;
        float h = Mathf.Pow(Random.value, 1f + low * 2f);
        return new Vector3(area.center.x + d.x * area.extents.x, area.min.y + h * area.size.y, area.center.z + d.y * area.extents.z);
    }

    void Fit()
    {
        if (onPlayer)
        {
            // Around the player's body, from the feet up to about the chest
            var col = GetComponentInChildren<Collider>();
            Bounds b = col != null ? col.bounds : new Bounds(transform.position + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.6f));
            area = new Bounds(new Vector3(b.center.x, b.min.y + b.size.y * 0.4f, b.center.z), new Vector3(0.9f, b.size.y * 0.8f, 0.9f));
            return;
        }
        bool any = false;
        Bounds r = new Bounds(transform.position, Vector3.one);
        foreach (var rend in GetComponentsInChildren<Renderer>())
        {
            if (rend is ParticleSystemRenderer || !rend.enabled) continue;
            if (!any) { r = rend.bounds; any = true; } else r.Encapsulate(rend.bounds);
        }
        if (radius > 0f) r = new Bounds(r.center, new Vector3(radius * 2f, Mathf.Max(r.size.y, radius), radius * 2f));
        // The haze hangs from the ground up to a bit above the plant
        r.size = new Vector3(Mathf.Max(0.4f, r.size.x * 0.9f), Mathf.Max(0.5f, r.size.y * 1.15f), Mathf.Max(0.4f, r.size.z * 0.9f));
        area = r;
    }
}
