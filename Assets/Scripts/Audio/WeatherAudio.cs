using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Weather sounds (Resources/Audio/Weather/...):
///
///   Rain/Outside     rain while you stand in the open (follows the visible rain's strength)
///   Rain/Shelter     the same rain heard from under a roof / anything covering your head. Walking in or out
///                    crossfades smoothly between the two (Shelter Fade Seconds), never a jump.
///   Thunder/Outside  one clap after each lightning strike when you are in the open (10 claps, random)
///   Thunder/Shelter  the muffled version when you are under a roof. Decided when each clap starts: a clap that
///                    already started outside keeps playing when you run under a roof, the next one is the roofed one.
///   SandGust         the sand-gust wind, with the SandWind particles (only where the sand blows).
///
/// A thunderstorm = the rain and the thunder together. Thunder is timed from the flash itself (not from the end of
/// the flicker) with the sound-travel delay of the bolt's distance kept short, so the clap lands with the light.
///
/// "Under a roof" is the same check the game uses for "Sheltered from the rain" (RainExposure on the player:
/// built shelters + anything solid above the head), so the sound always agrees with it.
/// The RainController's own rain loop is muted while this plays the rain. Tools > Audio > Weather Sound Status.
/// </summary>
[DefaultExecutionOrder(63)]
public class WeatherAudio : MonoBehaviour
{
    public static bool Enabled = true;
    public static float Volume = 1f;
    public static float RainVolume = 0.8f;
    public static float ShelterRainVolume = 0.85f;
    public static float ThunderVolume = 0.9f;
    public static float ShelterThunderVolume = 0.9f;
    public static float SandGustVolume = 0.55f;
    /// <summary>Seconds the rain takes to change between the open-air and the under-a-roof sound.</summary>
    public static float ShelterFadeSeconds = 1.5f;
    /// <summary>Seconds between the flash and the clap for the nearest (x) and farthest (y) bolts.</summary>
    public static Vector2 ThunderDelay = new Vector2(0.12f, 0.9f);

    const string F = "Weather/";

    /// <summary>0 = in the open .. 1 = under a roof (smoothed).</summary>
    public static float Sheltered { get; private set; }
    public static bool UnderRoof { get; private set; }
    public static float RainHeard { get; private set; }
    public static string LastThunder { get; private set; } = "-";
    public static float GustHeard { get; private set; }

    static WeatherAudio instance;
    static bool hooked;

