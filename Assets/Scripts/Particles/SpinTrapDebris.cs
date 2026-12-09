using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Spinning spike traps that grind on the floor throw bits of it: chips and grit flung out the way the spikes are
/// turning, with a low cloud of dust, all in the colour of the floor under the trap. More while it also travels.
///
/// Only traps whose SPINNING part touches the ground. A trap that rolls on caps (the spiked log's end caps take the
/// ground, the spikes turn above it) throws nothing. It checks this by itself every half second, so a trap that rides
/// over a gap or a step stops and starts by itself. Hidden traps throw nothing until they come out and start working.
/// Nothing to set up. Status: Tools > Particles > Spin Trap Debris Status.
/// </summary>
public class SpinTrapDebris : MonoBehaviour
{
    public static bool Enabled = true;

    const float TouchGap = 0.2f;        // the spinning part this close to the ground = grinding on it
    const float Range = 45f;            // only traps this close to the camera
    const int Ground = ~(1 << 2 | 1 << 4);

    static SpinTrapDebris instance;
    static bool hooked;
    static GroundSurface.Rule[] rules;

    ParticleSystem chips, grit, dust;
    readonly GroundSurface.Sample sample = new GroundSurface.Sample();
    readonly RaycastHit[] hits = new RaycastHit[16];

    class Trap
    {
        public TempleSpinningTrap trap;
        public Renderer[] spinParts, otherParts;
        public bool grinding;
        public string why = "not checked yet";
        public float groundY, nextCheck, budget;
        public Color colour = new Color(0.5f, 0.45f, 0.38f);
        public Vector3 lastPos;
    }
    readonly List<Trap> traps = new List<Trap>();
    float nextFind;

