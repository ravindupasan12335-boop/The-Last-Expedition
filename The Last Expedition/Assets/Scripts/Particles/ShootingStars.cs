using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

/// <summary>
/// Shooting stars on clear nights.
///   Now and then (every half a minute to a minute or so) a meteor streaks across the sky: a bright head with a
///   glowing tail that tapers and fades behind it, gone in under a second. Most are white-blue; a few are yellow or
///   green. About one in twenty is a fireball: bigger, slower, orange-gold, shedding sparks as it breaks up.
///   Some nights (about one in five) there's a meteor shower: a shooting star every few seconds, all flying out of
///   the same patch of sky (like a real shower's radiant).
/// Only when it's properly dark and the sky is clear: none through clouds, overcast, fog, rain or storms. They're
/// drawn high up and far off, so hills and trees in front of them hide them.
///
/// Nothing to set up. Other scripts can listen: ShootingStars.Seen += dir => ... (e.g. "make a wish").
/// Test: Tools > Particles > Shooting Star Now / Fireball Now / Toggle Meteor Shower / Shooting Stars Status.
/// </summary>
public class ShootingStars : MonoBehaviour
{
    public static bool Enabled = true;
    /// <summary>A meteor shower right now (every few seconds), still only at night.</summary>
    public static bool ShowerPreview;
    /// <summary>Called when a shooting star starts, with the direction you'd look to see it.</summary>
    public static event Action<Vector3> Seen;

    const float Distance = 160f;       // how far away they're drawn (inside the camera's range, outside most fog)
    const float Spacing = 0.22f;       // tail dots every this many metres

    static ShootingStars instance;
    static bool hooked;

    ParticleSystem tail, heads, sparks;
    WeatherController weather;
    float dark, clear, timer = 20f, nextEnv;
    bool shower, wasDark;
    Vector3 radiant = Vector3.up;
    int tonight, total;

    class Meteor
    {
        public Vector3 pos, vel;
        public float age, life, size, bright;
        public Color colour;
        public bool fireball;
        public float sparkBudget;
    }
    readonly List<Meteor> meteors = new List<Meteor>();

    static readonly Color White = new Color(0.85f, 0.92f, 1f);
    static readonly Color Yellow = new Color(1f, 0.9f, 0.55f);
    static readonly Color Green = new Color(0.6f, 1f, 0.7f);
    static readonly Color Gold = new Color(1f, 0.65f, 0.25f);

    // ------------------------------------------------------------------ API

    /// <summary>A shooting star now (the menu's test), anywhere in the sky in front of the camera. Ignores time and weather.</summary>
    public static void Launch(bool fireball = false)
    {
        Ensure();
        if (instance == null) return;
        Camera cam = Camera.main;
        Vector3 fwd = cam != null ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        instance.Spawn(fireball, fwd);
    }

    /// <summary>For the status menu.</summary>
    public static string Status()
    {
        if (instance == null) return "not running";
        var s = instance;
        string why = s.dark < 0.8f ? "not dark enough" : s.clear < 0.35f ? "sky too cloudy / foggy / stormy" : (s.shower || ShowerPreview ? "METEOR SHOWER tonight" : "clear night");
        return why + " (darkness " + Mathf.RoundToInt(s.dark * 100f) + "%, clear sky " + Mathf.RoundToInt(s.clear * 100f) + "%)"
             + (s.dark >= 0.8f && s.clear >= 0.35f ? ", next one in about " + Mathf.RoundToInt(Mathf.Max(0f, s.timer)) + " s" : "")
             + ", seen tonight " + s.tonight + ", in the sky now " + s.meteors.Count;
    }

