using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A box where the fog gets thicker (swamp, valley, cave mouth...). While the camera is inside, the scene fog
/// blends to this area's colour and density (soft at the edges), on top of the weather's distance fog.
/// Optional "Mist": slow, soft clouds drifting near the ground, visible from outside too.
/// Add one with Tools > The Last Expedition > Fog > Add Fog Area. Drag the box handles in the Scene view.
/// </summary>
[ExecuteAlways]
public class FogArea : MonoBehaviour
{
    public enum Mode { Replace, AddToWeatherFog }
    public enum TimeOfDay { Always, DayOnly, NightOnly }

    [Header("Area")]
    [Tooltip("Size of the box (metres).")]
    public Vector3 size = new Vector3(60f, 20f, 60f);
    [Tooltip("Soft border: the fog fades in over this many metres after entering.")]
    [Min(0.1f)] public float edgeFade = 12f;
    [Tooltip("When areas overlap, the higher one wins.")]
    public int priority;
    public TimeOfDay when = TimeOfDay.Always;

    [Header("Fog inside")]
    public Mode mode = Mode.Replace;
    [Tooltip("Fog thickness inside (0.01 light haze ... 0.05 thick ... 0.1 can't see).")]
    [Range(0f, 0.15f)] public float density = 0.035f;
    public Color dayColor = new Color(0.62f, 0.66f, 0.64f);
    public Color nightColor = new Color(0.05f, 0.06f, 0.07f);
    [Tooltip("Seconds to blend when entering / leaving.")]
    [Range(0f, 10f)] public float blendTime = 2f;

    [Header("Mist (visible clouds near the ground)")]
    public bool mist = true;
    public Color mistColor = new Color(0.85f, 0.88f, 0.86f, 0.22f);
    [Tooltip("How high the mist reaches above the bottom of the box (metres).")]
    [Range(0.5f, 20f)] public float mistHeight = 3f;
    [Range(0f, 1f)] public float mistAmount = 0.5f;
    [Tooltip("Size of one mist cloud (metres).")]
    [Range(2f, 30f)] public float mistCloudSize = 9f;
    [Range(0f, 3f)] public float mistDrift = 0.4f;

    // ------------------------------------------------------------------ shape

    /// <summary>0 outside, rising to 1 once edgeFade metres inside.</summary>
    public float Weight(Vector3 p)
    {
        Vector3 l = Quaternion.Inverse(transform.rotation) * (p - transform.position);
        Vector3 h = size * 0.5f;
        float dx = h.x - Mathf.Abs(l.x), dy = h.y - Mathf.Abs(l.y), dz = h.z - Mathf.Abs(l.z);
        float inside = Mathf.Min(dx, Mathf.Min(dy, dz));
        if (inside <= 0f) return 0f;
        float w = Mathf.Clamp01(inside / Mathf.Max(edgeFade, 0.01f));
        return w * w * (3f - 2f * w);
    }

    public bool ActiveNow(float day)
    {
        switch (when)
        {
            case TimeOfDay.DayOnly: return day > 0.35f;
            case TimeOfDay.NightOnly: return day < 0.65f;
            default: return true;
        }
    }

    public Color ColorAt(float day) => Color.Lerp(nightColor, dayColor, day);

    // ------------------------------------------------------------------ registry

    static readonly List<FogArea> all = new List<FogArea>();
    public static IReadOnlyList<FogArea> All => all;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all.Clear();

    void OnEnable()
    {
        if (!all.Contains(this)) all.Add(this);
        if (Application.isPlaying) FogAreaBlender.Ensure();
    }

    void OnDisable() => all.Remove(this);

    // ------------------------------------------------------------------ mist

    ParticleSystem mistPs;
    ParticleSystemRenderer mistRenderer;
    MaterialPropertyBlock block;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    void Update()
    {
        if (mistPs == null) { mistPs = GetComponentInChildren<ParticleSystem>(); if (mistPs) mistRenderer = mistPs.GetComponent<ParticleSystemRenderer>(); }
        if (mistRenderer == null) return;
        // Mist is unlit: darken it at night so it doesn't glow.
        float day = FogAreaBlender.DayFactor();
        float light = Mathf.Lerp(0.12f, 1f, day);
        if (block == null) block = new MaterialPropertyBlock();
        mistRenderer.GetPropertyBlock(block);
        block.SetColor(BaseColorId, new Color(light, light, light, ActiveNow(day) ? 1f : 0f));
        mistRenderer.SetPropertyBlock(block);
    }

    void OnDrawGizmos()
    {
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.color = new Color(0.75f, 0.85f, 0.95f, 0.8f);
        Gizmos.DrawWireCube(Vector3.zero, size);
        Gizmos.color = new Color(0.75f, 0.85f, 0.95f, 0.05f);
        Gizmos.DrawCube(Vector3.zero, size);
        Vector3 inner = new Vector3(Mathf.Max(0, size.x - edgeFade * 2), Mathf.Max(0, size.y - edgeFade * 2), Mathf.Max(0, size.z - edgeFade * 2));
        Gizmos.color = new Color(0.75f, 0.85f, 0.95f, 0.25f);
        Gizmos.DrawWireCube(Vector3.zero, inner);
        Gizmos.matrix = Matrix4x4.identity;
    }
}