    /// <summary>For the status menu.</summary>
    public static string Status()
    {
        if (instance == null) return "not running";
        if (instance.traps.Count == 0) return "no spinning traps in the scene";
        int grinding = 0;
        var sb = new System.Text.StringBuilder();
        foreach (var t in instance.traps)
        {
            if (t.trap == null) continue;
            if (t.grinding) grinding++;
            sb.Append("\n  ").Append(t.trap.name).Append(": ").Append(t.why);
        }
        return instance.traps.Count + " spinning traps, " + grinding + " grinding the ground now (only checked within " + Range + " m of you):" + sb;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) { Ensure(); if (instance != null) instance.nextFind = 0f; } };
    }

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("Spin Trap Debris");
        instance = go.AddComponent<SpinTrapDebris>();
        instance.Build();
    }

    void Build()
    {
        if (rules == null) rules = GroundSurface.DefaultRules;
        Material chunk = ParticleFX.GetMaterial("FX Spin Trap Chips", ParticleFX.ChunkAtlas(), 0f);
        chips = Flying("Spin Trap Chips", chunk, 500, 0.3f);
        grit = Flying("Spin Trap Grit", chunk, 900, 0.15f);

        Material puff = ParticleFX.GetMaterial("FX Spin Trap Dust", ParticleFX.PuffAtlas(), 0.5f);
        dust = ParticleFX.NewSystem("Spin Trap Dust", transform, puff, 300);
        ParticleFX.UseAtlas(dust, ParticleFX.PuffCols, ParticleFX.PuffRows, -1);
        var dm = dust.main;
        dm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var dc = dust.colorOverLifetime;
        dc.enabled = true;
        dc.color = ParticleFX.AlphaFade(0.1f, 0.35f);
        var ds = dust.sizeOverLifetime;
        ds.enabled = true;
        ds.size = ParticleFX.Curve(0f, 0.35f, 0.4f, 0.85f, 1f, 1.2f);
        var dl = dust.limitVelocityOverLifetime;
        dl.enabled = true;
        dl.limit = 0.3f;
        dl.dampen = 0.12f;
        dust.Play();
    }

    ParticleSystem Flying(string name, Material mat, int max, float bounce)
    {
        var ps = ParticleFX.NewSystem(name, transform, mat, max);
        ParticleFX.UseAtlas(ps, ParticleFX.ChunkCols, ParticleFX.ChunkRows, -1);
        var main = ps.main;
        main.gravityModifier = 1f;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-10f, 10f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = ParticleFX.AlphaFade(0f, 0.75f, 1f, 1f);
        var c = ps.collision;
        c.enabled = true;
        c.type = ParticleSystemCollisionType.World;
        c.mode = ParticleSystemCollisionMode.Collision3D;
        c.quality = ParticleSystemCollisionQuality.Medium;
        c.collidesWith = Ground;
        c.enableDynamicColliders = false;   // not the trap itself
        c.bounce = bounce;
        c.dampen = 0.5f;
        c.radiusScale = 0.5f;
        ps.Play();
        return ps;
    }

    void Find()
    {
        traps.Clear();
        foreach (var t in FindObjectsByType<TempleSpinningTrap>(FindObjectsSortMode.None))
        {
            if (t.spinner == null) continue;
            var spin = new List<Renderer>();
            var other = new List<Renderer>();
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                (r.transform.IsChildOf(t.spinner) ? spin : other).Add(r);
            }
            if (spin.Count > 0) traps.Add(new Trap { trap = t, spinParts = spin.ToArray(), otherParts = other.ToArray() });
        }
    }

    void Update()
    {
        if (Time.time >= nextFind)
        {
            nextFind = Time.time + 10f;
            Find();
        }
        if (!Enabled) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        foreach (var t in traps)
        {
            if (t.trap == null || !t.trap.isActiveAndEnabled) { if (t.trap != null) { t.grinding = false; t.why = "turned off"; } continue; }
            Vector3 at = t.trap.spinner.position;
            if ((at - eye).sqrMagnitude > Range * Range) { t.grinding = false; t.why = "too far away to bother"; continue; }
            if (!t.trap.IsRunning || Mathf.Abs(t.trap.spinSpeed) < 1f) { t.grinding = false; t.why = "not spinning (hidden or stopped)"; continue; }
            if (Time.time >= t.nextCheck)
            {
                t.nextCheck = Time.time + 0.5f;
                Check(t);
            }
            Vector3 moved = (at - t.lastPos) / dt;
            t.lastPos = at;
            if (moved.sqrMagnitude > 400f) moved = Vector3.zero;
            if (t.grinding) Grind(t, moved, dt);
        }
    }

    static bool Bounds(Renderer[] parts, out Bounds b)
    {
        b = default;
        bool any = false;
        foreach (var r in parts)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any;
    }

    // Does the spinning part itself rub on the ground (and not ride on caps)?
    void Check(Trap t)
    {
        t.grinding = false;
        if (!Bounds(t.spinParts, out Bounds spin)) { t.why = "spinning part hidden"; return; }
        float spinBottom = spin.min.y;
        if (Bounds(t.otherParts, out Bounds other) && other.min.y < spinBottom - 0.03f)
        {
            t.why = "rides on its caps: the spikes don't touch the ground";
            return;
        }
        // The ground under the spinning part (not the trap's own colliders)
        Vector3 from = new Vector3(spin.center.x, spinBottom + 0.5f, spin.center.z);
        int n = Physics.RaycastNonAlloc(from, Vector3.down, hits, 0.5f + TouchGap + 1f, Ground, QueryTriggerInteraction.Ignore);
        int best = -1;
        for (int i = 0; i < n; i++)
        {
            if (hits[i].collider.transform.IsChildOf(t.trap.transform)) continue;
            if (best < 0 || hits[i].distance < hits[best].distance) best = i;
        }
        if (best < 0) { t.why = "no ground under it"; return; }
        float gap = spinBottom - hits[best].point.y;
        if (gap > TouchGap) { t.why = "spinning part is " + gap.ToString("F2") + " m above the ground"; return; }
        t.grinding = true;
        t.groundY = hits[best].point.y;
        GroundSurface.Read(hits[best], rules, null, sample);
        if (sample.count > 0) t.colour = sample.MainColor;
        t.why = "GRINDING the ground (" + sample.Main + ")";
    }

    void Grind(Trap t, Vector3 moving, float dt)
    {
        if (!Bounds(t.spinParts, out Bounds spin)) return;
        Transform s = t.trap.spinner;
        Vector3 axis = s.up;
        float omega = t.trap.spinSpeed * Mathf.Deg2Rad;
        float rate = Mathf.Clamp01(Mathf.Abs(t.trap.spinSpeed) / 360f) * (1f + Mathf.Clamp01(new Vector3(moving.x, 0f, moving.z).magnitude / 2f));
        t.budget = Mathf.Min(t.budget + 45f * rate * dt, 12f);

        float light = Mathf.Max(ParticleFX.SceneBrightness(), 0.3f);
        Color baseCol = t.colour;
        bool upright = Mathf.Abs(axis.y) > 0.7f;
        Vector3 c = spin.center;
        float ringR = Mathf.Min(spin.extents.x, spin.extents.z) * 0.85f;
        float halfLen = Vector3.Scale(spin.extents, new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z))).magnitude * 0.9f;
        var ep = new ParticleSystem.EmitParams();

        while (t.budget >= 1f)
        {
            t.budget -= 1f;
            // Where a spike meets the ground: round the bottom rim (upright pillar) or along the bottom (lying log)
            Vector3 p;
            if (upright)
            {
                float a = Random.value * Mathf.PI * 2f;
                p = new Vector3(c.x + Mathf.Cos(a) * ringR, t.groundY + 0.04f, c.z + Mathf.Sin(a) * ringR);
            }
            else
            {
                Vector3 along = Vector3.ProjectOnPlane(axis, Vector3.up).normalized;
                p = new Vector3(c.x, t.groundY + 0.04f, c.z) + along * Random.Range(-halfLen, halfLen);
            }
            // Flung the way the spikes are moving there (plus the trap's own travel), and up off the floor
            Vector3 r = p - s.position;
            Vector3 v = Vector3.Cross(axis * omega, r);
            v = Vector3.ProjectOnPlane(v, Vector3.up);
            float spd = Mathf.Min(v.magnitude, 7f);
            Vector3 dir = spd > 0.05f ? v / v.magnitude : Random.onUnitSphere;
            Vector3 outward = new Vector3(r.x, 0f, r.z).normalized;
            Vector3 vel = (dir * spd * Random.Range(0.35f, 0.85f) + outward * Random.Range(0.3f, 1.2f) + moving * 0.5f)
                        + Vector3.up * Random.Range(0.8f, 2.8f);

            Color col = Color.Lerp(baseCol, baseCol * 0.7f, Random.value);
            col.a = 1f;
            col = ParticleFX.Lit(col, light);

            ep.position = p;
            ep.velocity = vel;
            ep.startSize = Random.Range(0.03f, 0.07f);
            ep.startLifetime = Random.Range(1.5f, 3f);
            ep.startColor = col;
            chips.Emit(ep, 1);

            ep.velocity = vel * Random.Range(0.6f, 1.1f) + Random.insideUnitSphere * 0.5f;
            ep.startSize = Random.Range(0.01f, 0.025f);
            ep.startLifetime = Random.Range(0.8f, 1.8f);
            grit.Emit(ep, Random.Range(1, 3));

            if (Random.value < 0.18f)
            {
                Color d = Color.Lerp(baseCol, Color.white, 0.35f);
                d.a = 0.35f;
                var dp = new ParticleSystem.EmitParams
                {
                    position = p + Vector3.up * 0.15f,
                    velocity = dir * 0.6f + outward * 0.3f + Vector3.up * 0.1f,
                    startSize = Random.Range(0.5f, 1.1f),
                    startLifetime = Random.Range(1.5f, 2.8f),
                    startColor = ParticleFX.Lit(d, light),
                };
                dust.Emit(dp, 1);
            }
        }
    }
}
