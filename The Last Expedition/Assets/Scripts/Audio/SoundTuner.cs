using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Applies the Sound Settings to every AudioSource that plays, every frame, after all other scripts. It remembers
/// the volume / pitch / distances each script gave its source and puts the settings on top of those, so the
/// scripts keep working as before (fades, loops...). Does nothing while there is no Sound Settings tree.
/// </summary>
[DefaultExecutionOrder(32000)]
public class SoundTuner : MonoBehaviour
{
    class Track
    {
        public bool init, wasPlaying;
        public AudioClip clip;
        public float baseVol, basePitch, baseMin, baseMax, baseSpatial;
        public float lastVol, lastPitch, lastMin, lastMax, lastSpatial, lastTime, rand;
    }

    static SoundTuner instance;
    static readonly Dictionary<AudioSource, Track> tracks = new Dictionary<AudioSource, Track>();
    static readonly List<AudioSource> dead = new List<AudioSource>();
    float nextCleanup;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { tracks.Clear(); instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("Sound Tuner") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(go);
        instance = go.AddComponent<SoundTuner>();
    }

    public static float BaseVolume(AudioSource src)
    {
        if (src != null && tracks.TryGetValue(src, out Track t) && t.init && Mathf.Abs(src.volume - t.lastVol) < 1e-5f) return t.baseVol;
        return src != null ? src.volume : 0f;
    }

    void LateUpdate()
    {
        if (!SoundControl.Active) return;
        foreach (AudioSource src in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
        {
            if (!tracks.TryGetValue(src, out Track t))
            {
                if (!src.isPlaying) continue;
                t = new Track();
                tracks[src] = t;
            }
            Apply(src, t);
        }
        if (Time.unscaledTime >= nextCleanup)
        {
            nextCleanup = Time.unscaledTime + 3f;
            dead.Clear();
            foreach (var s in tracks.Keys) if (s == null) dead.Add(s);
            foreach (var s in dead) tracks.Remove(s);
        }
    }

    static void Apply(AudioSource src, Track t)
    {
        AudioClip clip = src.clip;
        bool playing = src.isPlaying;
        if (clip == null || !playing) { t.wasPlaying = false; return; }

        // what the scripts set (anything that is not what we wrote last time)
        if (!t.init)
        {
            t.init = true;
            t.baseVol = src.volume; t.basePitch = src.pitch; t.baseMin = src.minDistance; t.baseMax = src.maxDistance; t.baseSpatial = src.spatialBlend;
        }
        else
        {
            if (Mathf.Abs(src.volume - t.lastVol) > 1e-5f) t.baseVol = src.volume;
            if (Mathf.Abs(src.pitch - t.lastPitch) > 1e-5f) t.basePitch = src.pitch;
            if (Mathf.Abs(src.minDistance - t.lastMin) > 1e-4f) t.baseMin = src.minDistance;
            if (Mathf.Abs(src.maxDistance - t.lastMax) > 1e-4f) t.baseMax = src.maxDistance;
            if (Mathf.Abs(src.spatialBlend - t.lastSpatial) > 1e-5f) t.baseSpatial = src.spatialBlend;
        }

        SoundControl.Tune tune = SoundControl.For(clip);
        bool started = !t.wasPlaying || clip != t.clip || src.time + 0.05f < t.lastTime;
        if (started) t.rand = tune.pitchRandomness > 0f ? Random.Range(-tune.pitchRandomness, tune.pitchRandomness) : 0f;
        t.clip = clip;
        t.wasPlaying = true;
        t.lastTime = src.time;

        src.volume = tune.mute ? 0f : Mathf.Clamp01(t.baseVol * tune.volume);
        src.pitch = Mathf.Clamp(t.basePitch * tune.pitch * (1f + t.rand), 0.05f, 3f);
        float min = Mathf.Max(0.05f, t.baseMin * tune.range);
        src.minDistance = min;
        src.maxDistance = Mathf.Max(min + 0.1f, t.baseMax * tune.range);
        float sp = tune.spatial >= 0f ? Mathf.Lerp(t.baseSpatial, 1f, tune.spatial) : Mathf.Lerp(t.baseSpatial, 0f, -tune.spatial);
        src.spatialBlend = sp;

        t.lastVol = src.volume; t.lastPitch = src.pitch; t.lastMin = src.minDistance; t.lastMax = src.maxDistance; t.lastSpatial = src.spatialBlend;
    }
}
