using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The background music. Music Sound Areas ask for their track (Request) and give it back (Release);
/// the highest priority (newest on a tie) plays, the change is a crossfade. Made by itself when first used.
/// </summary>
public class SoundMusic : MonoBehaviour
{
    class Ask { public Object owner; public AudioClip clip; public float volume; public int priority; public int order; }

    static SoundMusic instance;
    static int counter;
    readonly List<Ask> asks = new List<Ask>();
    AudioSource a, b;           // a = current, b = fading out
    float fadeSeconds = 2f, aTarget;
    Ask playing;

    /// <summary>Master music volume (0-1), saved.</summary>
    public static float MusicVolume
    {
        get => PlayerPrefs.GetFloat("TLE.MusicVolume", 1f);
        set => PlayerPrefs.SetFloat("TLE.MusicVolume", Mathf.Clamp01(value));
    }

    public static AudioClip Current => instance != null && instance.playing != null ? instance.playing.clip : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; counter = 0; }

    static SoundMusic Instance
    {
        get
        {
            if (instance != null) return instance;
            var go = new GameObject("Background Music");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SoundMusic>();
            instance.a = instance.MakeSource();
            instance.b = instance.MakeSource();
            return instance;
        }
    }

    AudioSource MakeSource()
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false; s.loop = true; s.spatialBlend = 0f; s.volume = 0f; s.ignoreListenerPause = true; s.priority = 15;
        return s;
    }

    public static void Request(Object owner, AudioClip clip, float volume, int priority, float fade)
    {
        if (owner == null) return;
        var m = Instance;
        m.asks.RemoveAll(x => x.owner == owner);
        m.asks.Add(new Ask { owner = owner, clip = clip, volume = volume, priority = priority, order = ++counter });
        m.fadeSeconds = Mathf.Max(0.01f, fade);
        m.Choose();
    }

    public static void Release(Object owner, float fade)
    {
        if (instance == null) return;
        instance.asks.RemoveAll(x => x.owner == owner || x.owner == null);
        instance.fadeSeconds = Mathf.Max(0.01f, fade);
        instance.Choose();
    }

    void Choose()
    {
        Ask best = null;
        foreach (Ask x in asks)
            if (best == null || x.priority > best.priority || (x.priority == best.priority && x.order > best.order)) best = x;
        if (best != null && playing != null && best.clip == playing.clip) { playing = best; aTarget = best.volume; return; }
        playing = best;
        // Crossfade: the current source becomes the fading one.
        (a, b) = (b, a);
        a.Stop();
        a.clip = best != null ? best.clip : null;
        a.volume = 0f;
        aTarget = best != null ? best.volume : 0f;
        if (a.clip != null) a.Play();
    }

    void Update()
    {
        float step = Time.unscaledDeltaTime / fadeSeconds;
        float master = MusicVolume;
        a.volume = Mathf.MoveTowards(a.volume, aTarget * master, step);
        b.volume = Mathf.MoveTowards(b.volume, 0f, step);
        if (b.isPlaying && b.volume <= 0f) b.Stop();
    }
}
