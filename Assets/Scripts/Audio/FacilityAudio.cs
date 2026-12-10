using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Research facility sounds (Resources/Audio/Facility/...), all driven by the radio quest:
///
///   Oil            pouring the gasoline into the generator. The quest step is instant (one click), so it is the
///                  short last part of the pour: the final drops and the high note of a full tank.
///   Radio/Static   once the radio is repaired (tuned), it crackles with static every now and then, at the radio.
///   Wire/Spark     the live wires (after the generator starts): every few seconds an end spits sparks. Each spark
///                  in the sound throws a burst of the end's spark particles at that exact moment (One_Spark = one
///                  burst, Three_Sparks = three...). Also the shock sound when you touch a wire.
///   Wire/Leak      the continuous crackle of current leaking at each live end (LiveWire's hum slot, looping).
///
/// Nothing to set up: it fills LiveWire's empty Zap / Hum slots before the wires start, and listens to
/// RadioQuest.Progress. Test: Tools > Audio > Facility.
/// </summary>
public class FacilityAudio : MonoBehaviour
{
    public static bool Enabled = true;
    public static float Volume = 1f;
    public static float OilVolume = 0.9f;
    public static float StaticVolume = 0.7f;
    public static float SparkVolume = 0.8f;
    /// <summary>Seconds between bursts of radio static (random in this range).</summary>
    public static Vector2 StaticGap = new Vector2(20f, 60f);
    /// <summary>Seconds between sparks at one wire end (random in this range).</summary>
    public static Vector2 SparkGap = new Vector2(2.5f, 8f);
    /// <summary>Sparks are only made this close to the player (metres).</summary>
    public static float SparkRange = 30f;
    public static int ParticlesPerSpark = 14;

    const string F = "Facility/";

    static FacilityAudio instance;
    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; onsets.Clear(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ready();
        FillWires();
        if (hooked) return;
        hooked = true;
        SceneManager.sceneLoaded += (s, m) => { if (Application.isPlaying) { Ready(); FillWires(); } };
    }

    static void Ready()
    {
        if (instance != null || !Application.isPlaying) return;
        Sfx.Ensure();
        instance = new GameObject("Facility Audio").AddComponent<FacilityAudio>();
    }

    public static void Ensure() { if (Application.isPlaying) Ready(); }

    // Runs after the scene loads, before the wires' Start (which builds the hum sources from humSound)
    static void FillWires()
    {
        AudioClip leak = SoundBank.Count(F + "Wire/Leak") > 0 ? SoundBank.Pick(F + "Wire/Leak") : null;
        AudioClip zap = SoundBank.Count(F + "Wire/Spark") > 0 ? SoundBank.Clips(F + "Wire/Spark")[0] : null;   // Spark_1: one big spark
        foreach (var w in FindObjectsByType<LiveWire>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (w.humSound == null) w.humSound = leak;
            if (w.zapSound == null) w.zapSound = zap;
        }
    }

    void OnEnable() => RadioQuest.Progress += OnQuest;
    void OnDisable() => RadioQuest.Progress -= OnQuest;
    void OnDestroy() { if (instance == this) instance = null; }

    void OnQuest(string key)
    {
        if (!Enabled) return;
        if (key == RadioQuest.GeneratorFueled) Oil();
    }

    /// <summary>The gasoline pour (at the generator).</summary>
    public static void Oil()
    {
        Sfx.Play(F + "Oil", StepPosition(RadioQuest.GeneratorFueled, RadioQuest.GeneratorStarted), Volume * OilVolume, 1f, 0.03f, 2f, 20f);
    }

    // ------------------------------------------------------------------ Every frame

    float nextStatic = -1f, nextWireSearch;
    readonly List<LiveWire> wires = new List<LiveWire>();
    readonly Dictionary<Transform, float> nextSpark = new Dictionary<Transform, float>();

