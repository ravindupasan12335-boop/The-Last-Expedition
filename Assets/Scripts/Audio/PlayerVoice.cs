using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The character's spoken voice lines. While a line plays, his other sounds keep quiet (PlayerAudio checks
/// PlayerVoice.Speaking): no jump / attack grunts, hurt cries, pick-up, eating, drinking, idle sounds or shivering,
/// and the out-of-breath panting fades down. Footsteps and the world go on as normal.
///
/// Where the lines go: Assets/Resources/Audio/Player/Voice/&lt;LineName&gt;/  (one folder per line, like the other
/// sounds; more than one clip in a folder = one is picked at random).
///
/// Hook (one line, from anywhere):
///     PlayerVoice.Say("FoundRadio");                                  // Resources/Audio/Player/Voice/FoundRadio
///     PlayerVoice.Say("FoundRadio", "A radio... maybe it still works."); // with a subtitle
///     PlayerVoice.Say(someAudioClip, "subtitle");                     // or a clip you already have
/// A new line cuts off the one still playing. Tools > Audio > Player > Voice Line Test checks the muting.
/// </summary>
public class PlayerVoice : MonoBehaviour
{
    public static bool Enabled = true;
    public static float Volume = 1f;
    const string F = "Player/Voice/";

    static PlayerVoice instance;
    static bool hooked;
    AudioSource src;
    int subtitleId = -1;

    /// <summary>True while a voice line is playing: the character's other sounds stay quiet.</summary>
    public static bool Speaking => instance != null && instance.src != null && instance.src.isPlaying;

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
        var go = new GameObject("Player Voice");
        instance = go.AddComponent<PlayerVoice>();
        instance.src = go.AddComponent<AudioSource>();
        instance.src.playOnAwake = false;
        instance.src.spatialBlend = 0f;   // it's his own voice: in the head, not in the world
        instance.src.priority = 10;       // never dropped for other sounds
    }

    void OnDestroy() { if (instance == this) instance = null; }

    /// <summary>Plays a voice line from Resources/Audio/Player/Voice/&lt;line&gt;/ (with an optional subtitle).</summary>
    public static AudioSource Say(string line, string subtitle = null)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        AudioClip clip = SoundBank.Pick(F + line.Trim());
        if (clip == null) { Debug.LogWarning($"PlayerVoice: no clip in Resources/Audio/{F}{line.Trim()}/"); return null; }
        return Say(clip, subtitle);
    }

    /// <summary>Plays this clip as a voice line (with an optional subtitle).</summary>
    public static AudioSource Say(AudioClip clip, string subtitle = null)
    {
        if (!Enabled || clip == null || !Application.isPlaying) return null;
        Ready();
        AudioSource s = instance.src;
        s.Stop();
        s.clip = clip;
        s.volume = Volume * Sfx.MasterVolume;
        s.pitch = 1f;
        s.Play();
        if (instance.subtitleId >= 0) StoryMessageUI.Hide(instance.subtitleId);
        instance.subtitleId = string.IsNullOrEmpty(subtitle) ? -1
            : StoryMessageUI.Show("", subtitle, Resources.Load<StoryMessageStyle>("StoryMessageStyles/Subtitles"), clip.length + 0.5f);
        return s;
    }

    /// <summary>Stops the line playing now (and its subtitle).</summary>
    public static void Stop()
    {
        if (instance == null) return;
        if (instance.src != null) instance.src.Stop();
        if (instance.subtitleId >= 0) StoryMessageUI.Hide(instance.subtitleId);
        instance.subtitleId = -1;
    }

    void Update()
    {
        if (src != null && src.isPlaying) src.volume = Volume * Sfx.MasterVolume;
    }
}