    AmbienceBed rainOut, rainIn;
    AudioSource thunder, gust;
    RainController rainCtl;
    RainExposure exposure;
    float nextSearch, nextRoofCheck, gustVol;
    bool wasBlowing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; Sheltered = 0f; UnderRoof = false; RainHeard = 0f; GustHeard = 0f; LastThunder = "-"; }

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
        instance = new GameObject("Weather Audio").AddComponent<WeatherAudio>();
    }

    /// <summary>Make sure it is running (test menus).</summary>
    public static void Ensure() { if (Application.isPlaying) Ready(); }

    void Awake()
    {
        rainOut = new AmbienceBed(transform, "Rain Outside", F + "Rain/Outside");
        rainIn = new AmbienceBed(transform, "Rain Shelter", F + "Rain/Shelter");
        thunder = Source("Thunder", false);
        gust = Source("Sand Gust", true);
    }

    AudioSource Source(string n, bool loop)
    {
        var go = new GameObject(n);
        go.transform.SetParent(transform, false);
        var a = go.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.loop = loop;
        a.spatialBlend = 0f;
        a.dopplerLevel = 0f;
        a.priority = 30;
        return a;
    }

    void OnEnable() => LightningController.ThunderOverride = OnLightning;
    void OnDisable()
    {
        if (LightningController.ThunderOverride == (System.Func<float, bool>)OnLightning) LightningController.ThunderOverride = null;
        RainController.ExternalAudio = false;
    }
    void OnDestroy() { if (instance == this) instance = null; }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (Time.unscaledTime >= nextSearch)
        {
            nextSearch = Time.unscaledTime + 2f;
            if (rainCtl == null) rainCtl = FindAnyObjectByType<RainController>();
            if (exposure == null)
            {
                var p = FindAnyObjectByType<Cube_Player_Movement>();
                if (p != null) exposure = p.GetComponent<RainExposure>();
            }
        }

        // ---- Under a roof?
        if (Time.time >= nextRoofCheck)
        {
            nextRoofCheck = Time.time + 0.2f;
            UnderRoof = exposure != null ? exposure.IsSheltered : RoofAbove(Ear());
        }
        Sheltered = Mathf.MoveTowards(Sheltered, UnderRoof ? 1f : 0f, dt / Mathf.Max(0.05f, ShelterFadeSeconds));

        // ---- Rain: open air <-> roofed, equal-power crossfade
        bool haveRain = SoundBank.Count(F + "Rain/Outside") > 0;
        RainController.ExternalAudio = Enabled && haveRain;
        float rain = rainCtl != null && rainCtl.isActiveAndEnabled ? rainCtl.VisibleIntensity : 0f;
        RainHeard = Enabled ? rain : 0f;
        float on = Enabled && rain > 0.01f ? 1f : 0f;
        float curve = Mathf.Pow(rain, 0.8f);
        rainOut.target = rainIn.target = on;
        rainOut.volume = Volume * RainVolume * curve * Mathf.Cos(Sheltered * Mathf.PI * 0.5f);
        rainIn.volume = Volume * ShelterRainVolume * curve * Mathf.Sin(Sheltered * Mathf.PI * 0.5f);
        rainOut.Tick(dt, 0f);
        rainIn.Tick(dt, 0f);

        // ---- Sand gust: with the SandWind gust, only where its sand blows
        bool blowing = SandWind.IsBlowing;
        if (blowing && !wasBlowing && SoundBank.Count(F + "SandGust") > 0)
        {
            gust.clip = SoundBank.Pick(F + "SandGust");
            gust.time = 0f;                                                  // the clip's first surge with the gust's rise
            gust.Play();
        }
        wasBlowing = blowing;
        Vector3 ear = Ear();
        float sand = Mathf.Max(SandWind.SandAt(ear), AreaAudio.Inside(AreaAudio.Area.Beach, ear));
        float want = Enabled ? Mathf.Clamp01(SandWind.Strength) * Mathf.Clamp01(sand * 1.5f) * (1f - 0.6f * Sheltered) : 0f;
        gustVol = Mathf.MoveTowards(gustVol, want, dt * 0.6f);
        GustHeard = gustVol;
        gust.volume = gustVol * Volume * SandGustVolume;
        if (gust.isPlaying && gustVol <= 0.001f && !blowing) gust.Stop();
    }

    static Transform listenerT;
    static Vector3 Ear()
    {
        if (listenerT == null)
        {
            var l = FindAnyObjectByType<AudioListener>();
            listenerT = l != null ? l.transform : Camera.main != null ? Camera.main.transform : null;
        }
        return listenerT != null ? listenerT.position : Vector3.zero;
    }

    /// <summary>Anything solid above this point (only used when the player has no RainExposure).</summary>
    public static bool RoofAbove(Vector3 p)
    {
        if (ShelterObject.IsSheltered(p)) return true;
        foreach (RaycastHit h in Physics.RaycastAll(p + Vector3.up * 0.3f, Vector3.up, 25f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.GetComponentInParent<Cube_Player_Movement>() != null) continue;
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue;
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ Thunder

    // Called by the LightningController the moment a strike starts. distance = the bolt's distance in metres, or -1 for
    // a flash inside the clouds. Returns false (= let the LightningController play its own clip) when we have none.
    bool OnLightning(float distance)
    {
        if (!Enabled || SoundBank.Count(F + "Thunder/Outside") == 0) return false;
        float near = distance < 0f ? Random.Range(0.3f, 0.9f) : Mathf.InverseLerp(250f, 850f, distance);
        float delay = Mathf.Lerp(ThunderDelay.x, ThunderDelay.y, near);
        StartCoroutine(Clap(delay, Mathf.Lerp(1f, 0.75f, near)));
        return true;
    }

    IEnumerator Clap(float delay, float loud)
    {
        yield return new WaitForSeconds(delay);
        if (!Enabled) yield break;
        bool roofed = UnderRoof && SoundBank.Count(F + "Thunder/Shelter") > 0;     // decided now: this clap stays what it is
        string folder = F + (roofed ? "Thunder/Shelter" : "Thunder/Outside");
        AudioClip clip = SoundBank.Pick(folder);
        if (clip == null) yield break;
        LastThunder = clip.name;
        float vol = Volume * loud * (roofed ? ShelterThunderVolume : ThunderVolume);
        SoundControl.PlayOneShot(thunder, clip, vol, Random.Range(0.95f, 1.04f));
    }

    /// <summary>A clap right now (test menu): roofed or not by where you stand.</summary>
    public static void TestThunder()
    {
        Ensure();
        if (instance != null) instance.StartCoroutine(instance.Clap(0f, 1f));
    }
}