    void Update()
    {
        if (!Enabled || Time.deltaTime <= 0f) return;
        Vector3 ear = AreaAudio.ListenerPosition;

        // ---- Radio static after the radio works
        if (RadioQuest.IsDone(RadioQuest.RadioTuned))
        {
            if (nextStatic < 0f) nextStatic = Time.time + Random.Range(4f, 10f);
            if (Time.time >= nextStatic)
            {
                nextStatic = Time.time + Random.Range(StaticGap.x, Mathf.Max(StaticGap.x, StaticGap.y));
                Vector3 radio = StepPosition(RadioQuest.RadioTuned, RadioQuest.ScriptRead);
                if ((radio - ear).sqrMagnitude < 40f * 40f) Static(radio);
            }
        }

        // ---- Sparks at the live wire ends
        if (Time.time >= nextWireSearch)
        {
            nextWireSearch = Time.time + 5f;
            wires.Clear();
            wires.AddRange(FindObjectsByType<LiveWire>(FindObjectsSortMode.None));
        }
        foreach (var w in wires)
        {
            if (w == null || !w.IsLive || w.ends == null) continue;
            foreach (Transform end in w.ends)
            {
                if (end == null) continue;
                if (!nextSpark.TryGetValue(end, out float t)) { nextSpark[end] = Time.time + Random.Range(0.5f, SparkGap.y); continue; }
                if (Time.time < t) continue;
                nextSpark[end] = Time.time + Random.Range(SparkGap.x, Mathf.Max(SparkGap.x, SparkGap.y));
                if ((end.position - ear).sqrMagnitude > SparkRange * SparkRange) continue;
                Spark(end);
            }
        }
    }

    public static void Static(Vector3 at)
    {
        if (!Enabled) return;
        Sfx.Play(F + "Radio/Static", at, Volume * StaticVolume, 1f, 0.04f, 2f, 30f);
    }

    /// <summary>A spark sound at this wire end, with a particle burst on every spark you hear in it.</summary>
    public static void Spark(Transform end)
    {
        if (!Enabled || end == null) return;
        AudioSource a = Sfx.Play(F + "Wire/Spark", end.position, Volume * SparkVolume, 1f, 0.05f, 1.5f, 25f);
        if (a == null || a.clip == null) return;
        Ensure();
        if (instance != null) instance.StartCoroutine(Bursts(end, Onsets(a.clip), a.pitch));
    }

    static IEnumerator Bursts(Transform end, List<float> at, float pitch)
    {
        float t0 = Time.time;
        foreach (float s in at)
        {
            float wait = s / Mathf.Max(0.1f, pitch) - (Time.time - t0);
            if (wait > 0f) yield return new WaitForSeconds(wait);
            if (end == null) yield break;
            foreach (ParticleSystem ps in end.GetComponentsInChildren<ParticleSystem>()) ps.Emit(ParticlesPerSpark);
        }
    }

    // Where each spark starts in a clip (seconds): sharp rises in loudness, at least 0.12 s apart. Worked out once.
    static readonly Dictionary<AudioClip, List<float>> onsets = new Dictionary<AudioClip, List<float>>();
    static List<float> Onsets(AudioClip clip)
    {
        if (onsets.TryGetValue(clip, out var list)) return list;
        list = new List<float>();
        int ch = Mathf.Max(1, clip.channels);
        var data = new float[clip.samples * ch];
        if (clip.loadState == AudioDataLoadState.Loaded && clip.GetData(data, 0))
        {
            int win = Mathf.Max(1, clip.frequency / 100);                // 10 ms
            int n = clip.samples / win;
            var e = new float[n];
            float peak = 1e-6f;
            for (int i = 0; i < n; i++)
            {
                float m = 0f;
                for (int j = i * win * ch; j < (i + 1) * win * ch && j < data.Length; j++) m = Mathf.Max(m, Mathf.Abs(data[j]));
                e[i] = m; peak = Mathf.Max(peak, m);
            }
            float thr = peak * 0.25f, lastOn = -1f;
            for (int i = 1; i < n; i++)
                if (e[i] >= thr && e[i - 1] < thr && (lastOn < 0f || i * 0.01f - lastOn > 0.12f)) { lastOn = i * 0.01f; list.Add(lastOn); }
        }
        if (list.Count == 0) list.Add(0f);
        onsets[clip] = list;
        return list;
    }

    // The position of a radio-quest step (the generator, the radio). Falls back to the facility's middle.
    static Vector3 StepPosition(params string[] keys)
    {
        var steps = FindObjectsByType<RadioRepairStep>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (string k in keys)
            foreach (var s in steps)
                if (s.key == k) return s.transform.position;
        return AreaAudio.ListenerPosition;
    }
}
