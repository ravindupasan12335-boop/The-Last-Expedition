using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Background sound for each area of the MAP (Resources/Audio/Ambience/...), crossfading as you walk between them:
///
///   Jungle / forest   everywhere that isn't another area: birds by day, insects at night (4 recordings each, random)
///   Swamp             frogs and swamp sounds day and night; only around noon (+-3 minutes) it's the normal jungle
///   Beach             beach day / night; the ocean sounds (WaterAudio) are turned down there so they don't clash
///   Facility          a low hum of the abandoned facility ON TOP of the jungle (it's still in the forest)
///   Temple            only the temple's eerie cave sounds: no jungle, no ocean
///
/// Plus the facility generator: once it is started (radio quest), it starts up and then runs forever, at the generator.
///
/// The areas are the ones marked on the map screenshot (beach blue, jungle red, facility green, swamp pink, temple
/// cyan), traced in screenshot pixels and placed on the map using the temple, the beach camp and the ponds as
/// reference points (1 px = 1.55 m). Tools > Audio > Area Sound Status prints where you are.
/// </summary>
[DefaultExecutionOrder(62)]
public class AreaAudio : MonoBehaviour
{
    public static bool Enabled = true;
    public static float Volume = 1f;
    public static float JungleVolume = 0.6f;
    public static float SwampVolume = 0.6f;
    public static float BeachVolume = 0.6f;
    public static float FacilityVolume = 0.3f;   // lower: it plays on top of the jungle
    public static float TempleVolume = 0.7f;
    public static float GeneratorVolume = 0.8f;
    /// <summary>Metres over which one area fades into the next at its edge.</summary>
    public static float EdgeFade = 14f;
    /// <summary>Real seconds either side of noon when the swamp sounds like the normal jungle.</summary>
    public static float SwampNoonSeconds = 180f;

    public enum Area { Jungle, Swamp, Beach, Facility, Temple }

    // Status (for the menu)
    public static float InBeach { get; private set; }
    public static float InSwamp { get; private set; }
    public static float InFacility { get; private set; }
    public static float InTemple { get; private set; }
    public static bool SwampNoon { get; private set; }
    public static bool GeneratorRunning => instance != null && instance.genLoop != null && instance.genLoop.isPlaying;
    public static Vector3 ListenerPosition { get; private set; }

    const string F = "Ambience/";

    static AreaAudio instance;
    static bool hooked;

    AmbienceBed jungleDay, jungleNight, swamp, beachDay, beachNight, facility, temple;

    // ------------------------------------------------------------------ The areas (screenshot pixels)

    static readonly Vector2[] BeachPx =
    {
        new Vector2(420, 168), new Vector2(445, 160), new Vector2(470, 150), new Vector2(493, 140), new Vector2(494, 170),
        new Vector2(490, 205), new Vector2(487, 240), new Vector2(487, 275), new Vector2(486, 300), new Vector2(478, 302),
        new Vector2(475, 280), new Vector2(470, 265), new Vector2(455, 258), new Vector2(435, 245), new Vector2(422, 225),
        new Vector2(417, 200),
    };
    static readonly Vector2[] FacilityPx =
    {
        new Vector2(258, 172), new Vector2(268, 160), new Vector2(285, 150), new Vector2(305, 148), new Vector2(320, 153),
        new Vector2(330, 165), new Vector2(335, 185), new Vector2(338, 205), new Vector2(342, 230), new Vector2(335, 245),
        new Vector2(315, 250), new Vector2(290, 248), new Vector2(270, 238), new Vector2(258, 215), new Vector2(250, 195),
    };
    static readonly Vector2[] TemplePx =
    {
        new Vector2(280, 250), new Vector2(298, 250), new Vector2(300, 300), new Vector2(302, 350), new Vector2(305, 400),
        new Vector2(320, 420), new Vector2(345, 438), new Vector2(358, 460), new Vector2(360, 490), new Vector2(350, 515),
        new Vector2(320, 528), new Vector2(285, 530), new Vector2(250, 522), new Vector2(225, 500), new Vector2(215, 470),
        new Vector2(210, 450), new Vector2(220, 435), new Vector2(245, 428), new Vector2(270, 425), new Vector2(280, 410),
        new Vector2(278, 350), new Vector2(277, 300),
    };
    static readonly Vector2[] SwampPx =
    {
        new Vector2(58, 262), new Vector2(80, 238), new Vector2(105, 210), new Vector2(120, 205), new Vector2(124, 215),
        new Vector2(108, 250), new Vector2(112, 300), new Vector2(125, 340), new Vector2(150, 375), new Vector2(180, 405),
        new Vector2(210, 425), new Vector2(215, 445), new Vector2(205, 452), new Vector2(180, 440), new Vector2(140, 420),
        new Vector2(100, 400), new Vector2(70, 375), new Vector2(57, 340), new Vector2(52, 300),
    };

