using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// All the ocean and water sounds. Works by itself in Play mode (nothing to add to the scene).
///
///   Ocean ambience  near the sea you hear it, louder the closer you are, coming from the sea's side.
///                   Day: normal and calm ocean. Night: the big, heavy ocean. Storms: rough sea.
///                   Each situation has several recordings, and when one ends the next is picked at random
///                   (crossfaded), so it never loops the same way.
///   Wave crashes    every few seconds a random big wave breaks on the nearest beach (more often in storms).
///   Player          wading steps, jumping / falling in (bigger splash the harder you hit), walking out.
///   Under water     the "going under" rush, an under-water loop, swim whooshes, breath bubbles; every other
///                   sound in the game is muffled while your head is under.
///   Splashes        anything with a Rigidbody falling in the water (small / medium / big by its size).
///   Drips           WaterAudio.Drip(position) for a single drop. Used by the after-rain drips and the temple
///                   ceiling drips, so every drop you see falling is heard when it lands.
///
/// The sounds are the files in Assets/Resources/Audio/Water/... (one folder per situation). Drop more files into
/// a folder to get more variety. Tools > Audio has test buttons and a status print.
/// </summary>
[DefaultExecutionOrder(60)]
public class WaterAudio : MonoBehaviour
{
    public static bool Enabled = true;
    /// <summary>Volume of every water sound.</summary>
    public static float Volume = 1f;
    public static float AmbienceVolume = 0.7f;
    public static float WaveVolume = 0.6f;
    public static float PlayerVolume = 0.8f;
    public static float SplashVolume = 0.8f;
    public static float UnderwaterVolume = 0.7f;
    public static float DripVolume = 0.4f;

    // Read-only status (for the status print and other scripts)
    public static float ShoreCloseness { get; private set; }   // 0 = far from the sea, 1 = on the beach / in it
    public static float StormAmount { get; private set; }
    public static float NightAmount { get; private set; }
    public static bool HeadUnder { get; private set; }

    const string F = "Water/";

    static WaterAudio instance;
    static bool hooked;

    Bed day, night, storm, under;

    // Where the sea is
    Vector3 seaDir;                 // flat direction from the listener towards the sea
    Vector3 wavePoint;              // a spot on the nearest beach, where waves break
    bool hasWavePoint;
    float closenessTarget, nextSample, nextWave;

    // Player
    float stride, nextSwim, enterTime = -10f, lastSurface = -10f;
    bool feetWet;
    float dripWindow, dripsInWindow;

    // ------------------------------------------------------------------ API

    /// <summary>One drop of water landing at <paramref name="at"/> (into water = a higher, wetter plink).</summary>
    public static void Drip(Vector3 at, bool intoWater = false, float volume = 1f)
    {
        if (!Enabled || !Application.isPlaying) return;
        Ready();
        // Never a machine-gun of drips: at most 6 every quarter second
        if (Time.time > instance.dripWindow) { instance.dripWindow = Time.time + 0.25f; instance.dripsInWindow = 0; }
        if (instance.dripsInWindow >= 6) return;
        instance.dripsInWindow++;
        Sfx.Play(F + "Drips", at, Volume * DripVolume * volume * Random.Range(0.7f, 1f), intoWater ? 1.18f : 1f, 0.12f, 0.8f, 14f, 1f);
    }

    /// <summary>Something of this size (metres, about its radius) hitting the water at this speed (m/s).</summary>
    public static void ObjectSplash(Vector3 at, float size, float speed)
    {
        if (!Enabled || !Application.isPlaying) return;
        Ready();
        float hit = Mathf.Clamp01(speed / 8f);
        float vol = Volume * SplashVolume * Mathf.Lerp(0.35f, 1f, hit);
        if (size < 0.18f)
        {
            if (Random.value < 0.5f) Sfx.Play(F + "Splash/Small", at, vol, Mathf.Lerp(1.15f, 1f, size / 0.18f), 0.08f, 1.5f, 30f);
            else Sfx.Play(F + "Splash/Medium", at, vol * 0.6f, 1.3f, 0.08f, 1.5f, 30f);
        }
        else if (size < 0.5f) Sfx.Play(F + "Splash/Medium", at, vol, Mathf.Lerp(1.1f, 0.95f, (size - 0.18f) / 0.32f), 0.06f, 2f, 40f);
        else Sfx.Play(F + "Splash/Big", at, vol, 1f, 0.06f, 3f, 55f);
    }

