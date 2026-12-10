using System;
using System.Text;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Decides the weather of every day, on top of the WeatherController (sky, clouds, rain, lightning, fog).
///
/// A day is Day Minutes of daylight then Night Minutes of night (20 + 15 = 35 minutes). At every dawn it rolls:
///
///   Storm   (Storm Chance, 30%): at most one storm a day, of one kind:
///             Thunderstorm   thunder and lightning with rain   (40%)
///             Rain           rain only, no thunder             (35%)
///             Dry Thunder    thunder and lightning, no rain    (25%)
///           It lasts Storm Minutes (5) and starts at a random moment early enough to be over before the day ends
///           (with 35-minute days and 5-minute storms: in the first 30 minutes), so a storm never runs into the
///           next day. It builds up and clears away inside those 5 minutes.
///   Fog     (Fog Chance, 35%), rolled separately for the morning and for the night. Lasts Fog Minutes (3),
///           thickening and thinning out inside that time. Fog can come together with a storm.
///   The other 70% of days have no storm: the normal weather (the WeatherController's current weather) stays.
///
/// Sounds: each storm kind has its own slots (rain loop, wind loop, thunder clips, a start sound). Leave any
/// empty and it's just quiet (the rain and thunder fall back to what the RainController / LightningController have).
///
/// Put it next to the WeatherController (Tools > Weather > Add Weather Director To Scene). Other code can read
/// CurrentStorm / FogAmount, listen to StormStarted / StormEnded, or call StartStorm / StartFog / ClearWeather.
/// Tools > Weather has Play-mode buttons to start each weather now and to print today's forecast.
/// </summary>
[DefaultExecutionOrder(45)]
public class WeatherDirector : MonoBehaviour
{
    public enum Storm { None, Rain, DryThunder, Thunderstorm }

    [Serializable]
    public class StormSounds
    {
        [Tooltip("Rain sound while this storm rains (plays through the RainController, follows the rain's strength). Empty = the RainController's own clip.")]
        public AudioClip rainLoop;
        [Tooltip("Wind / storm ambience loop, fades in and out with the storm.")]
        public AudioClip windLoop;
        [Range(0f, 1f)] public float windVolume = 0.5f;
        [Tooltip("Thunder claps for this storm (one picked at random after each flash). Empty = the LightningController's own clips.")]
        public AudioClip[] thunderClips;
        [Tooltip("Played once when the storm begins (a first distant rumble, the first drops...).")]
        public AudioClip startSound;
        [Range(0f, 1f)] public float startVolume = 0.7f;
        [Tooltip("Played once as the storm clears.")]
        public AudioClip endSound;
        [Range(0f, 1f)] public float endVolume = 0.5f;
    }

    [Header("Day Length (minutes)")]
    [Tooltip("Set the DayNightCycle to these lengths when the game starts.")]
    public bool setDayNightLengths = true;
    [Min(0.1f)] public float dayMinutes = 20f;
    [Min(0.1f)] public float nightMinutes = 15f;

    [Header("Storms (one kind at most, once a day)")]
    [Range(0f, 1f)] public float stormChance = 0.30f;
    [Tooltip("Of the stormy days: how often each kind (relative weights).")]
    [Range(0f, 100f)] public float thunderstormWeight = 40f;
    [Range(0f, 100f)] public float rainWeight = 35f;
    [Range(0f, 100f)] public float dryThunderWeight = 25f;
    [Min(0.1f)] public float stormMinutes = 5f;
    [Tooltip("Seconds between lightning strikes in Dry Thunder (random between the two).")]
    public Vector2 dryThunderGap = new Vector2(30f, 40f);
    [Tooltip("Seconds between lightning strikes in a Thunderstorm.")]
    public Vector2 thunderstormGap = new Vector2(20f, 25f);
    [Tooltip("Seconds the sky takes to darken at the start and to clear at the end (inside the storm's minutes).")]
    [Range(5f, 120f)] public float stormBuildUpSeconds = 40f;

    [Header("Fog (morning and night)")]
    [Tooltip("Chance of fog each morning, and separately each night.")]
    [Range(0f, 1f)] public float fogChance = 0.35f;
    [Min(0.1f)] public float fogMinutes = 3f;
    [Tooltip("How much of the start of the day counts as morning (minutes). Morning fog starts and ends inside it.")]
    [Min(0.1f)] public float morningMinutes = 6f;
    [Range(5f, 90f)] public float fogFadeSeconds = 40f;
    [Tooltip("Fog thickness (exponential-squared density). 0.03 = you see about 60 m.")]
    [Range(0.001f, 0.1f)] public float fogDensity = 0.03f;
    public Color fogDayColor = new Color(0.74f, 0.77f, 0.8f);
    public Color fogNightColor = new Color(0.045f, 0.055f, 0.07f);

