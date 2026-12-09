using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays one-shot sounds from SoundBank folders, in the world (3D) or flat (2D), with a little random pitch so
/// repeats never sound identical. Uses a pool of AudioSources, so there is nothing to set up and no
/// AudioSource per object.
///
///   Sfx.Play("Water/Splash/Medium", position, 0.8f);   // a random splash at that spot
///   Sfx.Play2D("Water/Bubbles/Short", 0.5f);           // in your head (breath bubbles)
///
/// Also owns the "under water" muffle: a low-pass filter on the AudioListener, so every sound in the game is
/// muffled while the camera is under water (WaterAudio sets Muffle).
/// </summary>
public class Sfx : MonoBehaviour
{
    /// <summary>Volume of every sound played through Sfx.</summary>
    public static float MasterVolume = 1f;
    /// <summary>0 = clear, 1 = fully muffled (under water). Smoothed.</summary>
    public static float Muffle;

    const int PoolSize = 32;

    class Voice
    {
        public AudioSource src;
        public float started, stopAt = -1f, fade, startVolume;
    }

    static Sfx instance;
    readonly List<Voice> voices = new List<Voice>();
    AudioListener listener;
    AudioLowPassFilter lowPass;
    float nextListenerFind, muffleNow;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; Muffle = 0f; }

    static Sfx Ready()
    {
        if (instance != null) return instance;
        if (!Application.isPlaying) return null;
        var go = new GameObject("Sfx Pool");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<Sfx>();
        return instance;
    }

    /// <summary>Make sure the pool exists (it also keeps the under-water muffle running).</summary>
    public static void Ensure() => Ready();

    // ------------------------------------------------------------------ Playing

    /// <summary>
    /// A random clip from <paramref name="folder"/> at <paramref name="at"/>. Heard fully within
    /// <paramref name="minDistance"/> metres, fading out to nothing at <paramref name="maxDistance"/>.
    /// <paramref name="spatial"/> 1 = fully placed in the world, 0 = flat (same in both ears).
    /// Returns the AudioSource playing it (or null).
    /// </summary>
    public static AudioSource Play(string folder, Vector3 at, float volume = 1f, float pitch = 1f, float pitchJitter = 0.06f,
                                   float minDistance = 2f, float maxDistance = 40f, float spatial = 1f)
    {
        AudioClip clip = SoundBank.Pick(folder);
        return clip == null ? null : PlayClip(clip, at, volume, pitch, pitchJitter, minDistance, maxDistance, spatial);
    }

    /// <summary>A random clip from <paramref name="folder"/>, flat (not placed in the world).</summary>
    public static AudioSource Play2D(string folder, float volume = 1f, float pitch = 1f, float pitchJitter = 0.05f)
    {
        AudioClip clip = SoundBank.Pick(folder);
        if (clip == null) return null;
        Vector3 at = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        return PlayClip(clip, at, volume, pitch, pitchJitter, 1f, 50f, 0f);
    }

    public static AudioSource PlayClip(AudioClip clip, Vector3 at, float volume, float pitch, float pitchJitter,
                                       float minDistance, float maxDistance, float spatial)
    {
        if (clip == null || volume <= 0.001f) return null;
        Sfx s = Ready();
        if (s == null) return null;
        Voice v = s.FreeVoice();
        AudioSource a = v.src;
        a.transform.position = at;
        a.clip = clip;
        a.volume = Mathf.Clamp01(volume * MasterVolume);
        a.pitch = Mathf.Clamp(pitch * (1f + Random.Range(-pitchJitter, pitchJitter)), 0.3f, 3f);
        a.spatialBlend = Mathf.Clamp01(spatial);
        a.minDistance = Mathf.Max(0.1f, minDistance);
        a.maxDistance = Mathf.Max(a.minDistance + 0.5f, maxDistance);
        a.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff(a.minDistance / a.maxDistance));
        a.Play();
        v.started = Time.time;
        v.stopAt = -1f;
        v.startVolume = a.volume;
        return a;
    }

    /// <summary>Fade this pooled sound out over <paramref name="fade"/> seconds, starting <paramref name="after"/> seconds from now.</summary>
    public static void StopAfter(AudioSource src, float after, float fade = 0.5f)
    {
        if (src == null || instance == null) return;
        foreach (var v in instance.voices)
            if (v.src == src) { v.stopAt = Time.time + after; v.fade = Mathf.Max(0.01f, fade); v.startVolume = SoundControl.BaseVolume(src); }
    }

    // Full volume up to minDistance, then a natural (roughly 1/distance) drop that reaches 0 at maxDistance
    internal static AnimationCurve Rolloff(float m)
    {
        m = Mathf.Clamp(m, 0.001f, 0.9f);
        var c = new AnimationCurve();
        c.AddKey(0f, 1f);
        c.AddKey(m, 1f);
        float span = 1f - m;
        c.AddKey(m + span * 0.15f, 0.5f);
        c.AddKey(m + span * 0.4f, 0.2f);
        c.AddKey(m + span * 0.7f, 0.06f);
        c.AddKey(1f, 0f);
        return c;
    }

    Voice FreeVoice()
    {
        foreach (var v in voices)
            if (v.src != null && !v.src.isPlaying) return v;
        if (voices.Count < PoolSize)
        {
            var go = new GameObject("Sfx Voice " + voices.Count);
            go.transform.SetParent(transform, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = false;
            a.dopplerLevel = 0f;
            a.rolloffMode = AudioRolloffMode.Custom;
            var nv = new Voice { src = a };
            voices.Add(nv);
            return nv;
        }
        // All busy: take over the one that has played the longest
        Voice oldest = voices[0];
        foreach (var v in voices) if (v.started < oldest.started) oldest = v;
        oldest.src.Stop();
        return oldest;
    }

    // ------------------------------------------------------------------ Every frame

    void Update()
    {
        float now = Time.time;
        foreach (var v in voices)
        {
            if (v.stopAt < 0f || v.src == null || !v.src.isPlaying) continue;
            if (now < v.stopAt) continue;
            float k = 1f - (now - v.stopAt) / v.fade;
            if (k <= 0f) { v.src.Stop(); v.stopAt = -1f; }
            else v.src.volume = v.startVolume * k;
        }

        // Under-water muffle on the listener: every sound in the game goes dull
        muffleNow = Mathf.MoveTowards(muffleNow, Mathf.Clamp01(Muffle), Time.unscaledDeltaTime * 4f);
        if ((listener == null || !listener.isActiveAndEnabled) && Time.unscaledTime >= nextListenerFind)
        {
            nextListenerFind = Time.unscaledTime + 1f;
            listener = FindFirstObjectByType<AudioListener>();
            lowPass = null;
            if (listener != null)
            {
                lowPass = listener.GetComponent<AudioLowPassFilter>();
                if (lowPass == null)
                {
                    lowPass = listener.gameObject.AddComponent<AudioLowPassFilter>();
                    lowPass.hideFlags = HideFlags.DontSave;
                }
                lowPass.lowpassResonanceQ = 1f;
            }
        }
        if (lowPass != null)
        {
            lowPass.enabled = muffleNow > 0.01f;
            lowPass.cutoffFrequency = Mathf.Lerp(22000f, 750f, Mathf.Pow(muffleNow, 0.5f));
        }
    }
}
