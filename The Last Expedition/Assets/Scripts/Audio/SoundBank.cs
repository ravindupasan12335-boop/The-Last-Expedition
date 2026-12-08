using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sound folders = situations. Every clip in a folder under Assets/Resources/Audio is a variant of the same sound,
/// and Pick hands them out at random: every clip is played once before any clip repeats (a shuffled deck), and the
/// same clip never plays twice in a row.
///
/// To add another variant, just drop the file into that folder. No code or Inspector change needed.
/// Folder names are relative to Resources/Audio, e.g. "Water/Waves".
/// </summary>
public static class SoundBank
{
    const string Root = "Audio/";

    class Deck
    {
        public AudioClip[] clips;
        public readonly List<int> order = new List<int>();
        public int last = -1;
    }

    static readonly Dictionary<string, Deck> decks = new Dictionary<string, Deck>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { decks.Clear(); folderOf.Clear(); }

    static readonly Dictionary<AudioClip, string> folderOf = new Dictionary<AudioClip, string>();

    /// <summary>The folder a clip was loaded from ("Animals/Leopard/Attack"), or null if it is not one of ours.</summary>
    public static string FolderOf(AudioClip clip) => clip != null && folderOf.TryGetValue(clip, out string f) ? f : null;

    /// <summary>All clips in this folder (sorted by name). Empty array if the folder is missing or empty.</summary>
    public static AudioClip[] Clips(string folder) => Get(folder).clips;

    /// <summary>How many variants this folder has.</summary>
    public static int Count(string folder) => Get(folder).clips.Length;

    /// <summary>A random clip from the folder: no repeats until every clip has played. Null if the folder is empty.</summary>
    public static AudioClip Pick(string folder)
    {
        Deck d = Get(folder);
        int n = d.clips.Length;
        if (n == 0) return null;
        if (n == 1) return d.clips[0];
        if (d.order.Count == 0)
        {
            for (int i = 0; i < n; i++) d.order.Add(i);
            for (int i = n - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (d.order[i], d.order[j]) = (d.order[j], d.order[i]);
            }
            // A new deck never starts with the clip that just played
            if (d.order[d.order.Count - 1] == d.last) (d.order[0], d.order[d.order.Count - 1]) = (d.order[d.order.Count - 1], d.order[0]);
        }
        int k = d.order[d.order.Count - 1];
        d.order.RemoveAt(d.order.Count - 1);
        d.last = k;
        return d.clips[k];
    }

    /// <summary>Forget what was loaded (after adding files while playing).</summary>
    public static void Reload() => decks.Clear();

    static Deck Get(string folder)
    {
        if (decks.TryGetValue(folder, out Deck d)) return d;
        AudioClip[] clips = Resources.LoadAll<AudioClip>(Root + folder);
        System.Array.Sort(clips, (a, b) => string.CompareOrdinal(a.name, b.name));
        d = new Deck { clips = clips };
        decks[folder] = d;
        foreach (AudioClip c in clips)   // the deepest folder wins (LoadAll also finds clips in sub-folders)
            if (c != null && (!folderOf.TryGetValue(c, out string had) || had.Length < folder.Length)) folderOf[c] = folder;
        if (clips.Length == 0) Debug.LogWarning("SoundBank: no clips in Resources/" + Root + folder);
        return d;
    }
}
