using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One node of the "Sound Settings" tree in the Hierarchy. The tree mirrors the sound folders:
///
///   Sound Settings (All Sounds)
///     Animals
///       Leopard
///         Attack      &lt;- the sounds themselves (Resources/Audio/Animals/Leopard/Attack)
///         Hurt ...
///     Ambience ...
///     Other Sounds    &lt;- every sound that is not from Resources/Audio (Inspector clips on other scripts)
///
/// Every setting multiplies down the tree: Animals volume 0.5 and Leopard volume 0.8 = leopard sounds at 0.4.
/// Works in Play mode while the sounds play (also on sounds that are already playing). Changes made in Play mode
/// are kept when you stop (save the scene afterwards).
///
/// Make or update the tree: Tools > Audio > Sound Settings In Scene (Play mode makes one by itself if missing).
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Audio/Sound Control")]
public class SoundControl : MonoBehaviour
{
    public const string OtherFolder = "Other";

    [Tooltip("The sound folder under Resources/Audio this node controls (empty = all sounds, \"Other\" = sounds not from there).")]
    public string folder = "";

    [Tooltip("Silence these sounds.")]
    public bool mute;
    [Tooltip("Hear ONLY the soloed sounds (everything else is muted while any node is soloed). Handy for testing one sound.")]
    public bool solo;

    [Tooltip("Loudness. 1 = as made, 0.5 = half, 2 = twice (as far as the sound allows).")]
    [Range(0f, 2f)] public float volume = 1f;
    [Tooltip("Higher = higher and faster, lower = deeper and slower. 1 = as made.")]
    [Range(0.25f, 2.5f)] public float pitch = 1f;
    [Tooltip("Extra random pitch on every play, so repeated sounds are not identical. 0.1 = up to 10% higher or lower.")]
    [Range(0f, 0.5f)] public float pitchRandomness = 0f;
    [Tooltip("How far away you can hear them. 2 = heard twice as far, 0.5 = only half as far.")]
    [Range(0.1f, 4f)] public float hearingRange = 1f;
    [Tooltip("How placed in the world they sound. -1 = flat (same in both ears, like music), 0 = as made, +1 = fully in the world.")]
    [Range(-1f, 1f)] public float spatial = 0f;

    public bool IsDefault => !mute && !solo && volume == 1f && pitch == 1f && pitchRandomness == 0f && hearingRange == 1f && spatial == 0f;

    public void ResetValues()
    {
        mute = solo = false;
        volume = pitch = hearingRange = 1f;
        pitchRandomness = spatial = 0f;
        Changed();
    }

    // ------------------------------------------------------------------ registry

    static readonly Dictionary<string, SoundControl> nodes = new Dictionary<string, SoundControl>();
    static readonly Dictionary<string, Tune> cache = new Dictionary<string, Tune>();
    static int soloCount;

    /// <summary>Is there a tree in the scene?</summary>
    public static bool Active => nodes.Count > 0;
    public static IEnumerable<SoundControl> All => nodes.Values;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { nodes.Clear(); cache.Clear(); soloCount = 0; }

    void OnEnable() { if (folder != null) nodes[folder] = this; Changed(); }
    void OnDisable() { if (folder != null && nodes.TryGetValue(folder, out var n) && n == this) nodes.Remove(folder); Changed(); }
    void OnValidate() => Changed();

    public static void Changed()
    {
        cache.Clear();
        soloCount = 0;
        foreach (var n in nodes.Values) if (n != null && n.solo) soloCount++;
    }

    /// <summary>What to do to a sound from this folder: all the nodes from the top down to it, multiplied.</summary>
    public struct Tune
    {
        public bool mute;
        public float volume, pitch, pitchRandomness, range, spatial;
        public static readonly Tune None = new Tune { volume = 1f, pitch = 1f, range = 1f };
    }

    public static Tune For(string clipFolder)
    {
        if (nodes.Count == 0) return Tune.None;
        string key = string.IsNullOrEmpty(clipFolder) ? OtherFolder : clipFolder;
        if (cache.TryGetValue(key, out Tune t)) return t;

        t = Tune.None;
        bool soloed = false;
        Add(ref t, ref soloed, "");
        int i = 0;
        while (true)
        {
            int slash = key.IndexOf('/', i);
            Add(ref t, ref soloed, slash < 0 ? key : key.Substring(0, slash));
            if (slash < 0) break;
            i = slash + 1;
        }
        if (soloCount > 0 && !soloed) t.mute = true;
        cache[key] = t;
        return t;
    }

    public static Tune For(AudioClip clip) => For(SoundBank.FolderOf(clip));

    static void Add(ref Tune t, ref bool soloed, string path)
    {
        if (!nodes.TryGetValue(path, out SoundControl n) || n == null || !n.isActiveAndEnabled) return;
        t.mute |= n.mute;
        soloed |= n.solo;
        t.volume *= n.volume;
        t.pitch *= n.pitch;
        t.pitchRandomness += n.pitchRandomness;
        t.range *= n.hearingRange;
        t.spatial = Mathf.Clamp(t.spatial + n.spatial, -1f, 1f);
    }

    /// <summary>The volume a script gave this source, before the settings (for fades that read the volume back).</summary>
    public static float BaseVolume(AudioSource src) => SoundTuner.BaseVolume(src);

    /// <summary>PlayOneShot with the settings applied (one-shots are not seen by the tuner: the source has no clip).</summary>
    public static void PlayOneShot(AudioSource src, AudioClip clip, float volume, float pitch = 1f)
    {
        if (src == null || clip == null) return;
        Tune t = For(clip);
        if (t.mute) return;
        src.pitch = Mathf.Clamp(pitch * t.pitch * (1f + Random.Range(-t.pitchRandomness, t.pitchRandomness)), 0.1f, 3f);
        src.PlayOneShot(clip, Mathf.Clamp01(volume * t.volume));
    }

    // ------------------------------------------------------------------ test

    /// <summary>Plays one of this node's sounds a few metres in front of the camera (Play mode).</summary>
    public void PlayTest()
    {
        if (!Application.isPlaying) { Debug.Log("Sound Settings: enter Play mode to test sounds"); return; }
        var leaves = new List<string>();
        foreach (var n in nodes.Values)
        {
            if (n == null || n.folder == OtherFolder || string.IsNullOrEmpty(n.folder)) continue;
            if (!(string.IsNullOrEmpty(folder) || n.folder == folder || n.folder.StartsWith(folder + "/"))) continue;
            if (n.GetComponentsInChildren<SoundControl>(true).Length == 1) leaves.Add(n.folder);   // a folder with the sounds
        }
        if (leaves.Count == 0) { Debug.Log("Sound Settings: no sounds under " + name); return; }
        string f = leaves[Random.Range(0, leaves.Count)];
        Camera c = Camera.main;
        Vector3 at = c != null ? c.transform.position + c.transform.forward * 3f : Vector3.zero;
        Sfx.Play(f, at, 1f, 1f, 0f, 2f, 40f, 1f);
        Debug.Log("Sound Settings: playing " + f);
    }
}