/// <summary>
/// Runs after the weather (which writes the distance fog each frame) and blends the scene fog toward the
/// fog areas the camera is in. Overlapping areas of the same priority mix by how deep you are in each,
/// so walking from one box into an overlapping one cross-fades smoothly. A higher priority area is laid
/// on top of lower ones (still soft at its edge). Made automatically while playing.
/// </summary>
[DefaultExecutionOrder(1000)]
public class FogAreaBlender : MonoBehaviour
{
    static FogAreaBlender inst;
    readonly Dictionary<FogArea, float> smooth = new Dictionary<FogArea, float>(); // per-area weight, eased over blendTime
    readonly List<FogArea> order = new List<FogArea>();
    readonly List<FogArea> dead = new List<FogArea>();
    float baseDensity; Color baseColor; FogMode baseMode; bool baseFog;
    float wroteDensity = -1f; Color wroteColor;
    static DynamicSkyController sky;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { inst = null; sky = null; }

    public static void Ensure()
    {
        if (inst != null) return;
        var go = new GameObject("Fog Area Blender") { hideFlags = HideFlags.HideInHierarchy };
        inst = go.AddComponent<FogAreaBlender>();
    }

    public static float DayFactor()
    {
        if (sky == null) sky = FindAnyObjectByType<DynamicSkyController>();
        if (sky != null && sky.isActiveAndEnabled) return sky.DayFactor;
        var sun = RenderSettings.sun;
        return sun == null ? 1f : Mathf.Clamp01(-sun.transform.forward.y * 4f + 0.5f);
    }

    void LateUpdate()
    {
        // Base = whatever the weather (or the scene) set this frame; if nobody rewrote it, keep the last base.
        if (wroteDensity < 0f || !Mathf.Approximately(RenderSettings.fogDensity, wroteDensity) || RenderSettings.fogColor != wroteColor)
        {
            baseDensity = RenderSettings.fogDensity;
            baseColor = RenderSettings.fogColor;
            baseMode = RenderSettings.fogMode;
            baseFog = RenderSettings.fog;
        }

        Camera cam = Camera.main;
        float day = DayFactor();
        Vector3 p = cam != null ? cam.transform.position : Vector3.zero;

        // Ease every area's weight toward how deep the camera is inside it.
        foreach (FogArea a in FogArea.All)
            if (a != null && !smooth.ContainsKey(a)) smooth[a] = 0f;
        order.Clear(); dead.Clear();
        foreach (FogArea a in smooth.Keys) order.Add(a);
        foreach (FogArea a in order)
        {
            if (a == null) { dead.Add(a); continue; }
            float target = cam != null && a.isActiveAndEnabled && a.ActiveNow(day) ? a.Weight(p) : 0f;
            float w = Mathf.MoveTowards(smooth[a], target, Time.deltaTime / Mathf.Max(a.blendTime, 0.01f));
            if (w <= 0f && target <= 0f) dead.Add(a); else smooth[a] = w;
        }
        foreach (FogArea a in dead) smooth.Remove(a);
        order.RemoveAll(a => a == null || !smooth.ContainsKey(a));

        if (order.Count == 0)
        {
            if (wroteDensity >= 0f)
            {
                RenderSettings.fogDensity = baseDensity;
                RenderSettings.fogColor = baseColor;
                RenderSettings.fogMode = baseMode;
                RenderSettings.fog = baseFog;
                wroteDensity = -1f;
            }
            return;
        }

        // Lowest priority first; each priority group is a weighted mix laid over what is below it.
        order.Sort((x, y) => x.priority.CompareTo(y.priority));
        float from = baseFog ? baseDensity : 0f;
        float density = from;
        Color color = baseColor;
        int i = 0;
        while (i < order.Count)
        {
            int prio = order[i].priority;
            float sumW = 0f, sumD = 0f, clear = 1f;
            Color sumC = Color.clear;
            for (; i < order.Count && order[i].priority == prio; i++)
            {
                FogArea a = order[i];
                float w = smooth[a];
                float d = a.mode == FogArea.Mode.Replace ? a.density : from + a.density;
                sumW += w; sumD += w * d; sumC += w * a.ColorAt(day);
                clear *= 1f - w;
            }
            if (sumW <= 0f) continue;
            float groupW = 1f - clear;
            density = Mathf.Lerp(density, sumD / sumW, groupW);
            color = Color.Lerp(color, sumC / sumW, groupW);
        }

        RenderSettings.fog = true;
        if (!baseFog) RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = density;
        RenderSettings.fogColor = color;
        wroteDensity = RenderSettings.fogDensity;
        wroteColor = RenderSettings.fogColor;
    }
}