    // Screenshot pixel -> world (x, z). Up in the screenshot = +X, right = -Z.
    // Anchors: temple round room (140.7, 313.2) at px (290, 455); beach camp (505, 56) at px (455, 220).
    static Vector2 World(Vector2 px) => new Vector2(140.7f + (455f - px.y) * 1.55f, 313.2f - (px.x - 290f) * 1.55f);

    static Vector2[] beach, facilityArea, templeArea, swampArea;

    static Vector2[] ToWorld(Vector2[] px)
    {
        var w = new Vector2[px.Length];
        for (int i = 0; i < px.Length; i++) w[i] = World(px[i]);
        return w;
    }

    /// <summary>How much a point (world x, z) is inside an area: 0 outside .. 1 well inside (soft at the edge).</summary>
    public static float Inside(Area area, Vector3 p)
    {
        Init();
        Vector2[] poly = area == Area.Beach ? beach : area == Area.Facility ? facilityArea : area == Area.Temple ? templeArea
                       : area == Area.Swamp ? swampArea : null;
        if (poly == null) return 0f;
        float d = SignedDistance(poly, new Vector2(p.x, p.z));
        return Mathf.Clamp01(d / EdgeFade + 0.5f);
    }

    static void Init()
    {
        if (beach != null) return;
        beach = ToWorld(BeachPx);
        facilityArea = ToWorld(FacilityPx);
        templeArea = ToWorld(TemplePx);
        swampArea = ToWorld(SwampPx);
    }