    // ------------------------------------------------------------------ Setup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; ShowerPreview = false; Seen = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) { Ensure(); if (instance != null) instance.weather = FindFirstObjectByType<WeatherController>(); } };
    }

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        var go = new GameObject("Shooting Stars");
        instance = go.AddComponent<ShootingStars>();
        instance.Build();
        instance.weather = FindFirstObjectByType<WeatherController>();
    }

    void Build()
    {
        Material glow = ParticleFX.GetMaterial("FX Shooting Star", ParticleFX.GlowTexture(), 0f);
        ParticleFX.MakeAdditive(glow, 3f);

        tail = ParticleFX.NewSystem("Shooting Star Tails", transform, glow, 3000);
        var tc = tail.colorOverLifetime;
        tc.enabled = true;
        tc.color = ParticleFX.AlphaFade(0f, 0.15f, 1f, 1f);
        var ts = tail.sizeOverLifetime;
        ts.enabled = true;
        ts.size = ParticleFX.Curve(0f, 1f, 1f, 0.15f);                     // the tail thins as it fades
        tail.Play();

        heads = ParticleFX.NewSystem("Shooting Star Heads", transform, glow, 40);
        heads.Play();

        sparks = ParticleFX.NewSystem("Fireball Sparks", transform, glow, 400);
        var sm = sparks.main;
        sm.gravityModifier = 0.4f;
        var sc = sparks.colorOverLifetime;
        sc.enabled = true;
        sc.color = ParticleFX.AlphaFade(0f, 0.3f, 1f, 1f);
        var ss = sparks.sizeOverLifetime;
        ss.enabled = true;
        ss.size = ParticleFX.Curve(0f, 1f, 1f, 0.2f);
        sparks.Play();
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (Time.time >= nextEnv)
        {
            nextEnv = Time.time + 1f;
            Environment();
        }

        // A new night: is it a shower night?
        bool isDark = dark >= 0.8f;
        if (isDark && !wasDark)
        {
            shower = Random.value < 0.2f;
            radiant = Quaternion.Euler(-Random.Range(35f, 65f), Random.Range(0f, 360f), 0f) * Vector3.forward;
            tonight = 0;
            timer = Random.Range(8f, 30f);
        }
        wasDark = isDark;

        if (Enabled && isDark && clear >= 0.35f)
        {
            timer -= dt;
            if (timer <= 0f)
            {
                bool showerNow = shower || ShowerPreview;
                // Fewer through thin cloud; a shower every few seconds
                timer = (showerNow ? Random.Range(2.5f, 9f) : Random.Range(25f, 75f)) / Mathf.Lerp(0.4f, 1f, clear);
                Camera cam = Camera.main;
                Vector3 fwd = cam != null ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized : Vector3.forward;
                // Mostly where you can see them: in the half of the sky you're facing, now and then behind you
                if (Random.value < 0.25f || fwd.sqrMagnitude < 0.01f) fwd = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                Spawn(Random.value < 0.05f, fwd, showerNow);
            }
        }
        Fly(dt);
    }

    void Environment()
    {
        dark = NightClock.Darkness();
        float c = 1f;
        if (weather == null) weather = FindFirstObjectByType<WeatherController>();
        if (weather != null && weather.isActiveAndEnabled && weather.Current != null)
        {
            WeatherProfile w = weather.Current;
            c = w.starVisibility * (1f - w.overcast) * (1f - 0.8f * w.lowCloudCoverage * Mathf.Clamp01(w.lowCloudDensity / 2f));
        }
        var d = WeatherDirector.Instance;
        if (d != null)
        {
            if (d.CurrentStorm != WeatherDirector.Storm.None) c = 0f;
            c *= 1f - d.FogAmount;
        }
        clear = Mathf.Clamp01(c);
    }

    // ------------------------------------------------------------------ Meteors

    void Spawn(bool fireball, Vector3 facing, bool fromRadiant = false)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;

        // Where it starts: up in the sky, in the direction given
        float az = Random.Range(-60f, 60f);
        float el = Random.Range(35f, 75f);                     // start high: the long ones need room to fall
        Vector3 dir = Quaternion.AngleAxis(az, Vector3.up) * facing;
        Vector3 start = Quaternion.AngleAxis(-el, Vector3.Cross(Vector3.up, dir)) * dir;   // raise towards the sky
        start = eye + start.normalized * Distance;

        // Which way it flies: out of the shower's radiant, or across and a little down
        Vector3 travel;
        if (fromRadiant)
        {
            Vector3 fromCentre = Vector3.ProjectOnPlane((start - eye).normalized - radiant, (start - eye).normalized);
            travel = fromCentre.sqrMagnitude > 0.001f ? fromCentre.normalized : Random.onUnitSphere;
        }
        else
        {
            Vector3 side = Vector3.Cross(Vector3.up, (start - eye).normalized).normalized * (Random.value < 0.5f ? -1f : 1f);
            travel = (side + Vector3.down * Random.Range(0.15f, 0.9f)).normalized;
        }
        travel = Vector3.ProjectOnPlane(travel, (start - eye).normalized).normalized;   // across the sky, not towards you

        var m = new Meteor { pos = start, fireball = fireball };
        if (fireball)
        {
            m.vel = travel * Random.Range(22f, 32f);
            m.life = Random.Range(2.4f, 3.6f);
            m.size = Random.Range(1.4f, 2f);
            m.bright = 1.3f;
            m.colour = Color.Lerp(Gold, Green, Random.value < 0.3f ? 0.6f : 0f);
        }
        else
        {
            m.vel = travel * Random.Range(55f, 85f);
            m.life = Random.Range(0.9f, 1.8f);            // a long streak: 50 - 150 m across the sky
            m.size = Random.Range(0.5f, 0.85f);
            m.bright = Random.Range(0.6f, 1f);
            float k = Random.value;
            m.colour = k < 0.75f ? White : k < 0.9f ? Yellow : Green;
        }
        meteors.Add(m);
        tonight++;
        total++;
        Seen?.Invoke((start - eye).normalized);
    }

    void Fly(float dt)
    {
        if (meteors.Count == 0) return;
        var ep = new ParticleSystem.EmitParams();
        for (int i = meteors.Count - 1; i >= 0; i--)
        {
            Meteor m = meteors[i];
            m.age += dt;
            if (m.age >= m.life) { meteors.RemoveAt(i); continue; }
            float t = m.age / m.life;
            // Flares up, then burns out
            float bright = m.bright * Mathf.Clamp01(t / 0.12f) * (1f - ParticleFX.Smooth(0.6f, 1f, t)) * (m.fireball ? 1f + 0.4f * Mathf.Sin(m.age * 40f) * 0.3f : 1f);
            Vector3 from = m.pos;
            m.pos += m.vel * dt;

            // The tail: glowing dots left all along the path since last frame, fading behind it
            float len = (m.pos - from).magnitude;
            int dots = Mathf.Clamp(Mathf.CeilToInt(len / Spacing), 1, 60);
            for (int d = 0; d < dots; d++)
            {
                ep.position = Vector3.Lerp(from, m.pos, (d + 1f) / dots);
                ep.velocity = Vector3.zero;
                ep.startSize = m.size * 0.45f;
                ep.startLifetime = m.fireball ? Random.Range(0.7f, 1.1f) : Random.Range(0.3f, 0.5f);
                ep.startColor = new Color(m.colour.r * bright, m.colour.g * bright, m.colour.b * bright, 1f);
                tail.Emit(ep, 1);
            }

            // The head: a brighter, bigger glow, redrawn each frame
            ep.position = m.pos;
            ep.startSize = m.size * (1.6f + 0.3f * Random.value);
            ep.startLifetime = dt * 1.5f;
            Color core = Color.Lerp(m.colour, Color.white, 0.5f);
            ep.startColor = new Color(core.r * bright, core.g * bright, core.b * bright, 1f);
            heads.Emit(ep, 1);

            // A fireball breaks up: sparks peel off behind it
            if (m.fireball)
            {
                m.sparkBudget += 45f * dt;
                while (m.sparkBudget >= 1f)
                {
                    m.sparkBudget -= 1f;
                    ep.position = m.pos;
                    ep.velocity = m.vel * Random.Range(0.3f, 0.7f) + Random.insideUnitSphere * 4f;
                    ep.startSize = m.size * Random.Range(0.15f, 0.35f);
                    ep.startLifetime = Random.Range(0.4f, 1.1f);
                    ep.startColor = new Color(Gold.r * bright, Gold.g * bright, Gold.b * bright, 1f);
                    sparks.Emit(ep, 1);
                }
            }
        }
    }
}
