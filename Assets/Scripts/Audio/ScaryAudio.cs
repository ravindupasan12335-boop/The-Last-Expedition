using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Rare scary sounds on top of the area ambience (Resources/Audio/Scary/...). All have low chances, so they never spam:
///
///   Screams   a horror scream or a man screaming, far away in some direction (the man's scream was made distant:
///             duller and echoing off the trees). Only at night, in every area except the temple.
///   Sticks    someone stepping on sticks somewhere behind you. Only at night, only in the jungle, the facility
///             and the swamp (not on the beach, not in the temple).
///   Temple    ghost voices, a horror whoosh, a rising drone: only inside the temple, while its own long ambience
///             keeps playing.
///
/// Gaps are random between the two numbers (seconds). Tools > Audio > Scary Sounds plays each one now.
/// </summary>
public class ScaryAudio : MonoBehaviour
{
    public static bool Enabled = true;
    public static float Volume = 1f;
    public static float ScreamVolume = 0.5f;
    public static float SticksVolume = 0.75f;
    public static float TempleVolume = 0.6f;
    public static Vector2 ScreamGap = new Vector2(150f, 360f);        // night only
    public static Vector2 SticksGap = new Vector2(50f, 130f);
    public static Vector2 TempleGap = new Vector2(40f, 110f);

    const string F = "Scary/";

    static ScaryAudio instance;
    static bool hooked;
    float nextScream, nextSticks, nextTemple;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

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
        if (FindAnyObjectByType<Cube_Player_Movement>() == null) return;   // menus have no player: no scares there
        Sfx.Ensure();
        instance = new GameObject("Scary Audio").AddComponent<ScaryAudio>();
    }

    void Start()
    {
        nextScream = Time.time + Random.Range(ScreamGap.x, ScreamGap.y) * 0.5f;   // the first one a bit sooner
        nextSticks = Time.time + Random.Range(SticksGap.x, SticksGap.y);
        nextTemple = Time.time + Random.Range(TempleGap.x, TempleGap.y) * 0.5f;
    }

    void OnDestroy() { if (instance == this) instance = null; }

    void Update()
    {
        if (Time.deltaTime <= 0f) return;
        float now = Time.time;
        bool quiet = !Enabled || WaterAudio.HeadUnder || MenuHud.Covering || (SurvivalStats.Instance != null && SurvivalStats.Instance.IsDead);
        Vector3 ear = AreaAudio.ListenerPosition;
        float temple = AreaAudio.InTemple;
        float dark = NightClock.Darkness();

        if (now >= nextScream)
        {
            nextScream = now + Random.Range(ScreamGap.x, ScreamGap.y);
            if (!quiet && temple < 0.5f && dark > 0.6f) Scream(ear);   // night only, never in the temple
        }

        if (now >= nextSticks)
        {
            nextSticks = now + Random.Range(SticksGap.x, SticksGap.y);
            bool place = AreaAudio.InBeach < 0.5f && temple < 0.5f;        // jungle, facility, swamp
            if (!quiet && place && dark > 0.6f) Sticks(ear);
        }

        if (now >= nextTemple)
        {
            nextTemple = now + Random.Range(TempleGap.x, TempleGap.y);
            if (!quiet && temple > 0.6f) Temple(ear);
        }
    }

    static Vector3 Around(Vector3 ear, float min, float max, float height)
    {
        float a = Random.Range(0f, Mathf.PI * 2f), d = Random.Range(min, max);
        return ear + new Vector3(Mathf.Cos(a) * d, height, Mathf.Sin(a) * d);
    }

    /// <summary>A far-away scream from some direction.</summary>
    public static void Scream(Vector3 ear)
    {
        if (Sfx.Play(F + "Screams", Around(ear, 28f, 34f, 2f), Volume * ScreamVolume, 1f, 0.04f, 40f, 140f, 0.7f) != null)
            StoryVoice.HeardCreepy(true);   // Ethan reacts
    }

    /// <summary>Sticks snapping under someone's feet, somewhere behind the player.</summary>
    public static void Sticks(Vector3 ear)
    {
        Transform cam = Camera.main != null ? Camera.main.transform : null;
        Vector3 back = cam != null ? -cam.forward : Vector3.back;
        back.y = 0f;
        if (back.sqrMagnitude < 1e-4f) back = Vector3.back;
        Vector3 dir = Quaternion.Euler(0f, Random.Range(-70f, 70f), 0f) * back.normalized;
        Vector3 at = ear + dir * Random.Range(6f, 12f) + Vector3.down * 1.4f;
        if (Sfx.Play(F + "Sticks", at, Volume * SticksVolume, 1f, 0.06f, 3f, 35f) != null) StoryVoice.HeardCreepy(false);
        if (Random.value < 0.5f && instance != null) instance.StartCoroutine(SecondStep(at + dir * 0.7f));
    }

    static System.Collections.IEnumerator SecondStep(Vector3 at)
    {
        yield return new WaitForSeconds(Random.Range(0.6f, 1.1f));
        Sfx.Play(F + "Sticks", at, Volume * SticksVolume * 0.8f, 1f, 0.06f, 3f, 35f);
    }

    /// <summary>A ghost voice / whoosh / rising drone somewhere in the temple near the player.</summary>
    public static void Temple(Vector3 ear)
    {
        Sfx.Play(F + "Temple", Around(ear, 4f, 12f, 1f), Volume * TempleVolume, 1f, 0.05f, 6f, 40f, 0.6f);
    }
}