    [Header("Sounds")]
    public StormSounds rainSounds = new StormSounds();
    public StormSounds dryThunderSounds = new StormSounds();
    public StormSounds thunderstormSounds = new StormSounds();

    [Header("References (found automatically if empty)")]
    public WeatherController weather;
    public DayNightCycle dayNight;
    public DynamicSkyController sky;

    [Header("Read Only")]
    [SerializeField] private string forecast;

    public static WeatherDirector Instance { get; private set; }

    /// <summary>The storm happening now, from its first second (clouds starting to build) to its last.</summary>
    public Storm CurrentStorm { get; private set; }
    /// <summary>True while the current storm is clearing away (its last seconds).</summary>
    public bool StormClearing => clearing;

    /// <summary>How thick the morning / night fog is right now (0 none .. 1 full).</summary>
    public float FogAmount { get; private set; }
    public event Action<Storm> StormStarted;
    public event Action<Storm> StormEnded;

    // Today's plan, in seconds since dawn (or since the moment it was forced)
    Storm plannedStorm;
    float stormStart = -1f, stormEnd = -1f;
    float morningFogStart = -1f, nightFogStart = -1f;
    float forcedFogStart = -1f, forcedFogEnd = -1f;
    bool forcedStorm;                      // started by StartStorm: runs on real time, not the day clock
    Storm forcedKind;
    float forcedStormTime;
    int plannedDay = -1;
    WeatherType normalWeather = WeatherType.Cloudy;
    bool clearing;
    AudioClip defaultRainLoop;
    AudioClip[] defaultThunder;
    AudioSource windSource, oneShots;
    float windTarget;

    // ------------------------------------------------------------------ Setup

    void Awake()
    {
        Instance = this;
        if (weather == null) weather = GetComponent<WeatherController>();
        if (weather == null) weather = FindFirstObjectByType<WeatherController>();
        if (dayNight == null) dayNight = FindFirstObjectByType<DayNightCycle>();
        if (sky == null) sky = FindFirstObjectByType<DynamicSkyController>();
    }

    void Start()
    {
        if (weather == null) { Debug.LogWarning("WeatherDirector: no WeatherController in the scene, so no weather."); enabled = false; return; }
        if (dayNight == null) dayNight = FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);
        if (!Scheduled) Debug.Log("WeatherDirector: the day/night cycle is off, so no daily weather is planned. Manual weather (Tools > Weather) still works.");
        if (dayNight != null && setDayNightLengths) dayNight.SetDurations(dayMinutes, nightMinutes);

        weather.autoChangeWeather = false;                       // this decides the weather now
        normalWeather = IsStorm(weather.currentWeather) ? WeatherType.Cloudy : weather.currentWeather;
        if (weather.rain != null) defaultRainLoop = weather.rain.rainLoop;
        if (weather.lightning != null) defaultThunder = weather.lightning.thunderClips;