    /// <summary>Play one random wave crash right now (on the nearest beach, or in front of you).</summary>
    public static void WaveNow()
    {
        if (!Application.isPlaying) return;
        Ready();
        instance.PlayWave(1f);
    }

    // ------------------------------------------------------------------ Setup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; HeadUnder = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ready();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) Ready(); };
    }

    static void Ready()
    {
        if (instance != null || !Application.isPlaying) return;
        Sfx.Ensure();
        var go = new GameObject("Water Audio");
        instance = go.AddComponent<WaterAudio>();
    }

    void Awake()
    {
        day = new Bed(transform, "Ocean Day", F + "Ambience/Both", F + "Ambience/Day");
        night = new Bed(transform, "Ocean Night", F + "Ambience/Both", F + "Ambience/Night");
        storm = new Bed(transform, "Ocean Storm", F + "Ambience/Storm", F + "Ambience/Night");
        under = new Bed(transform, "Under Water", F + "Ambience/Underwater");
        nextWave = Time.time + Random.Range(3f, 7f);
    }

    void OnEnable()
    {
        SwimFX.Entered += OnEntered;
        SwimFX.Left += OnLeft;
        SwimFX.Splashed += OnDive;
        BubbleFX.ItemEnteredWater += OnItem;
        BubbleFX.Breathed += OnBreath;
    }

    void OnDisable()
    {
        SwimFX.Entered -= OnEntered;
        SwimFX.Left -= OnLeft;
        SwimFX.Splashed -= OnDive;
        BubbleFX.ItemEnteredWater -= OnItem;
        BubbleFX.Breathed -= OnBreath;
        Sfx.Muffle = 0f;
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Camera cam = Camera.main;
        if (!Enabled || cam == null)
        {
            day.target = night.target = storm.target = under.target = 0f;
            TickBeds(dt, Vector3.right);
            return;
        }
        Transform ct = cam.transform;
        Vector3 eye = ct.position;
        float now = Time.time;

        if (now >= nextSample)
        {
            nextSample = now + 0.5f;
            SampleSea(eye);
            NightAmount = NightClock.Darkness();
            var wd = WeatherDirector.Instance;
            float stormTarget = wd != null && wd.CurrentStorm != WeatherDirector.Storm.None ? (wd.StormClearing ? 0.3f : 1f) : 0f;
            StormAmount = Mathf.MoveTowards(StormAmount, stormTarget, 0.5f / 20f);   // about 20 s to build up / calm down
        }
        ShoreCloseness = Mathf.MoveTowards(ShoreCloseness, closenessTarget, dt * 0.4f);

        // ---- Head under water?
        bool headUnder = ParticleFX.InWater(eye + Vector3.up * 0.05f, out _);
        if (headUnder != HeadUnder)
        {
            HeadUnder = headUnder;
            if (headUnder) Sfx.Play2D(F + "Underwater/Enter", Volume * UnderwaterVolume, 1f, 0.05f);
            else if (now - lastSurface > 1f)
            {
                lastSurface = now;
                Sfx.Play2D(F + "Splash/Small", Volume * PlayerVolume * 0.35f, 1.1f, 0.08f);   // breaking the surface
            }
        }
        Sfx.Muffle = HeadUnder ? 1f : 0f;

        // ---- Ocean beds
        float shore = ShoreCloseness;
        float dark = NightAmount, rough = StormAmount;
        float muffled = HeadUnder ? 0.35f : 1f;
        day.target = shore * (1f - dark) * (1f - rough * 0.8f) * muffled;
        night.target = shore * dark * (1f - rough * 0.6f) * muffled;
        storm.target = shore * rough * muffled;
        under.target = HeadUnder ? 1f : 0f;
        day.volume = night.volume = storm.volume = Volume * AmbienceVolume;
        under.volume = Volume * UnderwaterVolume * 0.8f;
        TickBeds(dt, ct.right);

        // ---- Wave crashes on the nearest beach
        if (now >= nextWave)
        {
            float gapMin = Mathf.Lerp(Mathf.Lerp(8f, 6f, dark), 3f, rough);
            float gapMax = Mathf.Lerp(Mathf.Lerp(16f, 12f, dark), 7f, rough);
            float gap = Random.Range(gapMin, gapMax);
            float len = shore > 0.2f && !HeadUnder ? PlayWave(shore) : 0f;
            nextWave = now + Mathf.Max(gap, len * 0.6f);   // the next wave comes as this one washes back
        }

        PlayerInWater(dt, now);
    }

    void TickBeds(float dt, Vector3 right)
    {
        float pan = Mathf.Clamp(Vector3.Dot(right, seaDir) * 0.55f, -0.55f, 0.55f);
        day.Tick(dt, pan);
        night.Tick(dt, pan);
        storm.Tick(dt, pan);
        under.Tick(dt, 0f);
    }

    float PlayWave(float shore)
    {
        Camera cam = Camera.main;
        Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
        Vector3 at = hasWavePoint ? wavePoint : eye + (seaDir.sqrMagnitude > 0.01f ? seaDir : Vector3.forward) * 20f;
        float vol = Volume * WaveVolume * Mathf.Lerp(0.55f, 1f, shore) * (1f + 0.3f * StormAmount);
        var src = Sfx.Play(F + "Waves", at, Mathf.Min(vol, 1f), Mathf.Lerp(1f, 0.93f, StormAmount), 0.05f, 12f, 120f, 0.8f);
        return src != null && src.clip != null ? src.clip.length : 0f;
    }

    // ------------------------------------------------------------------ Where is the sea?

    static readonly float[] Radii = { 0f, 8f, 18f, 35f, 60f, 95f };
    static readonly float[] Weights = { 1f, 1f, 0.85f, 0.6f, 0.35f, 0.15f };

    void SampleSea(Vector3 eye)
    {
        OceanSurface ocean = OceanSurface.Instance;
        closenessTarget = 0f;
        hasWavePoint = false;
        if (ocean == null || !ocean.isActiveAndEnabled) return;

        float best = 0f, bestShore = float.MaxValue;
        Vector3 dir = Vector3.zero;
        for (int ring = 0; ring < Radii.Length; ring++)
        {
            float r = Radii[ring];
            int n = ring == 0 ? 1 : 12;
            int water = 0;
            for (int k = 0; k < n; k++)
            {
                float a = (k / (float)n + ring * 0.137f) * Mathf.PI * 2f;
                Vector3 flat = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 p = eye + flat * r;
                if (!ocean.ContainsXZ(p)) continue;
                float depth = SeaDepth(ocean, p);
                if (depth < 0.25f) continue;
                water++;
                dir += flat * Weights[ring] / (r + 5f);
                // The closest shallow water is where waves break
                if (r > 0f && depth < 3f && r < bestShore)
                {
                    bestShore = r;
                    wavePoint = new Vector3(p.x, ocean.SeaLevel + 0.3f, p.z);
                    hasWavePoint = true;
                }
            }
            best = Mathf.Max(best, Weights[ring] * Mathf.Clamp01(water / (float)n * 2.5f));
        }
        // High up on a cliff the sea is still heard, but less the higher you are
        float height = eye.y - ocean.SeaLevel;
        best *= Mathf.Lerp(1f, 0.3f, Mathf.InverseLerp(25f, 80f, height));
        closenessTarget = best;
        if (dir.sqrMagnitude > 1e-6f) seaDir = dir.normalized;
        if (!hasWavePoint && best > 0.2f && seaDir.sqrMagnitude > 0.01f)
        {
            wavePoint = new Vector3(eye.x, ocean.SeaLevel + 0.3f, eye.z) + seaDir * 25f;
            hasWavePoint = true;
        }
    }

    static float SeaDepth(OceanSurface ocean, Vector3 p)
    {
        if (ocean.HasShoreMap) return ocean.GetSeabedDepth(p);
        Terrain t = Terrain.activeTerrain;
        if (t == null) return 10f;
        return ocean.SeaLevel - (t.transform.position.y + t.SampleHeight(p));
    }

    // ------------------------------------------------------------------ The player and the water

    void PlayerInWater(float dt, float now)
    {
        float depth = SwimFX.BodyDepth;
        Vector3 v = SwimFX.BodyVelocity;
        float speed = new Vector2(v.x, v.z).magnitude;
        Bounds b = SwimFX.BodyBounds;
        Vector3 feet = new Vector3(b.center.x, float.IsInfinity(SwimFX.WaterLevel) ? b.min.y : SwimFX.WaterLevel, b.center.z);
        feetWet = depth > 0.03f;

        // Wading steps (ankle to chest deep), one per stride
        if (feetWet && depth < 1.3f && speed > 0.5f && !HeadUnder)
        {
            stride += speed * dt;
            float run = Mathf.Clamp01(speed / 7f);
            if (stride >= Mathf.Lerp(0.75f, 1.4f, run) && now - enterTime > 0.25f)
            {
                stride = 0f;
                float vol = Volume * PlayerVolume * Mathf.Lerp(0.45f, 1f, ParticleFX.Smooth(0.03f, 0.6f, depth)) * Mathf.Lerp(0.75f, 1.1f, run);
                Sfx.Play(F + "Footsteps", feet, Mathf.Min(vol, 1f), Mathf.Lerp(1.08f, 0.95f, ParticleFX.Smooth(0.1f, 1f, depth)), 0.08f, 1.5f, 25f, 0.5f);
            }
        }
        else if (!feetWet) stride = 0.6f;   // the first step in comes quickly

        // Moving under water: a whoosh now and then
        if (HeadUnder && speed > 0.8f && now >= nextSwim)
        {
            var src = Sfx.Play2D(F + "Underwater/Move", Volume * UnderwaterVolume * Mathf.Lerp(0.5f, 0.9f, Mathf.Clamp01(speed / 4f)));
            float len = src != null && src.clip != null ? src.clip.length : 3f;
            nextSwim = now + len * 0.7f + Random.Range(1f, 3f);
        }
    }

    void OnEntered(Vector3 at, float down, float side)
    {
        enterTime = Time.time;
        stride = 0f;
        if (down > 2.2f)
        {
            float k = Mathf.InverseLerp(2.2f, 11f, down);   // a hop .. a fall off a cliff
            Sfx.Play(F + "PlayerJumpIn", at, Volume * PlayerVolume * Mathf.Lerp(0.55f, 1f, k), Mathf.Lerp(1.1f, 0.92f, k), 0.05f, 2f, 45f, 0.6f);
            if (k > 0.75f) Sfx.Play(F + "Splash/Big", at, Volume * SplashVolume * 0.6f, 0.9f, 0.05f, 3f, 55f, 0.6f);
        }
        else if (side > 1.2f)
            Sfx.Play(F + "Footsteps", at, Volume * PlayerVolume * 0.8f, 1.05f, 0.08f, 1.5f, 25f, 0.5f);       // striding in from the beach
        else
            Sfx.Play(F + "Footsteps", at, Volume * PlayerVolume * 0.35f, 1.1f, 0.08f, 1.5f, 20f, 0.5f);       // a wave over the feet
    }

    void OnLeft(Vector3 at, float deepest)
    {
        if (deepest > 0.25f && Time.time - enterTime > 0.7f)
            Sfx.Play(F + "PlayerExit", at, Volume * PlayerVolume * Mathf.Lerp(0.5f, 0.9f, Mathf.InverseLerp(0.25f, 1f, deepest)), 1f, 0.06f, 1.5f, 25f, 0.5f);
    }

    void OnDive(Vector3 at, float strength)
    {
        if (strength >= 1f) Sfx.Play(F + "PlayerJumpIn", at, Volume * PlayerVolume * Mathf.Clamp01(0.6f + 0.3f * strength), 1f, 0.05f, 2f, 45f, 0.6f);
        else Sfx.Play(F + "Splash/Medium", at, Volume * SplashVolume * Mathf.Lerp(0.4f, 0.9f, strength), 1f, 0.06f, 2f, 35f, 0.6f);
        if (strength > 1.2f) { var s = Sfx.Play(F + "Bubbles/Long", at, Volume * UnderwaterVolume * 0.5f, 1f, 0.05f, 2f, 20f, 0.3f); Sfx.StopAfter(s, 2.5f, 1.5f); }
    }

    void OnItem(Vector3 at, float size, float speed) => ObjectSplash(at, size, speed);

    void OnBreath(Vector3 mouth)
    {
        if (!HeadUnder) return;
        Sfx.Play2D(F + "Bubbles/Short", Volume * UnderwaterVolume * 0.55f, Random.Range(0.95f, 1.15f), 0.04f);
    }

    // ------------------------------------------------------------------ A looping bed made of random recordings

    /// <summary>
    /// Plays random clips from its folders back to back, crossfading 4 s into the next one before each ends.
    /// Fades in and out with <see cref="target"/>. Long recordings start at a random point.
    /// </summary>
    class Bed
    {
        const float Crossfade = 4f;
        readonly string[] folders;
        readonly AudioSource[] src = new AudioSource[2];
        int active = -1;
        float xfadeStart = -100f;
        public float target, current, volume = 1f;

        public Bed(Transform parent, string name, params string[] folders)
        {
            this.folders = folders;
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject(name + " " + (i + 1));
                go.transform.SetParent(parent, false);
                var a = go.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.loop = false;
                a.spatialBlend = 0f;
                a.dopplerLevel = 0f;
                a.priority = 40;
                src[i] = a;
            }
        }

        AudioClip Next()
        {
            int total = 0;
            foreach (var f in folders) total += SoundBank.Count(f);
            if (total == 0) return null;
            int r = Random.Range(0, total);
            foreach (var f in folders)
            {
                int c = SoundBank.Count(f);
                if (r < c) return SoundBank.Pick(f);
                r -= c;
            }
            return null;
        }

        public void Tick(float dt, float pan)
        {
            current = Mathf.MoveTowards(current, Mathf.Clamp01(target), dt / 3f);   // 3 s fades
            if (current <= 0.001f)
            {
                if (active >= 0) { src[0].Stop(); src[1].Stop(); active = -1; }
                return;
            }

            float now = Time.time;
            if (active < 0 || !src[active].isPlaying)
            {
                AudioClip c = Next();
                if (c == null) return;
                active = 0;
                src[0].clip = c;
                src[0].time = c.length > 20f ? Random.Range(0f, c.length * 0.6f) : 0f;   // don't always start at the top
                src[0].Play();
                xfadeStart = -100f;
            }
            else if (src[active].clip != null && src[active].clip.length - src[active].time < Crossfade && xfadeStart < 0f)
            {
                AudioClip c = Next();
                if (c != null)
                {
                    int other = 1 - active;
                    src[other].clip = c;
                    src[other].time = 0f;
                    src[other].Play();
                    active = other;
                    xfadeStart = now;
                }
            }

            float k = xfadeStart < 0f ? 1f : Mathf.Clamp01((now - xfadeStart) / Crossfade);
            if (k >= 1f && xfadeStart >= 0f) { src[1 - active].Stop(); xfadeStart = -100f; }
            float v = current * volume;
            src[active].volume = v * Mathf.Sin(k * Mathf.PI * 0.5f);
            src[1 - active].volume = v * Mathf.Cos(k * Mathf.PI * 0.5f);
            src[0].panStereo = src[1].panStereo = pan;
        }
    }
}