    // Positive inside the polygon, negative outside (metres to the nearest edge)
    static float SignedDistance(Vector2[] poly, Vector2 p)
    {
        bool inside = false;
        float best = float.MaxValue;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 a = poly[j], b = poly[i];
            if ((b.y > p.y) != (a.y > p.y) && p.x < (a.x - b.x) * (p.y - b.y) / (a.y - b.y) + b.x) inside = !inside;
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            best = Mathf.Min(best, (p - (a + ab * t)).sqrMagnitude);
        }
        float dist = Mathf.Sqrt(best);
        return inside ? dist : -dist;
    }

    // ------------------------------------------------------------------ Setup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; InBeach = InSwamp = InFacility = InTemple = 0f; SwampNoon = false; }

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
        instance = new GameObject("Area Audio").AddComponent<AreaAudio>();
    }

    void Awake()
    {
        jungleDay = new AmbienceBed(transform, "Jungle Day", F + "Jungle/Day");
        jungleNight = new AmbienceBed(transform, "Jungle Night", F + "Jungle/Night");
        swamp = new AmbienceBed(transform, "Swamp", F + "Swamp");
        beachDay = new AmbienceBed(transform, "Beach Day", F + "Beach/Day");
        beachNight = new AmbienceBed(transform, "Beach Night", F + "Beach/Night");
        facility = new AmbienceBed(transform, "Facility", F + "Facility");
        temple = new AmbienceBed(transform, "Temple", F + "Temple");
    }

    void OnEnable() => RadioQuest.Progress += OnQuest;
    void OnDisable() => RadioQuest.Progress -= OnQuest;
    void OnDestroy() { if (instance == this) instance = null; WaterAudio.OceanDuck = 1f; }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Transform ear = Ear();
        Vector3 p = ear != null ? ear.position : Vector3.zero;
        ListenerPosition = p;

        InTemple = Inside(Area.Temple, p);
        InBeach = Inside(Area.Beach, p);
        InSwamp = Inside(Area.Swamp, p);
        InFacility = Inside(Area.Facility, p);
        SwampNoon = IsNoon();

        float on = Enabled && ear != null ? 1f : 0f;
        float outside = 1f - InTemple;                                           // in the temple: only the temple
        float b = InBeach * outside;
        float s = InSwamp * outside * (SwampNoon ? 0f : 1f);
        float jungle = outside * (1f - b) * (1f - s);
        float dark = NightClock.Darkness();
        float weather = 1f - 0.5f * WaterAudio.StormAmount;                      // birds and frogs go quiet in a storm
        float under = WaterAudio.HeadUnder ? 0.25f : 1f;                         // heard dimly from under water
        float k = on * under;

        jungleDay.target = jungle * (1f - dark) * weather * k;
        jungleNight.target = jungle * dark * weather * k;
        swamp.target = s * weather * k;
        beachDay.target = b * (1f - dark) * k;
        beachNight.target = b * dark * k;
        facility.target = InFacility * outside * k;
        temple.target = InTemple * k;

        jungleDay.volume = jungleNight.volume = Volume * JungleVolume;
        swamp.volume = Volume * SwampVolume;
        beachDay.volume = beachNight.volume = Volume * BeachVolume;
        facility.volume = Volume * FacilityVolume;
        temple.volume = Volume * TempleVolume;

        jungleDay.Tick(dt, 0f); jungleNight.Tick(dt, 0f); swamp.Tick(dt, 0f);
        beachDay.Tick(dt, 0f); beachNight.Tick(dt, 0f); facility.Tick(dt, 0f); temple.Tick(dt, 0f);

        // The ocean: turned down on the beach (the beach recording has the sea in it), silent in the temple
        float duck = Enabled ? (1f - InTemple) * (1f - 0.55f * InBeach) : 1f;
        WaterAudio.OceanDuck = Mathf.MoveTowards(WaterAudio.OceanDuck, duck, dt / 3f);

        UpdateGenerator();
    }

    static Transform Ear()
    {
        var l = FindListener();
        if (l != null) return l.transform;
        return Camera.main != null ? Camera.main.transform : null;
    }

    static AudioListener listener;
    static float nextListenerSearch;
    static AudioListener FindListener()
    {
        if ((listener == null || !listener.isActiveAndEnabled) && Time.unscaledTime >= nextListenerSearch)
        {
            listener = FindAnyObjectByType<AudioListener>();
            nextListenerSearch = Time.unscaledTime + 2f;
        }
        return listener;
    }

    // Noon = the middle of the daytime, by the day/night clock
    static DayNightCycle cycle;
    static float nextCycleSearch;
    static bool IsNoon()
    {
        if (cycle == null && Time.unscaledTime >= nextCycleSearch)
        {
            cycle = FindAnyObjectByType<DayNightCycle>();
            nextCycleSearch = Time.unscaledTime + 5f;
        }
        if (cycle == null || !cycle.isActiveAndEnabled || cycle.IsNight) return false;
        float half = Mathf.Min(SwampNoonSeconds, cycle.DayLength * 0.15f);     // short test days: a shorter noon
        return Mathf.Abs(cycle.CycleTime - cycle.DayLength * 0.5f) <= half;
    }

    // ------------------------------------------------------------------ Generator

    AudioSource genStart, genLoop;
    bool genWanted, genChecked;

    void OnQuest(string key)
    {
        if (key == RadioQuest.GeneratorStarted) StartGenerator(true);
    }

    void UpdateGenerator()
    {
        if (!genChecked)
        {
            genChecked = true;
            if (RadioQuest.IsDone(RadioQuest.GeneratorStarted)) StartGenerator(false);   // a save with it running
        }
        if (genLoop != null) genLoop.volume = Enabled ? Volume * GeneratorVolume : 0f;
        if (genStart != null) genStart.volume = Enabled ? Volume * GeneratorVolume : 0f;
    }

    /// <summary>Starts the generator sound (with its start-up, or straight into running when loading a save).</summary>
    public static void StartGenerator(bool withStartUp)
    {
        Ready();
        if (instance == null || instance.genWanted) return;
        instance.genWanted = true;

        Vector3 at = GeneratorPosition();
        AudioClip start = SoundBank.Count("Facility/Generator/Start") > 0 ? SoundBank.Pick("Facility/Generator/Start") : null;
        AudioClip loop = SoundBank.Count("Facility/Generator/Loop") > 0 ? SoundBank.Pick("Facility/Generator/Loop") : null;
        if (loop == null) return;

        var host = new GameObject("Generator Sound");
        host.transform.SetParent(instance.transform, false);
        host.transform.position = at;
        instance.genLoop = Source(host, loop, true);
        if (withStartUp && start != null)
        {
            // The start-up flows straight into the running loop: scheduled on the audio clock, no gap
            instance.genStart = Source(host, start, false);
            double t0 = AudioSettings.dspTime + 0.1;
            instance.genStart.PlayScheduled(t0);
            instance.genLoop.PlayScheduled(t0 + (double)start.samples / start.frequency);
        }
        else
        {
            instance.genLoop.time = Random.Range(0f, loop.length * 0.9f);
            instance.genLoop.Play();
        }
    }

    static AudioSource Source(GameObject host, AudioClip clip, bool loop)
    {
        var a = host.AddComponent<AudioSource>();
        a.clip = clip;
        a.loop = loop;
        a.playOnAwake = false;
        a.spatialBlend = 1f;
        a.dopplerLevel = 0f;
        a.rolloffMode = AudioRolloffMode.Logarithmic;
        a.minDistance = 4f;
        a.maxDistance = 60f;
        a.volume = Volume * GeneratorVolume;
        return a;
    }

    static Vector3 GeneratorPosition()
    {
        foreach (var s in FindObjectsByType<RadioRepairStep>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (s.key == RadioQuest.GeneratorStarted) return s.transform.position;
        Init();
        Vector2 c = Vector2.zero;                                                // no generator found: the facility's middle
        foreach (var v in facilityArea) c += v;
        c /= facilityArea.Length;
        return new Vector3(c.x, 20f, c.y);
    }
}