        windSource = gameObject.AddComponent<AudioSource>();
        windSource.loop = true;
        windSource.playOnAwake = false;
        windSource.spatialBlend = 0f;
        windSource.volume = 0f;
        oneShots = gameObject.AddComponent<AudioSource>();
        oneShots.playOnAwake = false;
        oneShots.spatialBlend = 0f;
    }

    // The weather works even before the director is added to the scene (just without sounds)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        SceneBoot.Every(AutoAdd);   // also for the map loaded from the main menu
        if (FindFirstObjectByType<WeatherDirector>() != null) return;
        var w = FindFirstObjectByType<WeatherController>();
        if (w == null) return;
        w.gameObject.AddComponent<WeatherDirector>();
        Debug.Log("WeatherDirector added for this run. To give the storms their sounds: Tools > Weather > Add Weather Director To Scene, then fill the Sounds slots.");
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Is the day/night cycle running (so the daily plan applies)? Off = only weather started by hand.</summary>
    bool Scheduled => dayNight != null && dayNight.isActiveAndEnabled;

    static bool IsStorm(WeatherType t) => t == WeatherType.Rain || t == WeatherType.DryThunder || t == WeatherType.Thunderstorm || t == WeatherType.Rainy;

    // ------------------------------------------------------------------ Planning the day

    void PlanDay(int day)
    {
        plannedDay = day;
        float length = dayNight.CycleLength;
        float dayLen = dayNight.DayLength;

        // Storm
        plannedStorm = Storm.None;
        stormStart = stormEnd = -1f;
        if (Random.value < stormChance)
        {
            float sum = Mathf.Max(0.0001f, thunderstormWeight + rainWeight + dryThunderWeight);
            float r = Random.value * sum;
            plannedStorm = r < thunderstormWeight ? Storm.Thunderstorm : r < thunderstormWeight + rainWeight ? Storm.Rain : Storm.DryThunder;
            float len = Mathf.Min(stormMinutes * 60f, length);
            stormStart = Random.Range(0f, length - len);          // over before the day ends (35 - 5 = first 30 minutes)
            stormEnd = stormStart + len;
        }

        // Fog: morning and night, each its own roll
        float fog = fogMinutes * 60f;
        float morning = Mathf.Min(morningMinutes * 60f, dayLen);
        morningFogStart = Random.value < fogChance ? Random.Range(0f, Mathf.Max(0f, morning - fog)) : -1f;
        nightFogStart = Random.value < fogChance ? Random.Range(dayLen, Mathf.Max(dayLen, length - fog)) : -1f;

        forecast = Forecast();
        Debug.Log("Weather, day " + (day + 1) + ": " + forecast);
    }

    string Forecast()
    {
        var sb = new StringBuilder();
        if (plannedStorm == Storm.None) sb.Append("no storm");
        else sb.Append(Name(plannedStorm)).Append(" at ").Append(Clock(stormStart)).Append(" for ").Append(Clock(stormEnd - stormStart));
        sb.Append("; morning fog: ").Append(morningFogStart >= 0f ? "at " + Clock(morningFogStart) : "no");
        sb.Append("; night fog: ").Append(nightFogStart >= 0f ? "at " + Clock(nightFogStart) : "no");
        sb.Append("  (times from dawn; night starts at ").Append(dayNight != null ? Clock(dayNight.DayLength) : "?").Append(")");
        return sb.ToString();
    }

    static string Name(Storm s) => s == Storm.Thunderstorm ? "thunderstorm with rain" : s == Storm.Rain ? "rain" : s == Storm.DryThunder ? "thunder and lightning (dry)" : "none";

    static string Clock(float seconds)
    {
        int s = Mathf.Max(0, Mathf.RoundToInt(seconds));
        return (s / 60) + ":" + (s % 60).ToString("00");
    }

    /// <summary>Today's plan as text (also shown in the inspector).</summary>
    public string TodaysForecast => forecast;

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        float t = -1f;                                           // -1: no day clock, nothing planned happens
        if (Scheduled)
        {
            if (dayNight.DayNumber != plannedDay)
            {
                // A new dawn: a storm still running (forced near the end of a day) is allowed to finish first
                if (CurrentStorm != Storm.None && !forcedStorm) EndStorm();
                PlanDay(dayNight.DayNumber);
            }
            t = dayNight.CycleTime;
        }

        // ---- Storm
        float buildUp = Mathf.Min(stormBuildUpSeconds, stormMinutes * 60f * 0.4f);
        AdoptLeftoverStorm();
        Storm want = Storm.None;
        float sinceStart = 0f, untilEnd = 0f;
        if (forcedStorm)
        {
            forcedStormTime += Time.deltaTime;
            float len = stormMinutes * 60f;
            if (forcedStormTime < len) { want = forcedKind; sinceStart = forcedStormTime; untilEnd = len - forcedStormTime; }
            else forcedStorm = false;
        }
        else if (plannedStorm != Storm.None && t >= stormStart && t < stormEnd)
        {
            want = plannedStorm;
            sinceStart = t - stormStart;
            untilEnd = stormEnd - t;
        }

        if (want != CurrentStorm)
        {
            if (CurrentStorm != Storm.None) EndStorm();
            if (want != Storm.None) BeginStorm(want, buildUp);
        }
        // Clear away in time: the sky is back to normal when the storm's minutes are up
        if (CurrentStorm != Storm.None && !clearing && untilEnd <= buildUp)
        {
            clearing = true;
            weather.transitionDuration = Mathf.Max(1f, untilEnd);
            weather.SetWeather(normalWeather);
            windTarget = 0f;
            var snd = Sounds(CurrentStorm);
            if (snd != null && snd.endSound != null) oneShots.PlayOneShot(snd.endSound, snd.endVolume);
        }

        // ---- Fog
        float fog = Mathf.Max(Envelope(t, morningFogStart), Envelope(t, nightFogStart));
        if (forcedFogEnd > 0f)
        {
            float now = Time.time;
            if (now >= forcedFogEnd) forcedFogStart = forcedFogEnd = -1f;
            else fog = Mathf.Max(fog, EnvelopeAt(now - forcedFogStart, forcedFogEnd - forcedFogStart));
        }
        FogAmount = fog;
        float dayF = sky != null ? sky.DayFactor : (dayNight != null && dayNight.IsNight ? 0f : 1f);
        weather.extraFogDensity = fogDensity * fog;
        weather.extraFogBlend = fog;
        weather.extraFogColor = Color.Lerp(fogNightColor, fogDayColor, dayF);

        // ---- Wind ambience
        if (windSource != null)
        {
            float speed = 1f / Mathf.Max(1f, buildUp);
            windSource.volume = Mathf.MoveTowards(windSource.volume, windTarget, speed * Time.deltaTime);
            if (windSource.volume <= 0.001f && windTarget <= 0f && windSource.isPlaying) windSource.Stop();
        }
    }

    float Envelope(float t, float start)
    {
        if (start < 0f) return 0f;
        return EnvelopeAt(t - start, fogMinutes * 60f);
    }

    float EnvelopeAt(float since, float length)
    {
        if (since < 0f || since >= length) return 0f;
        float fade = Mathf.Min(fogFadeSeconds, length * 0.4f);
        float a = Mathf.Clamp01(since / fade) * Mathf.Clamp01((length - since) / fade);
        return a * a * (3f - 2f * a);
    }

    void BeginStorm(Storm s, float buildUp)
    {
        CurrentStorm = s;
        clearing = false;
        weather.transitionDuration = buildUp;
        weather.SetWeather(s == Storm.Rain ? WeatherType.Rain : s == Storm.DryThunder ? WeatherType.DryThunder : WeatherType.Thunderstorm);

        if (weather.lightning != null)
        {
            if (s == Storm.DryThunder) weather.lightning.SetGap(dryThunderGap.x, dryThunderGap.y);
            else if (s == Storm.Thunderstorm) weather.lightning.SetGap(thunderstormGap.x, thunderstormGap.y);
            else weather.lightning.SetGap(-1f, -1f);
        }

        var snd = Sounds(s);
        if (weather.rain != null) weather.rain.rainLoop = snd.rainLoop != null ? snd.rainLoop : defaultRainLoop;
        if (weather.lightning != null) weather.lightning.thunderClips = snd.thunderClips != null && snd.thunderClips.Length > 0 ? snd.thunderClips : defaultThunder;
        if (snd.windLoop != null)
        {
            if (windSource.clip != snd.windLoop) { windSource.clip = snd.windLoop; windSource.Stop(); }
            if (!windSource.isPlaying) windSource.Play();
            windTarget = snd.windVolume;
        }
        else windTarget = 0f;
        if (snd.startSound != null) oneShots.PlayOneShot(snd.startSound, snd.startVolume);

        Debug.Log("Weather: " + Name(s) + " begins.");
        StormStarted?.Invoke(s);
    }

    void EndStorm()
    {
        Storm was = CurrentStorm;
        CurrentStorm = Storm.None;
        if (!clearing)
        {
            weather.transitionDuration = Mathf.Max(5f, stormBuildUpSeconds * 0.5f);
            weather.SetWeather(normalWeather);
        }
        if (weather.lightning != null) weather.lightning.SetGap(-1f, -1f);
        clearing = false;
        windTarget = 0f;
        Debug.Log("Weather: " + Name(was) + " is over.");
        StormEnded?.Invoke(was);
    }

    /// <summary>
    /// Storm weather that this director didn't start (a save made during a storm puts its weather straight back
    /// on the WeatherController when loaded) would never clear. Take it over as a storm with half its time left,
    /// so it gets its sounds and lightning, then clears away like any other.
    /// </summary>
    void AdoptLeftoverStorm()
    {
        if (CurrentStorm != Storm.None || forcedStorm || !IsStorm(weather.currentWeather)) return;
        WeatherType w = weather.currentWeather;
        forcedKind = w == WeatherType.Thunderstorm ? Storm.Thunderstorm : w == WeatherType.DryThunder ? Storm.DryThunder : Storm.Rain;
        forcedStorm = true;
        forcedStormTime = stormMinutes * 60f * 0.5f;
        Debug.Log("Weather: carrying on the " + Name(forcedKind) + " from the save; it clears in " + Clock(stormMinutes * 30f) + ".");
    }

    StormSounds Sounds(Storm s) => s == Storm.Rain ? rainSounds : s == Storm.DryThunder ? dryThunderSounds : thunderstormSounds;

    // ------------------------------------------------------------------ For testing and other code

    /// <summary>Start a storm now (lasts Storm Minutes). Replaces any storm already going.</summary>
    public void StartStorm(Storm s)
    {
        if (CurrentStorm != Storm.None) EndStorm();
        if (s == Storm.None) { ClearWeather(); return; }
        forcedKind = s;
        forcedStorm = true;
        forcedStormTime = 0f;
    }

    /// <summary>Fog now (lasts Fog Minutes).</summary>
    public void StartFog()
    {
        forcedFogStart = Time.time;
        forcedFogEnd = Time.time + fogMinutes * 60f;
    }

    /// <summary>Stop any storm and fog right away (back to the normal weather; today's plan is dropped).</summary>
    public void ClearWeather()
    {
        forcedStorm = false;
        if (CurrentStorm != Storm.None) EndStorm();
        plannedStorm = Storm.None;
        stormStart = stormEnd = -1f;
        morningFogStart = nightFogStart = -1f;
        forcedFogStart = forcedFogEnd = -1f;
        forecast = Forecast();
    }
}
